// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts;

/// <summary>Maps keep the outlines of their regions and are drawn from them (T37.03.01).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-CMP-008")]
[Requirement("SR-CHM-107")]
public sealed class MapChartRoundTripTests
{
    public static IEnumerable<string> Maps()
    {
        return ChartCorpus.Ids("layout:regionMap");
    }

    // The text of the elements is compared, so that also the order of attributes and the white space count.
    [TestMethod]
    [DynamicData(nameof(Maps))]
    public void TheOutlines_KeepTheirBytes(string id)
    {
        byte[] input = ChartCorpus.ReadAllBytes(id);
        string[] expected = Geographies(input);
        Assert.IsNotEmpty(expected);

        AssertSame(expected, Geographies(Resave(input, static _ => { })), "unchanged");
        AssertSame(Contents(input), Contents(FeatureCorpus.Rewrite(input)), "written from the model");
        AssertSame(Contents(input), Contents(Resave(input, static chart =>
        {
            if (chart.Series.Any(static series => series.Extended is RegionMapSettings))
            {
                _ = chart.SetTitle("Edited");
                chart.Series[0].Format.Fill = PowerSharp.Formatting.Fill.Solid(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3));
            }
        })), "after an edit");
    }

    // Tells the first difference with what is around it.
    private static void AssertSame(string[] expected, string[] actual, string message)
    {
        Assert.HasCount(expected.Length, actual, message);
        for (int index = 0; index < expected.Length; index++)
        {
            int same = expected[index].AsSpan().CommonPrefixLength(actual[index]);
            Assert.AreEqual(expected[index][Math.Max(0, same - 40)..Math.Min(expected[index].Length, same + 40)], actual[index][Math.Max(0, same - 40)..Math.Min(actual[index].Length, same + 40)], message);
            Assert.AreEqual(expected[index].Length, actual[index].Length, message);
        }
    }

    // The left region has the lowest value and the right one the highest, which has the color of the series.
    [TestMethod]
    [Requirement("FR-CHR-138")]
    public void TheMap_IsDrawnFromItsOutlines()
    {
        byte[] input = ChartCorpus.ReadAllBytes(ChartCorpus.GeneratedPrefix + "maps");
        byte[] before = RasterSubjects.Png(input);

        CollectionAssert.AreEqual(before, RasterSubjects.Png(Resave(input, static _ => { })), "unchanged");
        CollectionAssert.AreEqual(before, RasterSubjects.Png(FeatureCorpus.Rewrite(input)), "written from the model");

        // White and the two regions at least; without outlines there would be a placeholder and a diagnostic.
        using var picture = RasterImage.Decode(before);
        HashSet<string> colors = [];
        for (int y = 0; y < picture.Height; y += 4)
        {
            ReadOnlySpan<byte> row = picture.GetRowSpan(y);
            int step = row.Length / picture.Width;
            for (int x = 0; x < picture.Width; x += 4)
            {
                _ = colors.Add(Convert.ToHexString(row.Slice(x * step, 3)));
            }
        }

        Assert.IsGreaterThanOrEqualTo(3, colors.Count);
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(input), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        using var output = new MemoryStream();
        presentation.SaveAsImages(_ => output);
        Assert.IsEmpty(sink.Diagnostics.Where(static entry => entry.Code.Value.StartsWith("PS17", StringComparison.Ordinal)));
    }

    private static byte[] Resave(byte[] input, Action<Chart> edit)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false));
        foreach (ChartShape frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartShape>()))
        {
            edit(frame.Chart);
        }

        return ChartScenarios.Save(presentation);
    }

    // A part that is written anew has the content that an XML reader gives. Quotes, spaces in tags and the kind of a line break are not part of it (XML 1.0, sections 2.11 and 3.1).
    private static string[] Contents(byte[] file)
    {
        var package = ChartPackage.Read(file);
        return [.. package.ChartFamily.Where(ChartCorpus.IsChart).SelectMany(part => package.Xml(part).Descendants().Where(static element => element.Name.LocalName == "geography")).Select(static element => element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))];
    }

    private static string[] Geographies(byte[] file)
    {
        var package = ChartPackage.Read(file);
        List<string> found = [];
        foreach (string part in package.ChartFamily.Where(ChartCorpus.IsChart))
        {
            string text = Encoding.UTF8.GetString(package[part]);
            for (int start = text.IndexOf("<cx:geography", StringComparison.Ordinal); start >= 0; start = text.IndexOf("<cx:geography", start + 1, StringComparison.Ordinal))
            {
                int end = text.IndexOf("</cx:geography>", start, StringComparison.Ordinal);
                found.Add(end < 0 ? text[start..(text.IndexOf('>', start) + 1)] : text[start..end]);
            }
        }

        return [.. found];
    }
}
