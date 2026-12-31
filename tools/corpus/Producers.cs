using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CorpusTool;

/// <summary>
/// The producers whose files may enter the corpus (FR-TST-074): a built-in allow-list and the producers that a maintainer
/// accepted in <c>corpus/producers.json</c>. A producer that is on neither list is unknown, and its files are rejected.
/// </summary>
/// <remarks>
/// <para>The built-in list holds the office applications (Microsoft Office in all its forms, LibreOffice and OpenOffice, Google, Apple
/// Keynote), PowerSharp, python-pptx, and the tools and projects whose files the manifests already have. A producer string matches a
/// name when it is the name, alone or followed by a version, a build, a platform or a remark in parentheses; other words after the
/// name make it a different producer.</para>
/// <para><c>corpus/producers.json</c> is optional: an object with an <c>accepted</c> array of objects with the strings
/// <c>producer</c> (the name without its version), <c>reviewer</c>, <c>date</c> (yyyy-MM-dd) and <c>reason</c>, all required.</para>
/// </remarks>
internal sealed class ProducerList
{
    /// <summary>The repository-relative path of the accepted producers.</summary>
    public const string RelativePath = "corpus/producers.json";

    // What may follow the name of a producer: nothing, a version, a build, a platform, or a remark in parentheses.
    private const string Tail = @"(?=\s*$|/v?[0-9]|\s*\(|\s+v?[0-9]|\s+build\s|\s+for\s+(?:windows|mac|macos|the\s+web|ipad|iphone|ios|android)\b)";

    private const string BuiltInNames =
        @"microsoft\s?office(?:\s(?:powerpoint|word|excel|visio))?"
        + @"|microsoft\s365"
        + @"|microsoft(?:\smacintosh|\s365)?\s(?:powerpoint|word|excel|visio)"
        + @"|powerpoint(?:\sonline)?|word|excel|windows"
        + @"|libreoffice(?:dev)?(?:\s(?:impress|writer|calc|draw))?"
        + @"|(?:apache\s)?openoffice(?:\.org)?(?:\simpress)?"
        + @"|google(?:\sslides)?"
        + @"|(?:apple\s)?keynote"
        + @"|powersharp(?:\sgenerator)?"
        + @"|python-pptx"
        + @"|script|qpdf|pngsuite"
        + @"|adobe|bungee\sproject|fira\smath|libertinus\sproject|noto\sproject|stix\sfonts\sproject|googlefonts\scolor-fonts";

    private static readonly Regex s_builtIn = new(@"^\s*(?:" + BuiltInNames + ")" + Tail, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly List<Regex> _accepted;

    private ProducerList(List<Regex> accepted)
    {
        _accepted = accepted;
    }

    /// <summary>Gets the built-in list without any accepted producer.</summary>
    public static ProducerList BuiltIn { get; } = new([]);

    /// <summary>Reads the producers that a maintainer accepted, in addition to the built-in list.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="problems">The problems of the file (PRV042); empty when the file is absent or valid.</param>
    /// <returns>The list; without the accepted producers when the file is absent or has a problem.</returns>
    public static ProducerList Load(CorpusLayout layout, out IReadOnlyList<Finding> problems)
    {
        List<Finding> found = [];
        problems = found;
        string path = Path.Combine(layout.Root, "corpus", "producers.json");
        if (!File.Exists(path))
        {
            return BuiltIn;
        }

        List<Regex> accepted = [];
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path), s_strict);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("accepted", out JsonElement list)
                || list.ValueKind != JsonValueKind.Array)
            {
                found.Add(new Finding("PRV042", RelativePath, 0, "the file must be an object with an 'accepted' array"));
                return BuiltIn;
            }

            int index = 0;
            foreach (JsonElement item in list.EnumerateArray())
            {
                string? missing = Array.Find(["producer", "reviewer", "date", "reason"], name => string.IsNullOrWhiteSpace(StringOf(item, name)));
                if (missing is not null)
                {
                    found.Add(new Finding("PRV042", RelativePath, 0, FormattableString.Invariant($"/accepted/{index}: '{missing}' must be a string that is not empty")));
                }
                else
                {
                    accepted.Add(new Regex(@"^\s*" + Regex.Escape(StringOf(item, "producer")!.Trim()) + Tail, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase));
                }

                index++;
            }
        }
        catch (JsonException ex)
        {
            found.Add(new Finding("PRV042", RelativePath, 0, "the file is not valid JSON: " + ex.Message));
        }

        return found.Count > 0 ? BuiltIn : new ProducerList(accepted);
    }

    /// <summary>
    /// Tells whether a producer string names a producer that is neither on the built-in list nor accepted. A string that names nobody
    /// (absent, empty or <c>unknown</c>, the value for a producer that cannot be determined) is not an unknown producer.
    /// </summary>
    /// <param name="producer">The producer string.</param>
    /// <returns><see langword="true"/> when the producer is unknown.</returns>
    public bool IsUnknown(string? producer)
    {
        string text = producer?.Replace("\u00AE", string.Empty, StringComparison.Ordinal).Replace("\u2122", string.Empty, StringComparison.Ordinal).Trim('\0', ' ', '\t', '\r', '\n') ?? string.Empty;
        return text.Length > 0
            && !string.Equals(text, "unknown", StringComparison.OrdinalIgnoreCase)
            && !s_builtIn.IsMatch(text)
            && !_accepted.Exists(name => name.IsMatch(text));
    }

    private static string? StringOf(JsonElement item, string name)
    {
        return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
