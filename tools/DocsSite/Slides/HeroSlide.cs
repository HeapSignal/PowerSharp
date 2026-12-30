// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.DocsSite.Slides;

/// <summary>The slide of the first page. What stands between the marks is shown beside it, and a mark <c>//@name</c> says which shape the lines below it make.</summary>
internal static class HeroSlide
{
    public static Presentation Build()
    {
        Presentation deck = SlideGallery.NewDeck();
        //<hero>
        SlideLayout blank = deck.Layouts.First(
            layout => layout.LayoutType == SlideLayoutKind.Blank);
        Slide slide = deck.Slides.Add(blank);
        ShapeList shapes = slide.Shapes.Shapes;
        slide.Background.SetFill(Gradient(60, "06222A", "0F545A"));

        //@Title
        VectorShape title = shapes.AddTextBox(
            Inches(0.75, 0.6, 7.4, 1.9),
            "The harbor is busiest before seven");
        RunProperties words = title.TextBody!
            .Paragraphs[0].Runs.First().Properties;
        words.Size = Length.FromPoints(54);
        words.Bold = true;
        words.Fill = Fill.Solid(ColorSpec.FromHex("F4FAF8"));

        //@Chart
        double[] boats =
        [
            3, 4, 6, 9, 14, 19, 26, 33, 38, 36, 31, 27, 24, 20,
            17, 15, 13, 12, 10, 9, 9, 8, 7, 7, 6, 6, 5, 5,
        ];
        var time = new TimeOnly(4, 0);
        var data = new NewChartData(
            [.. boats.Select((_, i) => $"{time.AddMinutes(15 * i):H:mm}")],
            [new NewChartSeries("Boats", [.. boats])]);
        Chart chart = shapes.AddChart(
            ChartVariant.ClusteredColumn,
            Inches(0.35, 2.5, 12.6, 4.8), data).Chart;
        chart.Series[0].Format.Fill =
            Gradient(90, "FFD9A0", "FF8A5C", "7A3F56");

        //@Note
        VectorShape note = shapes.AddTextBox(
            Inches(8.3, 0.95, 4.4, 3.2), "38\nboats leave at six");
        note.TextBody!.Paragraphs[0].Runs.First().Properties.Size =
            Length.FromPoints(166);

        //@Line
        Connector line = shapes.AddLine(
            Point(4.42, 2.87), Point(8.3, 2.87));
        line.Format.Line = LineProperties.Solid(
            ColorSpec.FromHex("FFD9A0"), Length.FromPoints(2));
        //</hero>
        (title.Name, note.Name, line.Name) = ("Title", "Note", "Line");
        shapes.OfType<ChartShape>().Single().Name = "Chart";
        SlideGallery.Finish(title, note, chart);
        return deck;
    }

    //<box>
    private static Rect2D Inches(
        double x, double y, double width, double height)
    {
        return new Rect2D(
            Length.FromInches(x), Length.FromInches(y),
            Length.FromInches(width), Length.FromInches(height));
    }

    private static Point2D Point(double x, double y)
    {
        return new(Length.FromInches(x), Length.FromInches(y));
    }

    private static GradientFill Gradient(double degrees, params string[] colors)
    {
        return Fill.LinearGradient(Angle.FromDegrees(degrees),
            [.. colors.Select((color, i) => new GradientStop(
                Ratio.FromFraction((double)i / (colors.Length - 1)),
                ColorSpec.FromHex(color)))]);
    }
    //</box>
}
