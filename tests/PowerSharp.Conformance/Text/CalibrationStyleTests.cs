// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Conformance.Text.Calibration;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// Raised, reduced, bold and italic text as PowerPoint for macOS draws it (T12.25.03): <c>SuperSubScale</c>, <c>SmallCapsScale</c>, <c>SyntheticBoldStrength</c> and
/// <c>SyntheticObliqueAngle</c>. The numbers are in docs/research/layout-calibration/styles.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class CalibrationStyleTests
{
    // PowerPoint writes positions on a grid of 0.96 pt.
    private const double Grid = 0.97;

    [TestMethod]
    [Requirement("FR-LYT-294")]
    public void RaisedText_HasTheSizeAndPlaceOfPowerPoint()
    {
        foreach (JsonElement item in Items("shifts"))
        {
            float size = item.GetProperty("size").GetSingle();
            LayoutRunStyle style = CalibrationData.Style("Arial", size);
            GlyphRun[] runs = Runs(style with { BaselineShift = item.GetProperty("percent").GetInt32() / 100f }, style);
            Assert.AreEqual(item.GetProperty("shiftedSize").GetDouble(), runs[0].EmSize, 0.01, item.ToString());
            Assert.AreEqual(item.GetProperty("raised").GetDouble(), runs[1].Origin.Y - runs[0].Origin.Y, Grid, item.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-293")]
    public void SmallCapitals_HaveTheSizeOfPowerPoint()
    {
        foreach (JsonElement item in Items("smallCaps"))
        {
            float size = item.GetProperty("size").GetSingle();
            GlyphRun run = Runs(CalibrationData.Style("Arial", size) with { Caps = LayoutCaps.Small }, null, "abc")[0];

            // PowerPoint for macOS rounds the size to whole points, that for Windows does not.
            Assert.AreEqual(item.GetProperty("capitals").GetDouble(), run.EmSize, 0.5, item.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-295")]
    [Requirement("FR-LYT-296")]
    public void SyntheticStyles_HaveTheStrengthAndSlopeOfPowerPoint()
    {
        foreach (JsonElement item in Items("synthetic"))
        {
            float size = item.GetProperty("size").GetSingle();
            LayoutRunStyle style = CalibrationData.Style("Arial", size);
            GlyphRun bold = Runs(style with { Bold = true }, null)[0];
            GlyphRun italic = Runs(style with { Italic = true }, null)[0];

            Assert.AreEqual(item.GetProperty("slope").GetDouble(), Math.Tan(italic.SyntheticStyle.ObliqueAngle), 0.001, item.ToString());

            // PowerPoint strokes the outline 0.02 em + 0.12 pt wide; one strength in ems agrees at the sizes of text.
            if (size <= 40)
            {
                Assert.AreEqual(item.GetProperty("boldStroke").GetDouble(), bold.SyntheticStyle.BoldWidth * size, 0.1, item.ToString());
            }
        }
    }

    private static JsonElement[] Items(string name)
    {
        return [.. CalibrationData.Root.GetProperty(name).EnumerateArray()];
    }

    private static GlyphRun[] Runs(LayoutRunStyle first, LayoutRunStyle? second, string text = "Hxg")
    {
        using FontProvider fonts = CalibrationData.OpenFonts(CalibrationData.Root.GetProperty("fonts").EnumerateArray().Take(1), "HxgabcABC");
        var inlines = new List<LayoutInline> { new LayoutInline.Text(text, first, 0, text.Length) };
        if (second is not null)
        {
            inlines.Add(new LayoutInline.Text(text, second, text.Length, text.Length));
        }

        TextLayout layout = TextLayoutEngine.Layout(
            new TextLayoutInput
            {
                TextRectangle = new SizeF(900, 300),
                Box = CalibrationData.Box(LayoutAnchor.Top),
                Paragraphs = [new LayoutParagraph(new LayoutParagraphStyle(), inlines, first, null, 0)],
            },
            fonts);
        return [.. layout.GlyphRuns.Select(static run => run.Run)];
    }
}
