// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The schema gate of XPS packages (FR-TST-347, spec 36): the FixedDocumentSequence, FixedDocument and FixedPage parts, and the document structure and resource
/// dictionaries, are validated against the published schemas from the standards cache. The package is read with code of the harness, not of the library.
/// </summary>
/// <remarks>
/// An OpenXPS package is validated against the schemas of ECMA-388, an MS XPS package against those of XPS 1.0, which Microsoft publishes with the source of WPF. The variable
/// <see cref="Xps10SchemasVariable"/> can name a folder with other <c>.xsd</c> files for XPS 1.0.
/// </remarks>
public static class XpsValidation
{
    /// <summary>The namespace of the markup of OpenXPS.</summary>
    public const string OpenXpsNamespace = "http://schemas.openxps.org/oxps/v1.0";

    /// <summary>The namespace of the markup of XPS 1.0.</summary>
    public const string Xps10Namespace = "http://schemas.microsoft.com/xps/2005/06";

    /// <summary>The environment variable that names the folder with the schemas of XPS 1.0.</summary>
    public const string Xps10SchemasVariable = "POWERSHARP_XPS_SCHEMAS";

    private const int ShownErrors = 20;

    private static readonly Lazy<CompiledSchemas> s_openXps = new(static () => Compile(SchemaCache.OpenXpsSuite), LazyThreadSafetyMode.PublicationOnly);

    private static readonly Lazy<CompiledSchemas> s_xps10 = new(static () => Compile(SchemaCache.Xps10Suite), LazyThreadSafetyMode.PublicationOnly);

    /// <summary>Fails the test when a markup part of the package is not valid. The test is inconclusive when the schemas of its variant are not there.</summary>
    /// <param name="package">The package, a seekable stream; it is read from its start and stays open.</param>
    /// <param name="message">What was written, for the message.</param>
    public static void AssertValid(Stream package, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        package.Position = 0;
        IReadOnlyList<string> errors = Validate(package, RequireSchemas(IsOpenXps(package)));
        if (errors.Count != 0)
        {
            Assert.Fail($"{(message is null ? string.Empty : message + ": ")}{errors.Count} schema errors:\n{string.Join("\n", errors.Take(ShownErrors))}");
        }
    }

    /// <summary>Gets the schemas of a variant; the test is inconclusive when they are not there.</summary>
    /// <param name="openXps"><see langword="true"/> for OpenXPS (ECMA-388), <see langword="false"/> for XPS 1.0.</param>
    /// <returns>The schemas.</returns>
    public static XmlSchemaSet RequireSchemas(bool openXps)
    {
        string? directory = openXps ? null : Environment.GetEnvironmentVariable(Xps10SchemasVariable);
        if (string.IsNullOrWhiteSpace(directory))
        {
            try
            {
                return (openXps ? s_openXps : s_xps10).Value.Set;
            }
            catch (SuiteNotCachedException exception)
            {
                Assert.Inconclusive(exception.Message);
                throw;
            }
        }

        return CompiledSchemas.Compile(Directory.EnumerateFiles(directory, "*.xsd").Order(StringComparer.Ordinal).Select(static path => new SchemaDocument(Path.GetFileName(path), File.ReadAllBytes(path)))).Set;
    }

    /// <summary>Validates the markup parts of a package.</summary>
    /// <param name="package">The package, a seekable stream; it stays open.</param>
    /// <param name="schemas">The schemas.</param>
    /// <returns>The errors, each with the name of its part; a missing sequence, document or page is an error.</returns>
    public static IReadOnlyList<string> Validate(Stream package, XmlSchemaSet schemas)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(schemas);
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => Path.GetExtension(entry.Name) is ".fdseq" or ".fdoc" or ".fpage" or ".struct" or ".dict"))
        {
            _ = seen.Add(Path.GetExtension(entry.Name));
            var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
            settings.ValidationEventHandler += (_, e) => errors.Add(entry.FullName + ": " + e.Message);
            try
            {
                using Stream content = entry.Open();
                using var reader = XmlReader.Create(content, settings);
                while (reader.Read())
                {
                }
            }
            catch (XmlException exception)
            {
                errors.Add(entry.FullName + ": " + exception.Message);
            }
        }

        foreach (string extension in (string[])[".fdseq", ".fdoc", ".fpage"])
        {
            if (!seen.Contains(extension))
            {
                errors.Add("The package has no " + extension + " part.");
            }
        }

        return errors;
    }

    private static CompiledSchemas Compile(string suite)
    {
        var cache = new SchemaCache(ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)));
        IEnumerable<SchemaDocument> documents = cache.Read(suite);
        return CompiledSchemas.Compile([.. suite == SchemaCache.Xps10Suite ? documents.Select(WithoutAnnotations) : documents, .. cache.Read(SchemaCache.XmlNamespaceSuite)]);
    }

    // The schema of XPS 1.0 has an annotation after the type of an attribute, where XML Schema does not permit one. Annotations are notes for people, so the rules stay the same without them.
    private static SchemaDocument WithoutAnnotations(SchemaDocument document)
    {
        using var input = new MemoryStream(document.Content, writable: false);
        var schema = XDocument.Load(input);
        XNamespace xs = XmlSchema.Namespace;
        schema.Descendants(xs + "annotation").Remove();
        using var output = new MemoryStream();
        schema.Save(output);
        return new SchemaDocument(document.Name, output.ToArray());
    }

    // The namespace of the root of the document sequence says which variant a package is.
    private static bool IsOpenXps(Stream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        ZipArchiveEntry? sequence = zip.Entries.FirstOrDefault(static entry => entry.Name.EndsWith(".fdseq", StringComparison.OrdinalIgnoreCase));
        if (sequence is null)
        {
            return true;
        }

        using Stream content = sequence.Open();
        using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        _ = reader.MoveToContent();
        return reader.NamespaceURI == OpenXpsNamespace;
    }
}
