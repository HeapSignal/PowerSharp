// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>A conformance that a PDF file can declare and veraPDF can check.</summary>
/// <param name="Name">The name, for example <c>PDF/A-2b</c>.</param>
/// <param name="Flavour">The name that <c>--flavour</c> of veraPDF has for it, for example <c>2b</c>.</param>
public sealed record PdfProfile(string Name, string Flavour)
{
    /// <summary>Gives the name.</summary>
    /// <returns><see cref="Name"/>.</returns>
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
/// The profiles of veraPDF and the choice among them (T36.14.03, FR-TST-342): what a file says about itself in its XMP metadata selects the profile. A file that is checked against another
/// profile than the one it declares proves nothing, so <see cref="PdfValidation"/> fails for it.
/// </summary>
public static class PdfProfiles
{
    private const string PdfAId = "http://www.aiim.org/pdfa/ns/id/";
    private const string PdfUaId = "http://www.aiim.org/pdfua/ns/id/";
    private const string Declarations = "http://pdfa.org/declarations/";
    private const string WtpdfPrefix = "http://pdfa.org/declarations/wtpdf#";
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>Gets every profile, in the order of the standards.</summary>
    public static IReadOnlyList<PdfProfile> All { get; } =
    [
        new("PDF/A-1a", "1a"), new("PDF/A-1b", "1b"),
        new("PDF/A-2a", "2a"), new("PDF/A-2b", "2b"), new("PDF/A-2u", "2u"),
        new("PDF/A-3a", "3a"), new("PDF/A-3b", "3b"), new("PDF/A-3u", "3u"),
        new("PDF/A-4", "4"), new("PDF/A-4e", "4e"), new("PDF/A-4f", "4f"),
        new("PDF/UA-1", "ua1"), new("PDF/UA-2", "ua2"),
        new("WTPDF 1.0 accessibility", "wt1a"), new("WTPDF 1.0 reuse", "wt1r"),
    ];

    /// <summary>Gets a profile by the name that veraPDF has for it.</summary>
    /// <param name="flavour">The name, for example <c>2b</c>.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentException">There is none.</exception>
    public static PdfProfile Get(string flavour)
    {
        return All.FirstOrDefault(profile => profile.Flavour == flavour) ?? throw new ArgumentException("veraPDF has no profile '" + flavour + "'.", nameof(flavour));
    }

    /// <summary>Gets the profiles of the export options under test, from the text that they have as options.</summary>
    /// <param name="compliance">The text of <c>PdfStandard.ToString()</c>, for example <c>pdfa-4+pdfua-2+wtpdf-accessibility</c>.</param>
    /// <returns>The profiles in the order of <see cref="All"/>; none for a plain PDF file.</returns>
    /// <exception cref="ArgumentException">A token is not known.</exception>
    public static IReadOnlyList<PdfProfile> FromCompliance(string compliance)
    {
        ArgumentNullException.ThrowIfNull(compliance);
        var flavours = new HashSet<string>(StringComparer.Ordinal);
        foreach (string token in compliance.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? flavour = token switch
            {
                "pdfua-1" => "ua1",
                "pdfua-2" => "ua2",
                "wtpdf-accessibility" => "wt1a",
                "wtpdf-reuse" => "wt1r",
                _ when token.StartsWith("pdfa-", StringComparison.Ordinal) => token["pdfa-".Length..],
                _ when token.StartsWith("pdf-", StringComparison.Ordinal) => null,
                _ => throw new ArgumentException("The compliance has the unknown token '" + token + "'.", nameof(compliance)),
            };
            if (flavour is not null)
            {
                _ = flavours.Add(Get(flavour).Flavour);
            }
        }

        return [.. All.Where(profile => flavours.Contains(profile.Flavour))];
    }

    /// <summary>Reads what a file declares in its XMP metadata.</summary>
    /// <param name="file">The bytes of the PDF file. The standards ask for metadata that is not compressed, so it is found without reading the objects of the file.</param>
    /// <returns>
    /// The profiles in the order of <see cref="All"/>, none for a file that declares nothing, or <see langword="null"/> when the file has no metadata that can be read: there is none, or the file is
    /// encrypted and its metadata too.
    /// </returns>
    /// <exception cref="FormatException">The metadata is not XML, or it declares a part or a level that does not exist.</exception>
    public static IReadOnlyList<PdfProfile>? FromMetadata(ReadOnlySpan<byte> file)
    {
        // The last packet is that of the document: an earlier one can belong to a picture, or to the file before an incremental update.
        int start = file.LastIndexOf("<x:xmpmeta"u8);
        if (start < 0)
        {
            return null;
        }

        ReadOnlySpan<byte> end = "</x:xmpmeta>"u8;
        int length = file[start..].IndexOf(end);
        if (length < 0)
        {
            throw new FormatException("The XMP metadata of the file has no end.");
        }

        return FromXmp(Encoding.UTF8.GetString(file.Slice(start, length + end.Length)));
    }

    /// <summary>Reads what an XMP packet declares.</summary>
    /// <param name="xmp">The packet, from its <c>x:xmpmeta</c> element on.</param>
    /// <returns>The profiles in the order of <see cref="All"/>; none when it declares nothing.</returns>
    /// <exception cref="FormatException">The text is not XML, or it declares a part or a level that does not exist.</exception>
    public static IReadOnlyList<PdfProfile> FromXmp(string xmp)
    {
        ArgumentNullException.ThrowIfNull(xmp);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xmp), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new FormatException("The XMP metadata is not XML: " + exception.Message, exception);
        }

        var names = new List<string>();
        if (Property(document, PdfAId, "part") is { } part)
        {
            names.Add("PDF/A-" + part + Property(document, PdfAId, "conformance")?.ToLowerInvariant());
        }

        if (Property(document, PdfUaId, "part") is { } accessible)
        {
            names.Add("PDF/UA-" + accessible);
        }

        foreach (string uri in document.Descendants(XName.Get("conformsTo", Declarations)).Select(static element => ((string?)element.Attribute(XName.Get("resource", Rdf)) ?? element.Value).Trim()))
        {
            if (uri.StartsWith(WtpdfPrefix, StringComparison.Ordinal))
            {
                names.Add(uri[WtpdfPrefix.Length..] switch
                {
                    "accessibility1.0" => "WTPDF 1.0 accessibility",
                    "reuse1.0" => "WTPDF 1.0 reuse",
                    string other => "WTPDF " + other,
                });
            }
        }

        if (names.FirstOrDefault(static name => !All.Any(profile => profile.Name == name)) is { } unknown)
        {
            throw new FormatException("The metadata declares " + unknown + ", which does not exist.");
        }

        return [.. All.Where(profile => names.Contains(profile.Name, StringComparer.Ordinal))];
    }

    // XMP writes a simple property as an element or as an attribute of rdf:Description.
    private static string? Property(XDocument document, string ns, string name)
    {
        var full = XName.Get(name, ns);
        string? value = document.Descendants(full).FirstOrDefault()?.Value
            ?? document.Descendants(XName.Get("Description", Rdf)).Attributes(full).FirstOrDefault()?.Value;
        return value?.Trim();
    }
}
