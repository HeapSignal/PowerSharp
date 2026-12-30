// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Testing.Odf;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Conformance;

/// <summary>An OpenDocument file for <see cref="OdfValidation"/>.</summary>
/// <param name="Name">A name for the findings.</param>
/// <param name="Content">The bytes of a package or a flat document.</param>
/// <param name="IsExtended">Whether foreign elements and attributes are allowed (extended conformance, ODF 1.3 Part 3 section 2.2.2).</param>
public sealed record OdfValidationFile(string Name, byte[] Content, bool IsExtended = false);

/// <summary>
/// The gate of ODP, OTP and FODP files (T36.25.02, FR-TST-196): the validator of the ODF Toolkit checks a file against the schemas of the edition that it names. <c>POWERSHARP_ODFVALIDATOR</c> names
/// the command, which is <c>eng/containers/odfvalidator/odfvalidator</c>: the nightly workflow points it to the container of that folder, and a developer can name the script itself, with the program of
/// the toolkit in <c>ODFVALIDATOR_JAR</c>. Without it a test is inconclusive. <see cref="OdfSchemaValidation"/> checks the same schemas everywhere with code of this repository; this is the second opinion.
/// </summary>
/// <remarks>
/// The toolkit passes over the animations of an extended package, whose namespace it takes for a foreign one, and it cannot read an encrypted package without its password. Its schema engine calls the
/// keywords of <c>smil:endsync</c> references to nothing, because the schema allows a keyword or a reference there; these messages are left out.
/// </remarks>
/// <example>
/// <code>
/// OdfValidation.AssertValid(File.ReadAllBytes(path));
/// </code>
/// </example>
public static partial class OdfValidation
{
    /// <summary>The environment variable that names the command.</summary>
    public const string CommandVariable = "POWERSHARP_ODFVALIDATOR";

    private const int ShownFindings = 20;
    private const int FilesInARun = 200;

    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_manifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    /// <summary>Gets a value indicating whether the validator can be called.</summary>
    public static bool IsAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CommandVariable));

    /// <summary>Makes the test inconclusive when the validator is not there.</summary>
    /// <exception cref="AssertInconclusiveException">The validator is not there.</exception>
    public static void RequireValidator()
    {
        if (!IsAvailable)
        {
            throw new AssertInconclusiveException("Set " + CommandVariable + " to the command of eng/containers/odfvalidator to validate (the nightly workflow does).");
        }
    }

    /// <summary>Fails the test when a file is not valid.</summary>
    /// <param name="content">The bytes of a package or a flat document.</param>
    /// <param name="isExtended">Whether foreign elements and attributes are allowed.</param>
    /// <param name="name">What was written, for the message.</param>
    /// <exception cref="AssertInconclusiveException">The validator is not there.</exception>
    /// <exception cref="AssertFailedException">The file is not valid, or the validator did not say.</exception>
    public static void AssertValid(byte[] content, bool isExtended = false, string name = "document")
    {
        AssertValidAsync([new OdfValidationFile(name, content, isExtended)]).GetAwaiter().GetResult();
    }

    /// <summary>Fails the test when one of the files is not valid. The validator starts once for each edition, so that many files take little longer than one.</summary>
    /// <param name="files">The files.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>A task.</returns>
    /// <exception cref="AssertInconclusiveException">The validator is not there.</exception>
    /// <exception cref="AssertFailedException">A file is not valid, or the validator did not say.</exception>
    public static async Task AssertValidAsync(IReadOnlyCollection<OdfValidationFile> files, CancellationToken ct = default)
    {
        IReadOnlyList<string> findings = await ValidateAsync(files, ct);
        if (findings.Count > 0)
        {
            throw new AssertFailedException(
                $"{findings.Count} findings of the ODF Validator:\n{string.Join('\n', findings.Take(ShownFindings))}{(findings.Count > ShownFindings ? "\n... and " + (findings.Count - ShownFindings) + " more" : string.Empty)}");
        }
    }

    /// <summary>Validates files.</summary>
    /// <param name="files">The files.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>The findings, each with the name of its file.</returns>
    /// <exception cref="AssertInconclusiveException">The validator is not there.</exception>
    /// <exception cref="AssertFailedException">The validator did not say whether the files are valid.</exception>
    public static Task<IReadOnlyList<string>> ValidateAsync(IReadOnlyCollection<OdfValidationFile> files, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        RequireValidator();
        return ValidateAsync(new ViewerProgram(Environment.GetEnvironmentVariable(CommandVariable)!), files, ct);
    }

    /// <summary>Validates files with a named program; see <see cref="ValidateAsync(IReadOnlyCollection{OdfValidationFile}, CancellationToken)"/>.</summary>
    /// <param name="program">The program.</param>
    /// <param name="files">The files.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>The findings.</returns>
    internal static async Task<IReadOnlyList<string>> ValidateAsync(ViewerProgram program, IReadOnlyCollection<OdfValidationFile> files, CancellationToken ct)
    {
        var findings = new List<string>();
        var known = new List<(string Edition, OdfValidationFile File)>();
        foreach (OdfValidationFile file in files)
        {
            string? edition = ReadEdition(file.Content);
            if (edition is "1.2" or "1.3" or "1.4")
            {
                known.Add((edition, file));
            }
            else
            {
                findings.Add(file.Name + ": names " + (edition is null ? "no edition of OpenDocument that can be read" : "the edition '" + edition + "', for which there is no schema") + ".");
            }
        }

        foreach (IGrouping<(string Edition, bool IsExtended), OdfValidationFile> group in known.GroupBy(static item => (item.Edition, item.File.IsExtended), static item => item.File))
        {
            foreach (OdfValidationFile[] part in group.Chunk(FilesInARun))
            {
                findings.AddRange(await RunAsync(program, group.Key.Edition, group.Key.IsExtended, part, ct));
            }
        }

        return findings;
    }

    private static async Task<List<string>> RunAsync(ViewerProgram program, string edition, bool isExtended, OdfValidationFile[] files, CancellationToken ct)
    {
        using var folder = new TestTempDirectory();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        List<string> arguments = isExtended ? ["--extended", edition] : [edition];
        for (int i = 0; i < files.Length; i++)
        {
            // The schema engine of the toolkit knows no extended documents, so that the rule for them is applied before.
            bool isPackage = IsPackage(files[i].Content);
            string file = FormattableString.Invariant($"{i:D4}.") + (isPackage ? "odp" : "fodp");
            names.Add(file, files[i].Name);
            arguments.Add(folder.WriteAllBytes(file, isExtended && !isPackage ? OdfSchemaValidation.WithoutForeignContent(files[i].Content) : files[i].Content));
        }

        int code = 0;
        string text = await program.RunAsync(arguments, ct, value => (code = value) is 0 or 2);
        List<string> all = Parse(text, names);

        // An end with an error that the text does not explain is no result.
        if (code != 0 && all.Count == 0)
        {
            throw new AssertFailedException("The ODF Validator ended with " + code + " and named no error:\n" + text[..Math.Min(text.Length, 4000)]);
        }

        return [.. all.Where(static finding => !KeywordPattern().IsMatch(finding))];
    }

    // Packages:       <path>/content.xml[2,8506]:  Error: unexpected attribute "office:nonsense"
    // Flat documents: Error at line:2, column:12,742 of file://<path>
    //                   unexpected attribute "office:nonsense"
    private static List<string> Parse(string text, Dictionary<string, string> names)
    {
        var findings = new List<string>();
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (PackagePattern().Match(lines[i]) is { Success: true } package)
            {
                findings.Add(Name(package.Groups["file"].Value) + package.Groups["part"].Value + ": " + package.Groups["message"].Value);
            }
            else if (FlatPattern().Match(lines[i]) is { Success: true } flat)
            {
                findings.Add(FormattableString.Invariant($"{Name(flat.Groups["file"].Value)}[{Digits(flat.Groups["line"].Value)},{Digits(flat.Groups["column"].Value)}]: {(i + 1 < lines.Length ? lines[i + 1].Trim() : string.Empty)}"));
            }
        }

        return findings;

        string Name(string file)
        {
            return names.GetValueOrDefault(file, file);
        }

        static string Digits(string number)
        {
            return string.Concat(number.Where(char.IsAsciiDigit));
        }
    }

    private static bool IsPackage(byte[] content)
    {
        return content.AsSpan().StartsWith("PK"u8);
    }

    // The schemas are chosen by what the file says, as a reader does it. The manifest is always readable, also in an encrypted package.
    private static string? ReadEdition(byte[] content)
    {
        try
        {
            if (!IsPackage(content))
            {
                return ReadVersion(new MemoryStream(content, writable: false), s_office);
            }

            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            using Stream? manifest = archive.GetEntry("META-INF/manifest.xml")?.Open();
            return manifest is null ? null : ReadVersion(manifest, s_manifest);
        }
        catch (Exception exception) when (exception is XmlException or InvalidDataException)
        {
            return null;
        }
    }

    private static string? ReadVersion(Stream stream, XNamespace ns)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        _ = reader.MoveToContent();
        return reader.GetAttribute("version", ns.NamespaceName);
    }

    [GeneratedRegex("""^.*[/\\](?<file>[0-9]{4}\.f?odp)(?<part>.*?):\s+(?:Error|Fatal): (?<message>.*)$""", RegexOptions.CultureInvariant)]
    private static partial Regex PackagePattern();

    [GeneratedRegex("""^(?:Fatal error|Error) at line:(?<line>[0-9.,]+), column:(?<column>[0-9.,]+) of .*[/\\](?<file>[0-9]{4}\.f?odp)$""", RegexOptions.CultureInvariant)]
    private static partial Regex FlatPattern();

    [GeneratedRegex("""\]: "(?:first|last|all|media)" is referenced by an IDREF, but not defined\.$""", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordPattern();
}
