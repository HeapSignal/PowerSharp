// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The deck and the measurements for the open questions 1 to 4 of chapter 24 (T24.26.06): empty placeholders, the shades of path fills, the parts of compound lines, and the lines under and through text.
/// The report has what PowerPoint drew beside what we draw, in points, so that a value can be read from it; the limit holds for the chosen values.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-006")]
public sealed class CalibrationStudy
{
    // PowerPoint 16.0 build 20729 gives a wave a period of whole pixels: 53, 40 and 26 for the three waves at 4000 pixels, where 53.75, 40.25 and 26.83 are asked for, so its waves leave ours along the
    // line. That depends on the size of the picture and is not reproduced (spec 24, open question 4).
    internal static readonly VisualFixture Fixture = new("scene-calibration", "Scene", CreateDeck, 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false, Ignored = "underline Wavy" };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ChosenValues_LookAsInPowerPoint()
    {
        using Presentation deck = Fixture.Load();
        var report = new StringBuilder("| Shape | PowerPoint | PowerSharp |\n|---|---|---|\n");
        foreach ((int page, RgbaImage expected, RgbaImage actual) in Fixture.PowerPointPages(deck))
        {
            foreach (Shape shape in VisualFixture.Shapes(deck, page))
            {
                _ = report.Append(CultureInfo.InvariantCulture, $"| {shape.Name} | {Measure(deck, shape, expected)} | {Measure(deck, shape, actual)} |\n");
            }
        }

        TestContext.WriteLine(report.ToString());
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    // The measurement itself: a line of three parts is read as it was drawn.
    [TestMethod]
    public void Column_IsReadInPoints()
    {
        RgbaImage picture = new(20, 40);
        for (int i = 0; i < 20 * 40; i++)
        {
            byte value = (i / 20) is (>= 10 and < 14) or (>= 16 and < 18) ? (byte)0 : (byte)255;
            picture[i % 20, i / 20] = (value, value, value, 255);
        }

        Assert.AreEqual("5 FFFFFF, 2 000000, 1 FFFFFF, 1 000000, 11 FFFFFF", Column(picture, 0.5, 2));
    }

    // Lines cross the middle of their shape; the four sides of a bevel have the four shades.
    private static string Measure(Presentation deck, Shape shape, RgbaImage picture)
    {
        (int x, int y, int width, int height) = Fixture.Area(deck, shape, picture);
        RgbaImage part = picture.Crop(x, y, width, height);
        if (!shape.Name.StartsWith("shades", StringComparison.Ordinal))
        {
            return Column(part, 0.5, picture.Width / 960.0);
        }

        return string.Join(' ', new[] { (0.5, 0.06), (0.05, 0.5), (0.5, 0.5), (0.95, 0.5), (0.5, 0.94) }.Select(at => Hex(part[(int)(at.Item1 * width), (int)(at.Item2 * height)])));
    }

    // The runs of one color from top to bottom, without the pixels that are only an edge.
    private static string Column(RgbaImage picture, double at, double scale)
    {
        int x = (int)(at * picture.Width);
        List<(string Color, int Length)> runs = [];
        for (int y = 0; y < picture.Height; y++)
        {
            string color = Hex(picture[x, y]);
            if (runs.Count > 0 && runs[^1].Color == color)
            {
                runs[^1] = (color, runs[^1].Length + 1);
            }
            else
            {
                runs.Add((color, 1));
            }
        }

        return string.Join(", ", runs.Where(static run => run.Length > 1).Select(run => string.Create(CultureInfo.InvariantCulture, $"{run.Length / scale:0.##} {run.Color}")));
    }

    private static string Hex((byte R, byte G, byte B, byte A) pixel)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{pixel.R:X2}{pixel.G:X2}{pixel.B:X2}");
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();

        // 1: an empty placeholder with a fill and a line, beside a filled one.
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.Shapes.Shapes.Count(static shape => shape.Placeholder is not null) > 1));
        int index = 0;
        foreach (VectorShape placeholder in slide.Shapes.Shapes.OfType<VectorShape>())
        {
            placeholder.Name = "placeholder " + (index == 0 ? "empty" : "with text");
            placeholder.Format.Fill = Fill.Solid(Rgb(0xF4, 0xB1, 0x83));
            placeholder.Format.Line = Line(3, Rgb(0x20, 0x60, 0xA0));
            if (index++ > 0)
            {
                placeholder.TextBody!.SetText("Text");
            }
        }

        // 2: the path fills. The four sides of a bevel are lightenLess, lighten, darkenLess and darken.
        slide = AddSlide(deck);
        PowerSharp.Primitives.Colors.ColorSpec[] colors = [Rgb(0x44, 0x72, 0xC4), Rgb(0xC0, 0x30, 0x20), Rgb(0x70, 0xAD, 0x47), Rgb(0x80, 0x80, 0x80), Rgb(0x20, 0x20, 0x20), Rgb(0xE8, 0xE8, 0xE8)];
        for (int i = 0; i < colors.Length; i++)
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Bevel, Bounds(30 + (i % 3 * 305), 30 + (i / 3 * 250), 270, 200));
            shape.Name = string.Create(CultureInfo.InvariantCulture, $"shades {i + 1}");
            shape.Format.Fill = Fill.Solid(colors[i]);
            shape.Format.Line = new LineProperties(fill: Fill.None);
        }

        // 3: the compound lines at three widths.
        slide = AddSlide(deck);
        CompoundLine[] compounds = Enum.GetValues<CompoundLine>();
        double[] widths = [6, 12, 24];
        for (int i = 0; i < compounds.Length * widths.Length; i++)
        {
            CompoundLine compound = compounds[i / widths.Length];
            double width = widths[i % widths.Length];
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Line, Bounds(40 + (i % 3 * 305), 60 + (i / 3 * 100), 260, 0));
            shape.Name = string.Create(CultureInfo.InvariantCulture, $"line {compound} {width}");
            shape.Format.Line = Line(width, Rgb(0, 0, 0)).With(compound: compound);
        }

        // 4: the lines under and through text. Letters without parts below the line leave them free in the middle.
        slide = AddSlide(deck);
        TextUnderline[] underlines = [.. Enum.GetValues<TextUnderline>().Where(static one => one is not (TextUnderline.None or TextUnderline.Unknown))];
        for (int i = 0; i < underlines.Length + 2; i++)
        {
            string name = i < underlines.Length ? "underline " + underlines[i] : i == underlines.Length ? "strike" : "double strike";
            VectorShape shape = AddText(slide, name, 30 + (i % 3 * 305), 10 + (i / 3 * 74), 290, 70, "nnnnnnnn", 44, frame: false);
            RunProperties run = shape.TextBody!.Paragraphs[0].Runs.First().Properties;
            if (i < underlines.Length)
            {
                run.Underline = underlines[i];
            }
            else
            {
                run.Strike = i == underlines.Length ? TextStrike.Single : TextStrike.Double;
            }
        }

        return deck;
    }
}
