// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.Json;
using PowerSharp.Conformance.Text.Calibration;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The 17 underlines and the two strikes as PowerPoint for macOS draws them (T12.25.06, spec 12 section 6.15.1). The numbers are in
/// docs/research/layout-calibration/warps-decorations.md; the warps are compared with pictures of PowerPoint by WarpVisualTests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class CalibrationDecorationTests
{
    // PowerPoint for macOS puts the edges on whole points and the baseline on a grid of 0.96 pt.
    private const double Edge = 1.5;

    [TestMethod]
    [Requirement("FR-LYT-291")]
    [DataRow("Arial")]
    [DataRow("Times New Roman")]
    public void Decorations_LieWherePowerPointDrawsThem(string font)
    {
        JsonElement[] fonts = [.. CalibrationData.Root.GetProperty("fonts").EnumerateArray().Where(item => item.GetProperty("font").GetString() == font)];
        using FontProvider provider = CalibrationData.OpenFonts(fonts, " Hgowtx");
        JsonElement[] items = [.. CalibrationData.Root.GetProperty("decorations").EnumerateArray().Where(item => item.GetProperty("font").GetString() == font)];
        Assert.HasCount(2 * 19, items);
        var differences = new List<string>();
        foreach (JsonElement item in items)
        {
            string style = item.GetProperty("style").GetString()!;
            LayoutRunStyle run = CalibrationData.Style(font, item.GetProperty("size").GetSingle()) with { Underline = GetUnderline(style), Strike = GetStrike(style) };
            TextLayout layout = TextLayoutEngine.Layout(
                new TextLayoutInput { TextRectangle = new SizeF(900, 300), Box = CalibrationData.Box(LayoutAnchor.Top), Paragraphs = [CalibrationData.Paragraph("Hxg two", run)] },
                provider);
            float baseline = layout.Lines[0].BaselinePt;
            RectangleF[] actual = [.. layout.GetDecorations().SelectMany(decoration => GetFigures(decoration.Outline, baseline)).OrderBy(static box => box.X).ThenBy(static box => box.Y)];
            RectangleF[] expected = [.. item.GetProperty("boxes").EnumerateArray().Select(static box => RectangleF.FromEdges(box[0].GetSingle(), box[2].GetSingle(), box[1].GetSingle(), box[3].GetSingle()))];
            double thickness = fonts[0].GetProperty("underline")[1].GetDouble() * run.SizePt / 2048;

            // PowerPoint for macOS repeats a pattern of whole points, so its dashes run ahead by up to a point each; those of Windows do not.
            double pattern = style.StartsWith('d') && style is not ("dbl" or "dblStrike") ? 4.5 : 0;
            double wave = style.StartsWith("wavy", StringComparison.Ordinal) ? 4 * thickness : 0;

            // It also draws under the spaces with "words", which PowerPoint for Windows leaves out: the right edge is that of the whole text there.
            RectangleF[] compared = style == "words" ? [RectangleF.FromEdges(actual[0].X, actual[0].Y, actual[^1].Right, actual[0].Bottom)] : actual;
            for (int i = 0; i < expected.Length; i++)
            {
                if (Math.Abs(compared[i].X - expected[i].X) > Edge + (i * pattern)
                    || Math.Abs(compared[i].Right - expected[i].Right) > Edge + (i * pattern) + pattern + wave
                    || Math.Abs(compared[i].Y - expected[i].Y) > Edge
                    || Math.Abs(compared[i].Bottom - expected[i].Bottom) > Edge)
                {
                    differences.Add(FormattableString.Invariant($"{style} {run.SizePt} box {i}: {compared[i]} for {expected[i]}"));
                }
            }
        }

        Assert.IsEmpty(differences, string.Join("; ", differences));
    }

    // The boxes of the figures, down from the baseline.
    private static List<RectangleF> GetFigures(Path path, float baseline)
    {
        var result = new List<RectangleF>();
        (Vector2 least, Vector2 greatest) = (default, default);
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            int count = verb switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
            if (verb == PathVerb.MoveTo)
            {
                Add();
                (least, greatest) = (path.Points[next], path.Points[next]);
            }

            foreach (Vector2 point in path.Points.Slice(next, count))
            {
                (least, greatest) = (Vector2.Min(least, point), Vector2.Max(greatest, point));
            }

            next += count;
        }

        Add();
        return result;

        void Add()
        {
            if (greatest != least)
            {
                result.Add(RectangleF.FromEdges(least.X, least.Y - baseline, greatest.X, greatest.Y - baseline));
            }
        }
    }

    private static UnderlineStyle GetUnderline(string style)
    {
        return style switch
        {
            "words" => UnderlineStyle.Words,
            "sng" => UnderlineStyle.Single,
            "dbl" => UnderlineStyle.Double,
            "wavyDbl" => UnderlineStyle.WavyDouble,
            "sngStrike" or "dblStrike" => UnderlineStyle.None,
            _ => Enum.Parse<UnderlineStyle>(style, ignoreCase: true),
        };
    }

    private static StrikeStyle GetStrike(string style)
    {
        return style switch { "sngStrike" => StrikeStyle.Single, "dblStrike" => StrikeStyle.Double, _ => StrikeStyle.None };
    }
}
