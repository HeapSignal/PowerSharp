// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Conformance.Text.Calibration;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// Shrunk text as PowerPoint for macOS draws it (T12.25.04): <c>AutofitSizeRounding</c> and <c>AutofitScalesSpacing</c> for 12 pairs of stored values. That the search
/// finds the stored values (<c>AutofitSteps</c>, TR-LYT-007) is not tested: docs/research/layout-calibration/autofit.md says what is missing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class AutofitReproductionTests
{
    // PowerPoint for macOS writes a baseline to steps of 0.96 pt, so one distance says little. Rounding goes both ways: over all of them it cancels out, and a wrong rule for the
    // spacing does not. The three others that were tried are 0.5 to 2.4 pt off on average.
    private const double Grid = 0.97;
    private const double MeanTolerance = 0.1;

    private static readonly string[] s_text = ["Hxgaa", "Hxgbb", "Hxgcc"];

    // The sizes of the nine boxes of a slide, and the space before each of their three paragraphs.
    private static readonly float[] s_sizes = [11, 13, 14, 16, 17, 18, 20, 24, 32];

    private static readonly LayoutParagraphStyle[] s_rules =
    [
        new(),
        new() { SpaceBefore = new LayoutSpacing(IsPoints: true, 10) },
        new() { SpaceBefore = new LayoutSpacing(IsPoints: false, 0.5f) },
    ];

    [TestMethod]
    [Requirement("FR-LYT-260")]
    [Requirement("FR-LYT-263")]
    public void SizesAndLineDistances_AreThoseOfPowerPoint()
    {
        JsonElement arial = CalibrationData.Root.GetProperty("lines").EnumerateArray().Single(static font => font.GetProperty("font").GetString() == "Arial");
        using FontProvider provider = CalibrationData.OpenFonts([arial], "Hxgabc");
        var differences = new List<double>();
        foreach (JsonElement pair in Pairs())
        {
            var autofit = new LayoutAutofit(LayoutAutofitKind.Normal, pair.GetProperty("fontScale").GetSingle(), pair.GetProperty("lineSpacingReduction").GetSingle());
            JsonElement[] boxes = [.. pair.GetProperty("boxes").EnumerateArray()];
            Assert.HasCount(s_sizes.Length, boxes);
            for (int i = 0; i < boxes.Length; i++)
            {
                LayoutRunStyle style = CalibrationData.Style("Arial", s_sizes[i]);
                TextLayout layout = TextLayoutEngine.Layout(
                    new TextLayoutInput
                    {
                        TextRectangle = new SizeF(100, 500),
                        Box = CalibrationData.Box(LayoutAnchor.Top) with { Autofit = autofit },
                        Paragraphs = [.. s_text.Select((text, line) => CalibrationData.Paragraph(text, style, s_rules[line], index: line))],
                    },
                    provider);
                float size = boxes[i][0].GetSingle();
                Assert.IsTrue(layout.GlyphRuns.All(run => run.Run.EmSize == size), FormattableString.Invariant($"{autofit.FontScale} of {s_sizes[i]} pt is {layout.GlyphRuns[0].Run.EmSize} for {size}"));
                double[] expected = Distances(boxes[i].EnumerateArray().Skip(1).Select(static value => value.GetDouble()));
                double[] actual = Distances(CalibrationData.Lines(layout, s_text).Select(static line => line.Y));
                Assert.HasCount(expected.Length, actual);
                double[] found = [.. actual.Zip(expected, static (ours, theirs) => ours - theirs)];
                Assert.IsLessThanOrEqualTo(Grid, found.Max(Math.Abs), FormattableString.Invariant($"{autofit.FontScale} {autofit.LineSpacingReduction} {s_sizes[i]} pt: {string.Join('/', actual)} for {string.Join('/', expected)}"));
                differences.AddRange(found);
            }
        }

        Assert.HasCount(324, differences);
        Assert.AreEqual(0, differences.Average(), MeanTolerance);
    }

    // From the top of the box to the first baseline, and from each baseline to the next.
    private static double[] Distances(IEnumerable<double> baselines)
    {
        double[] all = [0, .. baselines];
        return [.. all.Skip(1).Zip(all, static (next, previous) => next - previous)];
    }

    private static JsonElement[] Pairs()
    {
        return [.. CalibrationData.Root.GetProperty("autofit").EnumerateArray()];
    }
}
