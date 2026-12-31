// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// The differences between a chart part and the same part written from the model that change nothing: an element that SR-CHM-131 makes a writer always write, with the value that table 5.14.1 of spec 16 gives an
/// absent one, an empty list of styles, the style parts that an extended chart cannot be drawn without, and another notation of the same number. Everything else stays a difference.
/// </summary>
internal static partial class ChartEqualForms
{
    private static readonly string[] s_shown = ["c:showLegendKey", "c:showVal", "c:showCatName", "c:showSerName", "c:showPercent", "c:showBubbleSize"];

    private static readonly string[] s_table = ["c:showHorzBorder", "c:showVertBorder", "c:showOutline", "c:showKeys"];

    private static readonly string[] s_protection = ["c:chartObject", "c:data", "c:formatting", "c:selection", "c:userInterface"];

    private static readonly Lazy<Dictionary<string, HashSet<string>>> s_defaults = new(static () => ReadDefaults(ChartMappingTable.Read(Corpus.Default.RepositoryRoot)));

    /// <summary>
    /// Runs a file whose charts the save writes from the model (<see cref="Formats.Pptx.PptxSaveOptions.ForceRewrite"/>, FR-PPTX-067). The result has every difference but those that change nothing, however many there are.
    /// </summary>
    public static RoundTripFileResult Run(IRoundTripSubject subject, string id, byte[] input)
    {
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile) { MaxDifferences = int.MaxValue }.RunFile(id, WithStrictFallbacks(input));
        if (result.Outcome != RoundTripOutcome.Failed)
        {
            return result;
        }

        RoundTripFinding[] failures = [.. result.Failures.Where(static finding => !IsEqual(finding))];
        return result with { Outcome = failures.Length == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed, Failures = failures };
    }

    /// <summary>
    /// Gives the file with the fallbacks of its extended charts in the Strict namespaces when the slide is Strict. PowerPoint 16.0 build 20729 writes the text box for programs without these charts Transitional in a
    /// Strict file. PowerSharp writes the same box in the class of the file. A save that copies the slide keeps it as it is.
    /// </summary>
    internal static byte[] WithStrictFallbacks(byte[] input)
    {
        using var output = new MemoryStream();
        output.Write(input);
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).ToArray())
            {
                using Stream stream = entry.Open();
                using var reader = new StreamReader(stream, leaveOpen: true);
                string xml = reader.ReadToEnd();
                if (!xml.Contains("=\"http://purl.oclc.org/ooxml/presentationml/main\"", StringComparison.Ordinal) || !xml.Contains("<mc:Fallback", StringComparison.Ordinal))
                {
                    continue;
                }

                stream.SetLength(0);
                stream.Write(Encoding.UTF8.GetBytes(FallbackPattern().Replace(xml, static tag => TransitionalPattern().Replace(tag.Value, "http://purl.oclc.org/ooxml/$1/"))));
            }
        }

        return output.ToArray();
    }

    /// <summary>Tells whether a difference changes nothing.</summary>
    public static bool IsEqual(RoundTripFinding finding)
    {
        // A chart of the extended kind without style parts gets them: nothing is drawn without them.
        if (finding.Kind is "UnexpectedPart" or "UnexpectedRelationship")
        {
            return StylePartPattern().IsMatch(finding.Kind == "UnexpectedPart" ? finding.Part : finding.Part.StartsWith("/ppt/charts/chartEx", StringComparison.Ordinal) ? finding.Actual!.Split(' ')[^1] : string.Empty);
        }

        if (!finding.Part.StartsWith("/ppt/charts/chart", StringComparison.Ordinal))
        {
            return false;
        }

        // An empty list of styles says nothing.
        if (finding is { Kind: "UnexpectedElement", Actual: "<a:lstStyle/>" })
        {
            return true;
        }

        if (finding.Kind == "UnexpectedElement")
        {
            return ElementPattern().Match(finding.Actual ?? string.Empty) is { Success: true } added && s_defaults.Value.TryGetValue(added.Groups[1].Value, out HashSet<string>? values) && values.Contains(added.Groups[2].Value);
        }

        return finding.Kind is "Text" or "AttributeValue" && Number(finding.Expected) is { } expected && Number(finding.Actual) is { } actual && expected.Equals(actual);
    }

    /// <summary>Reads the elements that are always written, with the value of an absent one in the notation of the markup.</summary>
    internal static Dictionary<string, HashSet<string>> ReadDefaults(IReadOnlyList<ChartMappingRow> rows)
    {
        var defaults = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (ChartMappingRow row in rows.Where(static row => row.Table == "5.14.1" && row.Cells[4].StartsWith("Always", StringComparison.Ordinal)))
        {
            string value = DefaultOf(row)!;
            foreach (string name in NamesOf(row))
            {
                if (!defaults.TryGetValue(name, out HashSet<string>? values))
                {
                    defaults.Add(name, values = new HashSet<string>(StringComparer.Ordinal));
                }

                _ = values.Add(value);
            }
        }

        return defaults;
    }

    /// <summary>Gives the value of an absent element as the markup writes it, or <see langword="null"/> when the model tells that it is absent.</summary>
    internal static string? DefaultOf(ChartMappingRow row)
    {
        string value = row.Cells[3].Contains("effective true", StringComparison.Ordinal) ? "true" : row.Cells[3].Trim('`');
        return value switch
        {
            "true" => "1",
            "false" => "0",
            "Right" => "r",
            _ when value.StartsWith("null", StringComparison.Ordinal) => null,
            _ => char.ToLowerInvariant(value[0]) + value[1..],
        };
    }

    /// <summary>Gives the elements that a row of table 5.14.1 is about.</summary>
    internal static IEnumerable<string> NamesOf(ChartMappingRow row)
    {
        string cell = row.Cells[0];
        return cell.StartsWith("six ", StringComparison.Ordinal) ? s_shown
            : cell == "`c:dTable` flags" ? s_table
            : cell == "`c:protection` children" ? s_protection
            : NamePattern().Matches(ParenthesisPattern().Replace(cell, string.Empty)).Select(static match => match.Value);
    }

    // Strict files write percentages with their sign.
    private static double? Number(string? text)
    {
        return double.TryParse(text?.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;
    }

    [GeneratedRegex("""^<(c:\w+) val="([^"]*)"/>$""", RegexOptions.CultureInvariant)]
    private static partial Regex ElementPattern();

    [GeneratedRegex("<mc:Fallback[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex FallbackPattern();

    [GeneratedRegex("http://schemas\\.openxmlformats\\.org/(drawingml|presentationml|officeDocument)/2006/", RegexOptions.CultureInvariant)]
    private static partial Regex TransitionalPattern();

    [GeneratedRegex(@"^/ppt/charts/(style|colors)\d+\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex StylePartPattern();

    [GeneratedRegex(@"c:\w+", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesisPattern();
}
