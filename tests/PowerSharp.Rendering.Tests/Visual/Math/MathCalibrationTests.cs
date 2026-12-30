// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Text.Fonts;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Equations;

/// <summary>
/// The spaces between atoms of every pair of classes and the letters without a style, measured in PowerPoint's picture and in ours (T19.21.02, open questions 4 and 5 of chapter 19). The deck is drawn
/// at 300 dots an inch, so a pixel is 0.005 em of its 48 points. <c>docs/research/math/calibration.md</c> takes the table that the test writes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class MathCalibrationTests
{
    /// <summary>The most that a space may differ, in em.</summary>
    private const double Tolerance = 0.02;

    private const double Size = 48;

    private const string Greek = "\u0393\u0394\u0398\u039B\u039E\u03A0\u03A3\u03A6\u03A8\u03A9";

    /// <summary>Pairs of atom classes, each between letters whose ink ends straight.</summary>
    private static readonly (string Name, string Latex)[] s_spaces =
    [
        ("ord ord", "HH"), ("ord bin ord", "H+H"), ("ord rel ord", "H=H"), ("ord punct ord", "H,H"), ("ord open ord close ord", "H(H)H"), ("unary", "-H"), ("rel unary", "H=-H"), ("open unary close", "(-H)"),
        ("op ord", "\\sin H"), ("ord op ord", "H\\sin H"), ("ord bigop ord", "H\\sum H"), ("op open close", "\\sin(H)"), ("inner", "H\\frac{1}{2}H"), ("bin inner", "H+\\frac{1}{2}"), ("rel op", "H=\\sin H"),
        ("punct op", "H,\\sin H"), ("close bin", "(H)+H"), ("close rel", "(H)=H"), ("times", "H\\times H"), ("in", "H\\in H"), ("arrow", "H\\to H"), ("colon", "H:H"), ("script", "H_{H+H}H"), ("factorial", "H!H"),
    ];

    internal static readonly VisualFixture Fixture = new("math-calibration", "Math", CreateDeck, 0.95) { Scope = ScoreScope.Shape, Margin = 0, HasExpectedPictures = false };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-MTH-183")]
    public void SpacesBetweenAtoms_AreThoseOfPowerPoint()
    {
        AssertMathFont();
        using Presentation deck = Fixture.Load();
        List<string> faults = [];
        List<string> table = ["| Equation | PowerPoint, em | PowerSharp, em |", "|---|---|---|"];
        foreach ((int page, RgbaImage expected, RgbaImage actual) in Fixture.PowerPointPages(deck))
        {
            foreach (Shape shape in VisualFixture.Shapes(deck, page).Where(static shape => !shape.Name.StartsWith("greek", StringComparison.Ordinal)))
            {
                double[] theirs = Gaps(Crop(deck, shape, expected), expected.Width);
                double[] ours = Gaps(Crop(deck, shape, actual), actual.Width);
                string row = $"| {shape.Name} | {Text(theirs)} | {Text(ours)} |";
                table.Add(row);
                if (theirs.Length != ours.Length || theirs.Zip(ours, static (a, b) => Math.Abs(a - b)).Any(static difference => difference > Tolerance + 1e-9))
                {
                    faults.Add(row);
                }
            }
        }

        string report = string.Join('\n', table);
        TestContext.WriteLine(report);
        Assert.IsEmpty(faults, report);
    }

    // The question is only whether upper-case Greek letters without a style are those of math italic or the upright ones; the pictures of both stand below.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-MTH-184")]
    public void GreekLettersWithoutAStyle_AreThoseOfPowerPoint()
    {
        AssertMathFont();
        using Presentation deck = Fixture.Load();
        foreach ((int page, RgbaImage expected, RgbaImage actual) in Fixture.PowerPointPages(deck))
        {
            var rows = VisualFixture.Shapes(deck, page).Where(static shape => shape.Name.StartsWith("greek", StringComparison.Ordinal)).ToDictionary(static shape => shape.Name, StringComparer.Ordinal);
            if (rows.Count == 0)
            {
                continue;
            }

            (bool theirs, double least) = IsItalic(expected);
            (bool ours, _) = IsItalic(actual);
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"PowerPoint: {(theirs ? "italic" : "upright")}, similarity {least:0.000}; PowerSharp: {(ours ? "italic" : "upright")}"));
            Assert.AreEqual(theirs, ours);

            (bool Italic, double Ssim) IsItalic(RgbaImage picture)
            {
                RgbaImage row = Crop(deck, rows["greek"], picture);
                double italic = Ssim.Compute(Crop(deck, rows["greek italic"], picture), row);
                double upright = Ssim.Compute(Crop(deck, rows["greek upright"], picture), row);
                return (italic > upright, Math.Max(italic, upright));
            }
        }
    }

    /// <summary>Ends the test inconclusive without the font of the equations: they name none, so the check of the fonts of a deck does not see it.</summary>
    internal static void AssertMathFont()
    {
        if (!FontProvider.Create().GetFamilies().Any(static family => family.Name == "Cambria Math"))
        {
            Assert.Inconclusive("Cambria Math is not on this computer. It comes with Office.");
        }
    }

    // The measurement itself: two bars 10 pixels apart, a third 5 further.
    [TestMethod]
    public void Gaps_AreTheEmptyColumns()
    {
        RgbaImage image = new(100, 10);
        for (int i = 0; i < 100 * 10; i++)
        {
            byte value = (i % 100) is (>= 20 and < 30) or (>= 40 and < 50) or (>= 55 and < 60) ? (byte)0 : (byte)255;
            image[i % 100, i / 100] = (value, value, value, 255);
        }

        // 960 pixels are the 960 points of a slide.
        CollectionAssert.AreEqual(new[] { 10 / Size, 5 / Size }, Gaps(image, 960));
    }

    // Shapes of one size can differ by a pixel in the picture, so the size is rounded down.
    private static RgbaImage Crop(Presentation deck, Shape shape, RgbaImage picture)
    {
        (int x, int y, int width, int height) = Fixture.Area(deck, shape, picture);
        return picture.Crop(x, y, width & ~3, height & ~3);
    }

    // The widths of the empty columns between the first and the last ink, in em.
    private static double[] Gaps(RgbaImage picture, int slideWidth)
    {
        double[] luma = [.. Ssim.Luma(picture)];
        List<double> gaps = [];
        int last = -1;
        for (int x = 0; x < picture.Width; x++)
        {
            if (!Enumerable.Range(0, picture.Height).Any(y => luma[(y * picture.Width) + x] < 160))
            {
                continue;
            }

            if (last >= 0 && x > last + 1)
            {
                gaps.Add((x - last - 1) * 960.0 / slideWidth / Size);
            }

            last = x;
        }

        return [.. gaps];
    }

    private static string Text(double[] gaps)
    {
        return string.Join(' ', gaps.Select(static gap => gap.ToString("0.000", CultureInfo.InvariantCulture)));
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide? slide = null;
        for (int i = 0; i < s_spaces.Length; i++)
        {
            int cell = i % 12;
            slide = cell == 0 ? AddSlide(deck) : slide;
            Add(slide!, s_spaces[i].Name, 20 + (cell % 3 * 310), 20 + (cell / 3 * 128), 300, 108, EquationItem.FromLatex(s_spaces[i].Latex, display: true));
        }

        slide = AddSlide(deck);
        string stored = string.Concat(Greek.Select(static letter => char.ConvertFromUtf32(0x1D6E4 + (letter - 0x0393))));
        Add(slide, "greek", 20, 40, 900, 100, EquationItem.FromUnicodeMath(Greek, display: true));
        Add(slide, "greek italic", 20, 180, 900, 100, EquationItem.FromUnicodeMath(stored, display: true));
        Add(slide, "greek upright", 20, 320, 900, 100, EquationItem.FromLatex("\\mathrm{" + Greek + "}", display: true));
        return deck;

        static void Add(Slide slide, string name, double x, double y, double width, double height, EquationItem math)
        {
            VectorShape shape = AddText(slide, name, x, y, width, height, string.Empty, Size, frame: false);
            shape.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = PowerSharp.Primitives.Length.FromPoints(Size);
            _ = shape.TextBody.InsertMathParagraph(0, math);
        }
    }
}
