// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Conformance.Text.Calibration;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// Anchors, overflow, columns, tabs and bullets as PowerPoint for macOS places them (T12.25.05): <c>AnchorJustDist</c>, <c>ClipRectangle</c>, <c>ColumnAnchoring</c>,
/// <c>TabBeyondLine</c>, <c>BulletOverlapRule</c> and <c>PictureBulletAlignment</c>. The numbers are in docs/research/layout-calibration/boxes.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class CalibrationBoxTests
{
    private const string Characters = " .12345ABCHMabcdefghijklmnopqrstuvwxyz\u2013\u2022\u2026";
    private const string Sentence = "Hamburg quick brown fox jumps over the lazy dog";

    // PowerPoint writes positions on a grid of 0.96 pt and pictures on whole points.
    private const double Tolerance = 0.6;
    private const double WholePoints = 1.01;

    [TestMethod]
    [Requirement("FR-LYT-241")]
    public void JustifiedAndDistributedAnchors_AreTheBottom()
    {
        string[] paragraphs = ["Hxgaa", "Hxgbb", "Hxgcc"];
        foreach (JsonElement item in Cases("AnchorJustDist", 5))
        {
            AssertLines(item, Layout(item, paragraphs, 24, CalibrationData.Box(CalibrationData.Anchor(item))), paragraphs);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-243")]
    public void Overflow_KeepsTheLinesOfPowerPoint()
    {
        string[] paragraphs = [$"{Sentence}. {Sentence}. {Sentence}"];
        foreach (JsonElement item in Cases("ClipRectangle", 9))
        {
            string overflow = item.GetProperty("overflow").GetString()!;
            TextBoxSettings box = CalibrationData.Box(CalibrationData.Anchor(item)) with
            {
                InsetTopPt = 6,
                InsetBottomPt = 6,
                VerticalOverflow = overflow switch { "clip" => LayoutVerticalOverflow.Clip, "ellipsis" => LayoutVerticalOverflow.Ellipsis, _ => LayoutVerticalOverflow.Overflow },
            };
            TextLayout layout = Layout(item, paragraphs, 20, box);
            (string Text, double X, double Y)[] expected = CalibrationData.Lines(item);
            List<(string Text, double X, double Y)> actual = CalibrationData.Lines(layout, paragraphs);
            Assert.HasCount(expected.Length, actual, $"{overflow} {box.Anchor}: {string.Join('|', actual)}");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].Text.TrimEnd('\u2026'), actual[i].Text, overflow);
                Assert.AreEqual(expected[i].Y, actual[i].Y, Tolerance, $"{overflow} {box.Anchor} line {i}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-245")]
    public void Columns_HangTogetherAtTheAnchor()
    {
        string[] paragraphs = [string.Join(". ", Enumerable.Repeat(Sentence, 4))];
        foreach (JsonElement item in Cases("ColumnAnchoring", 6))
        {
            TextBoxSettings box = CalibrationData.Box(CalibrationData.Anchor(item)) with { ColumnCount = item.GetProperty("columns").GetInt32(), ColumnSpacingPt = 12 };
            AssertLines(item, Layout(item, paragraphs, 16, box), paragraphs);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void TabsBeyondTheLine_BreakBeforeTheirText()
    {
        string[] paragraphs = ["ab\t12.345"];
        foreach (JsonElement item in Cases("TabBeyondLine", 10))
        {
            LayoutTabAlignment alignment = item.GetProperty("align").GetString() switch { "r" => LayoutTabAlignment.Right, "ctr" => LayoutTabAlignment.Center, "dec" => LayoutTabAlignment.Decimal, _ => LayoutTabAlignment.Left };
            var format = new LayoutParagraphStyle { TabStops = [new LayoutTabStop(item.GetProperty("tab").GetSingle(), alignment)] };
            TextLayout layout = Layout(item, paragraphs, 20, CalibrationData.Box(LayoutAnchor.Top), format);
            RectangleF number = layout.GetRangeRectangles(0, 3, 6)[0];
            LayoutLine line = layout.Lines[^1];
            (string _, double x, double y) = CalibrationData.Lines(item)[1];
            Assert.AreEqual(x, number.X, Tolerance, item.ToString());
            Assert.AreEqual(y, line.BaselinePt, Tolerance, item.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-222")]
    public void BulletsWiderThanTheIndent_PushTheText()
    {
        string[] paragraphs = [$"{Sentence} {Sentence}"];
        foreach (JsonElement item in Cases("BulletOverlapRule", 6))
        {
            string characters = item.GetProperty("bullet").GetString()!;
            float hanging = item.GetProperty("hanging").GetSingle();
            LayoutRunStyle style = CalibrationData.Style("Arial", 24);
            var bullet = new LayoutBullet { Kind = LayoutBulletKind.Text, Text = characters, LogicalText = characters, Style = style with { SizePt = 24 * item.GetProperty("percent").GetSingle() / 100 } };
            var format = new LayoutParagraphStyle { MarginLeftPt = hanging + 10, IndentPt = -hanging };
            TextLayout layout = Layout(item, paragraphs, 24, CalibrationData.Box(LayoutAnchor.Top), format, bullet);

            // The place of the first "quick" tells where the text begins, also when nothing separates it from the bullet; "fox" or "brown" begins a line.
            (string Text, double X, double Y)[] words = CalibrationData.Lines(item);
            AssertWord(words.First(static word => word.Text == "quick"), "quick");
            AssertWord(words.First(static word => word.Text == "fox"), "fox");
            AssertWord(words.First(static word => word.Text == "lazy"), "lazy");

            void AssertWord((string Text, double X, double Y) expected, string word)
            {
                RectangleF actual = layout.GetRangeRectangles(0, paragraphs[0].IndexOf(word, StringComparison.Ordinal), word.Length)[0];
                Assert.AreEqual(expected.X, actual.X, Tolerance, $"{word}: {item}");
                Assert.Contains(line => Math.Abs(line.BaselinePt - expected.Y) <= Tolerance && actual.Y < line.BaselinePt && actual.Bottom > line.BaselinePt, layout.Lines, $"{word}: {item}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-224")]
    public void PictureBullets_StandOnTheBaseline()
    {
        foreach (JsonElement item in Cases("PictureBulletAlignment", 7))
        {
            float size = item.GetProperty("size").GetSingle();
            LayoutRunStyle style = CalibrationData.Style("Arial", size);
            var bullet = new LayoutBullet
            {
                Kind = LayoutBulletKind.Picture,
                PictureId = 0,
                PictureAspectRatio = item.GetProperty("aspect").GetSingle(),
                Style = style with { SizePt = size * item.GetProperty("percent").GetSingle() / 100 },
            };
            TextLayout layout = Layout(item, ["Hxg"], size, CalibrationData.Box(LayoutAnchor.Top), new LayoutParagraphStyle { MarginLeftPt = 100, IndentPt = -100 }, bullet);
            RectangleF actual = layout.Bullets[0].Bounds;
            double[] expected = [.. item.GetProperty("picture").EnumerateArray().Select(static value => value.GetDouble())];
            Assert.AreEqual(expected[0], actual.X, WholePoints, item.ToString());
            Assert.AreEqual(expected[1], actual.Y, WholePoints, item.ToString());
            Assert.AreEqual(expected[2], actual.Right, WholePoints, item.ToString());
            Assert.AreEqual(expected[3], actual.Bottom, WholePoints, item.ToString());
            Assert.AreEqual(layout.Lines[0].BaselinePt, actual.Bottom, 0.01, item.ToString());
        }
    }

    private static JsonElement[] Cases(string constant, int count)
    {
        JsonElement[] cases = CalibrationData.Cases(constant);
        Assert.HasCount(count, cases);
        return cases;
    }

    private static void AssertLines(JsonElement item, TextLayout layout, string[] paragraphs)
    {
        (string Text, double X, double Y)[] expected = CalibrationData.Lines(item);
        List<(string Text, double X, double Y)> actual = CalibrationData.Lines(layout, paragraphs);
        Assert.HasCount(expected.Length, actual, item.ToString());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Text, actual[i].Text, item.ToString());
            Assert.AreEqual(expected[i].X, actual[i].X, Tolerance, $"line {i}: {item}");
            Assert.AreEqual(expected[i].Y, actual[i].Y, Tolerance, $"line {i}: {item}");
        }
    }

    private static TextLayout Layout(JsonElement item, string[] paragraphs, float size, TextBoxSettings box, LayoutParagraphStyle? format = null, LayoutBullet? bullet = null)
    {
        using FontProvider fonts = CalibrationData.OpenFonts(CalibrationData.Root.GetProperty("fonts").EnumerateArray().Take(1), Characters);
        LayoutRunStyle style = CalibrationData.Style("Arial", size);
        return TextLayoutEngine.Layout(
            new TextLayoutInput
            {
                TextRectangle = CalibrationData.Size(item),
                Box = box,
                Paragraphs = [.. paragraphs.Select((text, i) => CalibrationData.Paragraph(text, style, format, bullet, i))],
            },
            fonts);
    }
}
