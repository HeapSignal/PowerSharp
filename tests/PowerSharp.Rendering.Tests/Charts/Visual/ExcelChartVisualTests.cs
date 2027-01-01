// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>
/// Imported charts beside the pictures that Excel exports of them (T31.29.06, TR-IMP-014): one chart of every type of Excel, made by
/// <c>eng/windows/office/New-ExcelImportFixtures.ps1</c>. The workbook is in the corpus with the tag <c>feature:excel-chart-types</c> and the pictures with
/// <c>feature:excel-chart-types-reference</c>; the folder that <c>POWERSHARP_VISUAL_REFERENCE</c> names can have both, in <c>excel-chart-types</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-IMP-014")]
public sealed class ExcelChartVisualTests
{
    // The pictures have 192 dots for an inch.
    private const double PixelsPerPoint = 192 / 72.0;

    // Excel draws the chart one dot of the screen (1/96 inch) smaller than the picture, a quarter of it from the left and the top edge (measured with the grid lines).
    private static readonly Length s_inset = Length.FromPoints(0.5 / PixelsPerPoint);

    // Where the limit is not reached. PowerPoint's own drawing of the imported charts was compared with Excel's pictures too (16.0.20729): it has 0.97 to 0.99 for the other types.
    private static readonly Dictionary<string, string> s_exceptions = new()
    {
        ["-4102"] = "Excel exports a pie in perspective smaller and with an empty band at the left. PowerPoint has 0.89 too, and ours agrees with it (0.99).",
        ["70"] = "As -4102: PowerPoint has 0.88.",
        ["78"] = "Excel gives an area in perspective more room at the right. PowerPoint has 0.91 too, and ours agrees with it (0.99).",
        ["79"] = "As 78: PowerPoint has 0.92.",
        ["60"] = "The upper sides of bars in perspective are a little higher than in Excel and PowerPoint; the rule is not known.",
        ["87"] = "The shine of bubbles in perspective is simpler than in Excel and PowerPoint.",
        ["117"] = "PowerPoint has 0.94 too: the newer types are one dot lower than in Excel. Ours has smaller keys in the legend.",
        ["118"] = "As 117: PowerPoint has 0.92.",
        ["119"] = "As 117: PowerPoint has 0.90.",
        ["120"] = "As 117: PowerPoint has 0.95.",
        ["121"] = "As 117: PowerPoint has 0.92.",
        ["122"] = "As 117: PowerPoint has 0.91.",
        ["123"] = "As 117: PowerPoint has 0.94.",
    };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryType_LooksAsInExcel()
    {
        using var pictures = ReferencePictures.Open("excel-chart-types", "excel");
        byte[] file = pictures.Read("excel-chart-types.xlsx") ?? PowerPointRenders.File("excel-chart-types").ReadAllBytes();
        using var workbook = Workbook.Open(new MemoryStream(file, writable: false));
        var scores = new List<(string Name, double Ssim)>();
        foreach (string path in pictures.Names.Where(static name => name.EndsWith(".png", StringComparison.Ordinal)))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            RgbaImage expected = ExpectedPictures.Decode(pictures.Read(path)!);
            RgbaImage actual = Draw(workbook, name, expected.Width, expected.Height);
            scores.Add((name, Ssim.Compute(expected, actual)));
            if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } output)
            {
                File.WriteAllBytes(Path.Combine(output, name + ".png"), ExpectedPictures.Encode(actual));
            }
        }

        string text = string.Join('\n', scores.OrderBy(static score => score.Ssim).Select(static score => string.Create(CultureInfo.InvariantCulture, $"{score.Name} {score.Ssim:0.0000}")));
        TestContext.WriteLine(text);
        Assert.IsNotEmpty(scores);
        string[] below = [.. scores.Where(static score => score.Ssim < 0.95).Select(static score => score.Name["Chart ".Length..])];
        CollectionAssert.AreEquivalent(s_exceptions.Keys.ToArray(), below, text);

        // The lowest score that PowerPoint's own drawing has.
        Assert.IsEmpty(scores.Where(static score => score.Ssim < 0.88), text);
    }

    private static RgbaImage Draw(Workbook workbook, string name, int width, int height)
    {
        using var deck = Presentation.Create();
        var page = new Size2D(Length.FromPoints(width / PixelsPerPoint), Length.FromPoints(height / PixelsPerPoint));
        deck.SetSlideSize(new DeckSize(page.Width, page.Height));
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        slide.DrawsMasterShapes = false;
        foreach (PowerSharp.Shapes.Shape shape in slide.Shapes.Shapes.ToList())
        {
            _ = slide.Shapes.Shapes.Remove(shape);
        }

        string sheet = workbook.Worksheets.Single(sheet => sheet.Charts.Any(chart => chart.Name == name)).Name;
        _ = WorkbookImporter.ImportChart(slide.Shapes.Shapes, workbook, new WorkbookChartSelector(sheet, Name: name), new WorkbookChartImportOptions
        {
            Bounds = new Rect2D(s_inset, s_inset, page.Width - (s_inset * 4), page.Height - (s_inset * 4)),
            ThemeColors = ThemeColorPolicy.KeepSourceColors,
        });
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = width, Height = height });
        var copy = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            image.Pixels.GetRowSpan(y)[..(4 * width)].CopyTo(copy.Pixels.AsSpan(4 * width * y));
        }

        return copy;
    }
}
