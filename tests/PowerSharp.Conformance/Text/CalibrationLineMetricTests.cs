// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Conformance.Text.Calibration;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The lines of 30 fonts as PowerPoint for macOS places them (T12.25.02, TR-LYT-006): <c>LineMetricsSource</c>, <c>PercentSpacingPlacement</c>,
/// <c>ExactSpacingBaseline</c>, <c>SpacePercentBase</c> and <c>HonorSpaceFirstLastParagraph</c>. The numbers are in docs/research/layout-calibration/line-metrics.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class CalibrationLineMetricTests
{
    private const double Tolerance = 0.5;

    private static readonly string[] s_text = ["Hxgaa", "Hxgbb", "Hxgcc"];

    // The columns of the deck: line spacing, space before, space after.
    private static readonly LayoutParagraphStyle[] s_rules =
    [
        Rule(Percent(1)),
        Rule(Percent(0.8f)),
        Rule(Percent(1.5f)),
        Rule(Points(20)),
        Rule(Points(50)),
        Rule(Percent(1), Percent(0.5f), Percent(0.25f)),
        Rule(Percent(1), Points(11), Points(6)),
        Rule(Percent(1), Points(11), Points(6)),
    ];

    [TestMethod]
    [Requirement("TR-LYT-006")]
    [Requirement("FR-LYT-200")]
    [Requirement("FR-LYT-201")]
    public void Baselines_AreThoseOfPowerPoint()
    {
        // With USE_TYPO_METRICS and a line gap the platforms differ: see the next test.
        JsonElement[] fonts = [.. Fonts().Where(static font => !HasTypographicLineGap(font))];
        Assert.IsGreaterThanOrEqualTo(20, fonts.Length);
        (int close, int all, string report) = Compare(fonts, font => font);
        Assert.IsGreaterThanOrEqualTo(0.95 * all, close, report);
    }

    /// <summary>
    /// PowerPoint for macOS leaves the line gap out of the ascent of a font with USE_TYPO_METRICS; PowerPoint for Windows, whose measure is the default, counts it.
    /// Without the gap in the font, the lines agree here too, so that the gap is the whole difference.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-200")]
    public void TypographicLineGap_IsTheOnlyDifferenceToMacOS()
    {
        JsonElement[] fonts = [.. Fonts().Where(HasTypographicLineGap)];
        Assert.IsNotEmpty(fonts);
        (int with, int all, _) = Compare(fonts, static font => font);
        (int without, _, string report) = Compare(fonts, WithoutLineGap);
        Assert.IsLessThan(0.95 * all, with, "The platforms agree now: join the two tests.");
        Assert.IsGreaterThanOrEqualTo(0.95 * all, without, report);
    }

    private static JsonElement[] Fonts()
    {
        return [.. CalibrationData.Root.GetProperty("lines").EnumerateArray()];
    }

    private static bool HasTypographicLineGap(JsonElement font)
    {
        return font.GetProperty("useTypoMetrics").GetBoolean() && font.GetProperty("typo")[2].GetInt32() != 0;
    }

    private static JsonElement WithoutLineGap(JsonElement font)
    {
        JsonObject changed = System.Text.Json.Nodes.JsonObject.Create(font)!;
        changed["typo"]!.AsArray()[2] = 0;
        return JsonSerializer.SerializeToElement(changed);
    }

    private static (int Close, int All, string Report) Compare(JsonElement[] fonts, Func<JsonElement, JsonElement> change)
    {
        using FontProvider provider = CalibrationData.OpenFonts([.. fonts.Select(change)], "Hxgabc");
        (int close, int all) = (0, 0);
        var report = new List<string>();
        foreach (JsonElement font in fonts)
        {
            string name = font.GetProperty("font").GetString()!;
            LayoutRunStyle style = CalibrationData.Style(name, 24);
            foreach ((string anchor, LayoutAnchor place) in new[] { ("top", LayoutAnchor.Top), ("bottom", LayoutAnchor.Bottom) })
            {
                for (int rule = 0; rule < s_rules.Length; rule++)
                {
                    TextLayout layout = TextLayoutEngine.Layout(
                        new TextLayoutInput
                        {
                            TextRectangle = new SizeF(110, 500),
                            Box = CalibrationData.Box(place) with { SpaceFirstLastParagraph = rule == 7 },
                            Paragraphs = [.. s_text.Select((text, i) => CalibrationData.Paragraph(text, style, s_rules[rule], index: i))],
                        },
                        provider);
                    double[] expected = [.. font.GetProperty(anchor)[rule].EnumerateArray().Select(static value => value.GetDouble())];
                    double[] actual = [.. CalibrationData.Lines(layout, s_text).Select(static line => line.Y)];
                    Assert.HasCount(expected.Length, actual, name);
                    all += expected.Length;
                    int good = expected.Zip(actual).Count(static pair => Math.Abs(pair.First - pair.Second) <= Tolerance);
                    close += good;
                    if (good < expected.Length)
                    {
                        report.Add(FormattableString.Invariant($"{name} {anchor} {rule}: {string.Join('/', actual.Select(static y => y.ToString("F2", CultureInfo.InvariantCulture)))} for {string.Join('/', expected)}"));
                    }
                }
            }
        }

        return (close, all, string.Join("; ", report.Take(12)));
    }

    private static LayoutParagraphStyle Rule(LayoutSpacing line, LayoutSpacing before = default, LayoutSpacing after = default)
    {
        return new LayoutParagraphStyle { LineSpacing = line, SpaceBefore = before, SpaceAfter = after };
    }

    private static LayoutSpacing Percent(float value)
    {
        return new LayoutSpacing(IsPoints: false, value);
    }

    private static LayoutSpacing Points(float value)
    {
        return new LayoutSpacing(IsPoints: true, value);
    }
}
