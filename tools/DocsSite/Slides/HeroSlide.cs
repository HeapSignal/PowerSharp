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
        slide.Background.SetFill(Fill.LinearGradient(
            Angle.FromDegrees(45),
            new GradientStop(Ratio.Zero, ColorSpec.FromHex("1420B8")),
            new GradientStop(Ratio.One, ColorSpec.FromHex("3E55FF"))));

        //@Title
        VectorShape title = shapes.AddTextBox(
            Inches(0.7, 0.5, 11.9, 1),
            "The harbor is busiest before seven");
        Run words = title.TextBody!.Paragraphs[0].Runs.First();
        words.Properties.Size = Length.FromPoints(46);
        words.Properties.Bold = true;
        words.Properties.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF"));

        //@Chart
        var boats = new NewChartData(
            ["5:00", "6:00", "7:00", "8:00", "9:00", "10:00"],
            [new NewChartSeries("Boats", [22, 38, 27, 16, 11, 9])]);
        Chart chart = shapes.AddChart(
            ChartVariant.ClusteredColumn,
            Inches(0.5, 1.8, 8.4, 5.2), boats).Chart;
        chart.SetTitle("Boats leaving, by hour");
        DataSeries columns = chart.Series[0];
        columns.Format.Fill = Fill.Solid(
            ColorSpec.FromScheme(ThemeColorName.Accent5));
        columns.Points[1].GetOrCreateFormat().Format.Fill =
            Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent2));

        //@Note
        VectorShape note = shapes.AddGeometry(
            PresetShape.Rectangle,
            Inches(9.2, 2.1, 3.4, 1.8), "38 boats leave at 6:00");
        note.Format.Fill = Fill.Solid(
            ColorSpec.FromScheme(ThemeColorName.Accent2));

        //@Arrow
        VectorShape arrow = shapes.AddGeometry(
            PresetShape.LeftArrow, Inches(9.2, 4.3, 1.5, 0.9));
        arrow.Format.Fill = Fill.Solid(
            ColorSpec.FromScheme(ThemeColorName.Accent3));
        //</hero>
        (title.Name, note.Name, arrow.Name) = ("Title", "Note", "Arrow");
        shapes.OfType<ChartShape>().Single().Name = "Chart";
        SlideGallery.Finish(note, arrow, chart);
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
    //</box>
}
