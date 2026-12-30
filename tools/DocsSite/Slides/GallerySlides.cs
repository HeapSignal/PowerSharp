// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.DocsSite.Slides;

/// <summary>A slide of the sheet on the first page: its name, the guide that explains it, the line of code that matters, what is to be seen on it, and how it is made.</summary>
internal sealed record GallerySlide(string Name, string Guide, string Code, string Picture, Action<Slide> Build);

/// <summary>The slides that show what can stand on a slide. Each is made by the code that its caption names.</summary>
internal static class GallerySlides
{
    public static IReadOnlyList<GallerySlide> All { get; } =
    [
        new("Charts with their workbook", "docs/guide/charts.md", "shapes.AddChart(ChartVariant.Waterfall, bounds, data)", "A waterfall chart: 100 euro of tickets, less crew, fuel and harbor fees, leave 23.", Waterfall),
        new("SmartArt", "docs/guides/smartart.md", "shapes.AddSmartArt(bounds, SmartArtLayout.BasicChevronProcess, steps)", "Four chevrons in a row: Load, Check, Cast off, Report.", Process),
        new("Tables", "docs/guides/tables.md", "shapes.AddTableFromData(rows, bounds)", "A table of four ferries with their lines, times, piers and seats.", Timetable),
        new("Equations you can edit", "docs/guides/math.md", "EquationItem.FromLatex(@\"x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}\")", "The formula for the roots of a quadratic equation.", Equation),
        new("Fills, lines and effects", "docs/guides/themes-and-formatting.md", "shape.Format.Fill = Fill.LinearGradient(angle, stops)", "A sun, a cloud, a wave and a moon, each filled with a gradient of two theme colors.", Effects),
        new("Treemaps and sunbursts", "docs/guide/charts/rendering.md", "shapes.AddChart(ChartVariant.Treemap, bounds, data)", "A treemap of the cargo, with a larger tile for a larger share.", Treemap),
    ];

    private static void Waterfall(Slide slide)
    {
        Title(slide, "Where the ticket money goes");
        var data = new NewChartData(["Tickets", "Crew", "Fuel", "Harbor fees", "Left"], [new NewChartSeries("Euro", [100, -38, -27, -12, 23])]);
        Plain(slide.Shapes.Shapes.AddChart(ChartVariant.Waterfall, Inches(0.7, 1.7, 11.9, 5.2), data).Chart);
    }

    private static void Process(Slide slide)
    {
        Title(slide, "From quay to open sea");
        var steps = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Load"), new SmartArtNodeSpec("Check"), new SmartArtNodeSpec("Cast off"), new SmartArtNodeSpec("Report")] };
        _ = slide.Shapes.Shapes.AddSmartArt(Inches(0.7, 2.2, 11.9, 3.6), SmartArtLayout.BasicChevronProcess, steps);
    }

    private static void Timetable(Slide slide)
    {
        Title(slide, "Ferries this morning");
        string[][] rows = [["Line", "Leaves", "Pier", "Seats"], ["North shore", "6:00", "2", "240"], ["Lighthouse", "6:20", "5", "85"], ["Old town", "6:45", "1", "310"], ["Islands", "7:10", "4", "420"]];
        Table table = slide.Shapes.Shapes.AddTableFromData(rows, Inches(0.7, 1.9, 11.9, 4.4));
        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < rows[row].Length; column++)
            {
                table[row, column].TextBody!.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(24);
            }
        }
    }

    private static void Equation(Slide slide)
    {
        Title(slide, "Both roots at once");
        VectorShape box = slide.Shapes.Shapes.AddTextBox(Inches(0.7, 2.3, 11.9, 3.4), "");
        var formula = EquationItem.FromLatex(@"x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}", display: true);
        _ = box.TextBody!.InsertMathParagraph(0, formula);
        foreach (PowerSharp.RichText.Paragraph paragraph in box.TextBody.Paragraphs)
        {
            paragraph.Properties.DefaultRunProperties.Size = Length.FromPoints(66);
        }
    }

    private static void Effects(Slide slide)
    {
        Title(slide, "Drawn from the theme");
        PresetShape[] shapes = [PresetShape.Sun, PresetShape.Cloud, PresetShape.Wave, PresetShape.Moon];
        ThemeColorName[] from = [ThemeColorName.Accent2, ThemeColorName.Accent5, ThemeColorName.Accent1, ThemeColorName.Accent6];
        ThemeColorName[] to = [ThemeColorName.Accent3, ThemeColorName.Accent1, ThemeColorName.Accent4, ThemeColorName.Dark1];
        for (int i = 0; i < shapes.Length; i++)
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(shapes[i], Inches(0.8 + (3.05 * i), 2.5, 2.5, 2.7));
            shape.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(60), new GradientStop(Ratio.Zero, ColorSpec.FromScheme(from[i])), new GradientStop(Ratio.One, ColorSpec.FromScheme(to[i])));
            shape.Format.Line = new LineProperties { Fill = Fill.None };
        }
    }

    private static void Treemap(Slide slide)
    {
        Title(slide, "What the ships carry");
        // The labels of a treemap are dark, so its first color is a light one.
        slide.Presentation!.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(0xA9, 0xB0, 0xFF);
        var data = new NewChartData([new NewChartSeries("Tons", [34, 21, 18, 26, 12, 9, 15])])
        {
            Levels = [["Oranges", "Coffee", "Rice", "Timber", "Steel", "Bricks", "Post"], ["Food", null, null, "Building", null, null, "Mail"]],
        };
        Plain(slide.Shapes.Shapes.AddChart(ChartVariant.Treemap, Inches(0.7, 1.7, 11.9, 5.2), data).Chart);
    }

    private static void Plain(Chart chart)
    {
        chart.RemoveTitle();
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(18);
    }

    private static void Title(Slide slide, string text)
    {
        VectorShape title = slide.Shapes.Shapes.AddTextBox(Inches(0.7, 0.5, 11.9, 1), text);
        title.TextBody!.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(40);
        title.TextBody.Paragraphs[0].Runs.First().Properties.Bold = true;
    }

    private static Rect2D Inches(double x, double y, double width, double height)
    {
        return new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }
}
