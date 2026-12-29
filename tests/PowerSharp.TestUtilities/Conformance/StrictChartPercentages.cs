// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The one place where Strict output differs from the Strict schema on purpose: the whole percentages of charts. The schema has only the percent string (<c>150%</c>); PowerPoint offers to repair a
/// file that has it and opens the same file with the integer (<c>150</c>), measured on 2026-12-28 (docs/testing/manual/strict-output.md).
/// </summary>
public static class StrictChartPercentages
{
    private static readonly XNamespace s_chart = "http://purl.oclc.org/ooxml/drawingml/chart";

    /// <summary>Gets the elements whose <c>val</c> is an integer in the file and a percent string in the schema.</summary>
    public static IReadOnlySet<string> Elements { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "bubbleScale", "depthPercent", "gapDepth", "gapWidth", "hPercent", "holeSize", "lblOffset", "overlap", "secondPieSize", "thickness",
    };

    /// <summary>
    /// Gets a copy for the Strict schema: the integers of <see cref="Elements"/>, and only these, become percent strings. Everything else is checked as it is, and so is a value of these elements
    /// that is no integer.
    /// </summary>
    /// <param name="file">A presentation package; one of another class comes back as it is.</param>
    /// <returns>The copy.</returns>
    public static byte[] ToSchemaForm(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in package.Entries.Where(IsChart).ToArray())
            {
                using Stream part = entry.Open();
                var document = XDocument.Load(part, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                XAttribute[] integers = [.. Values(document).Where(static value => int.TryParse(value.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))];
                if (integers.Length == 0)
                {
                    continue;
                }

                foreach (XAttribute value in integers)
                {
                    value.Value += "%";
                }

                part.SetLength(0);
                document.Save(part, System.Xml.Linq.SaveOptions.DisableFormatting);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Gets the percent strings that PowerPoint refuses.</summary>
    /// <param name="file">A presentation package.</param>
    /// <returns>The part, the element and the value of each; empty for a file that PowerPoint accepts.</returns>
    public static IReadOnlyList<string> FindRefused(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        List<string> refused = [];
        using var package = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in package.Entries.Where(IsChart))
        {
            using Stream part = entry.Open();
            refused.AddRange(Values(XDocument.Load(part)).Where(static value => value.Value.EndsWith('%')).Select(value => $"{entry.FullName}: c:{value.Parent!.Name.LocalName} {value.Value}"));
        }

        return refused;
    }

    private static bool IsChart(ZipArchiveEntry entry)
    {
        return entry.FullName.StartsWith("ppt/charts/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal);
    }

    private static IEnumerable<XAttribute> Values(XDocument document)
    {
        return document.Descendants().Where(static element => element.Name.Namespace == s_chart && Elements.Contains(element.Name.LocalName)).Attributes("val");
    }
}
