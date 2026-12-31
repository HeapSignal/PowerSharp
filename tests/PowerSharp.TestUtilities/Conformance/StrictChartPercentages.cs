// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The two places where Strict output differs from the Strict schema on purpose. The first are the whole percentages of charts. The schema has only the percent string (<c>150%</c>); PowerPoint offers to repair a
/// file that has it and opens the same file with the integer (<c>150</c>), measured on 2026-12-28 (docs/testing/manual/strict-output.md).
/// The second are the DrawingML and the relationship attributes of extended charts (<c>cx:chartSpace</c>), which stay Transitional: PowerPoint refuses the DrawingML in the Strict namespace and
/// writes the <c>r:id</c> of the workbook Transitional too, measured on 2026-12-29 and 2026-12-31.
/// </summary>
public static class StrictChartPercentages
{
    private static readonly XNamespace s_chart = "http://purl.oclc.org/ooxml/drawingml/chart";

    private static readonly XNamespace s_extendedChart = "http://schemas.microsoft.com/office/drawing/2014/chartex";
    private static readonly XNamespace s_transitionalDrawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly HashSet<string> s_colorPercentages = new(StringComparer.Ordinal)
    {
        "alpha", "alphaMod", "alphaOff", "blue", "blueMod", "green", "greenMod", "lum", "lumMod", "lumOff", "red", "redMod", "sat", "satMod", "satOff", "shade", "tint",
    };

    private static readonly XNamespace s_drawing = "http://purl.oclc.org/ooxml/drawingml/main";
    private static readonly XNamespace s_relationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private static readonly XNamespace s_transitionalRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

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
            bool isStrict = IsStrict(package);
            foreach (ZipArchiveEntry entry in package.Entries.Where(IsChart).ToArray())
            {
                using Stream part = entry.Open();
                var document = XDocument.Load(part, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                if (isStrict && document.Root!.Name.Namespace == s_extendedChart)
                {
                    ToStrictDrawing(document);
                    part.SetLength(0);
                    document.Save(part, System.Xml.Linq.SaveOptions.DisableFormatting);
                    continue;
                }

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
            var document = XDocument.Load(part);
            if (document.Root!.Name.Namespace == s_extendedChart && document.Descendants().FirstOrDefault(static element => element.Name.Namespace == s_drawing) is { } drawing)
            {
                refused.Add($"{entry.FullName}: a:{drawing.Name.LocalName} in the Strict namespace");
            }

            refused.AddRange(Values(document).Where(static value => value.Value.EndsWith('%')).Select(value => $"{entry.FullName}: c:{value.Parent!.Name.LocalName} {value.Value}"));
        }

        return refused;
    }

    // The DrawingML and the relationship attributes of an extended chart in the Strict namespaces, with the percentages of colors as percent strings.
    private static void ToStrictDrawing(XDocument document)
    {
        foreach (XAttribute attribute in document.Descendants().Attributes().Where(static attribute => attribute.Name.Namespace == s_transitionalRelationships).ToArray())
        {
            XElement owner = attribute.Parent!;
            attribute.Remove();
            owner.SetAttributeValue(s_relationships + attribute.Name.LocalName, attribute.Value);
        }

        foreach (XElement element in document.Descendants().Where(static element => element.Name.Namespace == s_transitionalDrawing).ToArray())
        {
            element.Name = s_drawing + element.Name.LocalName;
            if (s_colorPercentages.Contains(element.Name.LocalName) && element.Attribute("val") is { } value && int.TryParse(value.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int thousandths))
            {
                value.Value = (thousandths / 1000m).ToString(CultureInfo.InvariantCulture) + "%";
            }
        }
    }

    // An extended chart looks the same in both classes, so the main part says which one the package has.
    private static bool IsStrict(ZipArchive package)
    {
        if (package.GetEntry("ppt/presentation.xml") is not { } entry)
        {
            return false;
        }

        using Stream part = entry.Open();
        return XDocument.Load(part).Root!.Name.NamespaceName == "http://purl.oclc.org/ooxml/presentationml/main";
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
