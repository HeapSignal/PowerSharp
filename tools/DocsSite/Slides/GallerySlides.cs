// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.DocsSite.Slides;

/// <summary>A slide of the sheet on the first page: its name, the guide that explains it, the line of code that matters, what is to be seen on it, and how it is made.</summary>
internal sealed record GallerySlide(string Name, string Guide, string Code, string Picture, Action<Slide> Build);

/// <summary>The slides that show what can stand on a slide. Each is made by the code that its caption names; places and sizes are in pixels of a slide of 1280 by 720.</summary>
internal static class GallerySlides
{
    private const string Mono = "JetBrains Mono";

    public static IReadOnlyList<GallerySlide> All { get; } =
    [
        new("Scenes drawn from paths", "docs/guide/shapes-and-geometry.md", "ridge.Geometry = CustomGeometry.FromSvgPathData(path, options)", "A poster: a low sun behind five ridges of mountains that fade into mist, with the words Nine days in the north.", Mountains),
        new("Charts with their workbook", "docs/guide/charts.md", "chart.Series[0].Format.Effects = new EffectList { Glow = glow }", "A line chart in the dark: the listeners of this year glow above the grey line of last year. 38.4 million hours.", Listeners),
        new("SmartArt", "docs/guides/smartart.md", "shapes.AddSmartArt(bounds, SmartArtLayout.BasicCycle, steps)", "A cycle of five steps: Sketch, Build, Test, Ship, Learn.", Cycle),
        new("Tables that look like boards", "docs/guides/tables.md", "shapes.AddTableFromData(rows, bounds)", "A board of night trains with times, places, tracks and what is late.", Departures),
        new("Equations you can edit", "docs/guides/math.md", "EquationItem.FromLatex(@\"f(x) = \\sum_{n} \\frac{4}{n\\pi} \\sin(nx)\")", "The sum of sines that makes a square wave, over the curves of its first steps.", SquareWave),
        new("Sunbursts and treemaps", "docs/guide/charts/rendering.md", "shapes.AddChart(ChartVariant.Sunburst, bounds, data)", "A sunburst: where the electricity of a city comes from.", Sunburst),
        new("Glass and soft light", "docs/guide/formatting.md", "card.Format.Fill = Fill.LinearGradient(angle, seeThroughStops)", "Glass cards over soft colored light: bikes out this morning, a ring with the share of electric ones, and trips by hour.", Glass),
        new("Real 3D", "docs/guide/formatting.md", "block.Format.Shape3D = new Shape3D(height, height, null, PresetMaterial.Matte, null, null, side, null)", "Twenty-five blocks of different height, seen from above: floor space by district.", Blocks),
        new("Type with a gradient", "docs/guides/text.md", "run.Properties.Fill = Fill.LinearGradient(angle, stops)", "A concert poster: the word Loud in a gradient from yellow to pink over rings of light.", Loud),
    ];

    // ---- A poster ----

    private static void Mountains(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, "2A1B5E"), Stop(38, "B63A6B"), Stop(62, "FF7A45"), Stop(82, "FFC56B")));
        Glowing(slide, 640, 420, 470, "FFE9A8", 0.8);
        _ = Disc(slide, 640, 420, 118, Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, "FFF6D8"), Stop(100, "FFD36E")));
        (string Path, string Top, string Foot)[] ridges =
        [
            ("M0 440 L90 402 L170 428 L262 366 L340 412 L430 378 L520 424 L610 392 L700 430 L790 384 L880 418 L968 352 L1060 410 L1150 376 L1280 426 L1280 720 L0 720 Z", "E2726A", "FFB277"),
            ("M0 486 L70 462 L160 398 L236 452 L330 478 L440 430 L540 486 L650 470 L760 500 L860 436 L950 384 L1040 452 L1130 478 L1210 440 L1280 470 L1280 720 L0 720 Z", "A84470", "E57C74"),
            ("M0 520 L110 476 L214 536 L322 508 L418 560 L540 540 L660 572 L770 536 L884 562 L1000 494 L1096 440 L1186 512 L1280 484 L1280 720 L0 720 Z", "6B2F6B", "A9507A"),
            ("M0 560 L96 526 L190 474 L290 566 L404 604 L530 590 L650 622 L780 598 L900 616 L1020 566 L1130 590 L1280 530 L1280 720 L0 720 Z", "3B2257", "5E3468"),
            ("M0 640 L140 596 L280 640 L430 662 L600 648 L760 674 L920 646 L1080 668 L1190 624 L1280 640 L1280 720 L0 720 Z", "1A1233", "1A1233"),
        ];
        foreach ((string path, string top, string foot) in ridges)
        {
            _ = Path(slide, path, Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, top), Stop(100, foot)));
        }

        _ = Text(slide, 72, 56, 900, 210, "Nine days\nin the north", 92, "FFFFFF", bold: true, tight: true);
        _ = Text(slide, 72, 628, 900, 56, "Tromsø to Bergen, by rail and by boat", 32, "FFE9C9");
    }

    // ---- A chart in the dark ----

    private static void Listeners(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(60), Stop(0, "0B0B14"), Stop(100, "191433")));
        _ = Text(slide, 72, 54, 620, 60, "Night radio, hours heard", 28, "A9A6C9");
        _ = Text(slide, 66, 92, 760, 170, "38.4 million", 112, "FFFFFF", bold: true, tight: true);
        VectorShape rise = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(976, 74, 232, 66), "+61% in a year");
        rise.Format.Fill = Fill.Solid(ColorSpec.FromHex("FF5C39"));
        rise.Format.Line = NoLine;
        Style(rise, 24, "17161C", bold: true);

        var data = new NewChartData(
            ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
            [new NewChartSeries("This year", [1.9, 2.3, 2.1, 2.8, 2.6, 3.3, 3.1, 3.9, 3.6, 4.4, 4.1, 4.3]), new NewChartSeries("Last year", [1.5, 1.6, 1.8, 1.7, 2.0, 1.9, 2.1, 2.2, 2.0, 2.3, 2.2, 2.5])]);
        Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.Line, Box(44, 268, 1192, 420), data).Chart;
        chart.RemoveTitle();
        chart.HideLegend();
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(17);
        chart.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromHex("8C89AD"));
        Bright(chart.Series[0], "FF5C39", 7);
        chart.Series[0].Format.Effects = new EffectList { Glow = new Glow(ColorSpec.FromHex("FF5C39").WithAlpha(Ratio.FromPercent(45)), Length.FromPoints(16)) };
        Bright(chart.Series[1], "57547A", 4);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.Format.Line = NoLine;
            if (axis.Kind == AxisKind.Value)
            {
                axis.MajorUnit = 1;
            }

            axis.MajorGridlines?.Format.Line = LineProperties.Solid(ColorSpec.FromHex("2A2747"), Length.FromPoints(1));
        }
    }

    private static void Bright(DataSeries series, string color, double width)
    {
        series.Smooth = true;
        series.Format.Line = LineProperties.Solid(ColorSpec.FromHex(color), Length.FromPoints(width));
        series.Marker?.Symbol = MarkerSymbol.None;
    }

    // ---- A cycle ----

    private static void Cycle(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(45), Stop(0, "D3F5E4"), Stop(100, "A9E5D2")));
        slide.ThemeOverride = new ThemeOverride();
        slide.ThemeOverride.InitializeFromInherited(ThemeComponents.Colors);
        slide.ThemeOverride.Colors!.Accent1 = ColorSpec.FromHex("0C5B50");
        _ = Text(slide, 72, 60, 520, 330, "Ship it,\nthen do it\nagain", 84, "08372F", bold: true, tight: true);
        _ = Text(slide, 72, 606, 480, 60, "One turn takes a week", 30, "1F5A4E");
        string[] steps = ["Sketch", "Build", "Test", "Ship", "Learn"];
        _ = slide.Shapes.Shapes.AddSmartArt(Box(560, 40, 680, 640), SmartArtLayout.BasicCycle, new SmartArtCreateOptions { Nodes = [.. steps.Select(static step => new SmartArtNodeSpec(step))] });
    }

    // ---- A board ----

    private static void Departures(Slide slide)
    {
        slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("0A1F1A")));
        _ = Text(slide, 72, 46, 800, 90, "Night trains", 62, "FFFFFF", bold: true, tight: true);
        _ = Text(slide, 900, 62, 308, 60, "21:48", 46, "FFD84A", bold: true, font: Mono, right: true);
        string[][] rows =
        [
            ["22:05", "Lisbon", "4", "Boarding"], ["22:40", "Vienna", "11", "On time"], ["23:15", "Stockholm", "2", "On time"],
            ["23:50", "Rome", "7", "20 min late"], ["00:20", "Warsaw", "9", "On time"],
        ];
        Table table = slide.Shapes.Shapes.AddTableFromData(rows, Box(72, 150, 1136, 510));
        double[] widths = [196, 470, 140, 330];
        for (int column = 0; column < widths.Length; column++)
        {
            table.Columns[column].Width = Pixels(widths[column]);
        }

        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < widths.Length; column++)
            {
                TableCell cell = table[row, column];
                cell.Format.Fill = Fill.None;
                cell.Format.Anchor = TextAnchor.Center;
                cell.Format.BorderLeft = cell.Format.BorderRight = cell.Format.BorderTop = NoLine;
                cell.Format.BorderBottom = LineProperties.Solid(ColorSpec.FromHex("1F4A3F"), Length.FromPoints(1.5));
                string color = column == 0 ? "FFD84A" : column < 3 ? "FFFFFF" : rows[row][3] switch { "Boarding" => "5BF0B0", "On time" => "8FB8AB", _ => "FF8A5C" };
                Style(cell.TextBody!, column == 1 ? 46 : 30, color, bold: column == 1, font: column == 1 ? null : Mono);
            }
        }
    }

    // ---- An equation over its curves ----

    private static void SquareWave(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(45), Stop(0, "180A33"), Stop(100, "4F2086")));
        (int Terms, string Color, double Width, double Alpha)[] curves = [(1, "FFFFFF", 3, 0.30), (2, "FFFFFF", 3, 0.42), (4, "FFFFFF", 3, 0.6), (12, "FFA37F", 6, 1)];
        foreach ((int terms, string color, double width, double alpha) in curves)
        {
            VectorShape curve = Path(slide, Wave(terms), Fill.None);
            curve.Format.Line = LineProperties.Solid(ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(alpha)), Length.FromPoints(width));
        }

        _ = Text(slide, 72, 50, 1000, 80, "A square wave, made of round ones", 46, "FFFFFF", bold: true, tight: true);
        VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(60, 150, 1160, 190), "");
        _ = box.TextBody!.InsertMathParagraph(0, EquationItem.FromLatex(@"f(x) = \sum_{n=1,3,5\ldots} \frac{4}{n\pi} \sin(nx)", display: true));
        foreach (Paragraph paragraph in box.TextBody.Paragraphs)
        {
            paragraph.Properties.DefaultRunProperties.Size = Length.FromPoints(54);
            paragraph.Properties.DefaultRunProperties.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF"));
        }
    }

    // The sum of the first terms, from edge to edge of the slide.
    private static string Wave(int terms)
    {
        var path = new StringBuilder();
        for (int x = 0; x <= 1280; x += 4)
        {
            double y = 0;
            for (int i = 0; i < terms; i++)
            {
                int n = (2 * i) + 1;
                y += Math.Sin(n * x * Math.PI / 320) * 4 / (n * Math.PI);
            }

            _ = path.Append(CultureInfo.InvariantCulture, $"{(x == 0 ? 'M' : 'L')}{x} {530 - (y * 112):0.##} ");
        }

        return path.ToString();
    }

    // ---- A sunburst ----

    private static void Sunburst(Slide slide)
    {
        slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("FFF1E6")));
        slide.ThemeOverride = new ThemeOverride();
        slide.ThemeOverride.InitializeFromInherited(ThemeComponents.Colors);
        ThemeColors colors = slide.ThemeOverride.Colors!;
        colors.Accent1 = ColorSpec.FromHex("FFB01F");
        colors.Accent2 = ColorSpec.FromHex("7FA8FF");
        colors.Accent3 = ColorSpec.FromHex("4FD1C0");
        colors.Accent4 = ColorSpec.FromHex("FF8BA3");
        _ = Text(slide, 72, 60, 480, 330, "Two thirds\nof the light\nis wind\nand sun", 70, "3A1220", bold: true, tight: true);
        _ = Text(slide, 72, 606, 500, 60, "Electricity of a city, by source", 30, "8A4A4A");
        var data = new NewChartData([new NewChartSeries("Share", [22, 14, 19, 12, 11, 7, 9, 6])])
        {
            Levels = [["Roofs", "Fields", "Coast", "Hills", "Rivers", "Tides", "Gas", "Waste"], ["Sun", null, "Wind", null, "Water", null, "Heat", null]],
        };
        Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.Sunburst, Box(560, 16, 690, 690), data).Chart;
        chart.RemoveTitle();
        chart.HideLegend();
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(18);
        if (chart.Series[0].DataLabels is { } labels)
        {
            labels.TextFormat.DefaultRun.Size = Length.FromPoints(18);
            labels.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromHex("3A1220"));
        }
    }

    // ---- Glass ----

    private static void Glass(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(35), Stop(0, "FFD9C2"), Stop(50, "FFC4DC"), Stop(100, "BFD4FF")));
        Glowing(slide, 180, 120, 420, "FF8A3D", 0.95);
        Glowing(slide, 1120, 640, 480, "2B6BFF", 0.9);
        Glowing(slide, 820, 90, 380, "FF4F9A", 0.75);
        Glowing(slide, 300, 690, 380, "FFD23D", 0.9);

        Card(slide, 72, 64, 660, 330);
        _ = Text(slide, 104, 88, 560, 50, "Bikes out this morning", 28, "4A4458");
        _ = Text(slide, 98, 134, 600, 170, "12,480", 142, "17161C", bold: true, tight: true);
        _ = Text(slide, 104, 318, 580, 50, "Every third one is electric", 28, "4A4458");

        Card(slide, 764, 64, 444, 592);
        Chart ring = slide.Shapes.Shapes.AddChart(ChartVariant.Doughnut, Box(790, 84, 392, 392), new NewChartData(["Electric", "Pedal"], [new NewChartSeries("Share", [34, 66])])).Chart;
        ring.RemoveTitle();
        ring.HideLegend();
        ((DoughnutChartGroup)ring.PlotArea.Groups[0]).HoleSize = 72;
        (string From, string To)[] parts = [("FF3D7F", "FF8A3D"), ("FFFFFF", "FFFFFF")];
        for (int i = 0; i < parts.Length; i++)
        {
            DataPointFormat part = ring.Series[0].Points[i].GetOrCreateFormat();
            part.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(60), Stop(0, parts[i].From), Stop(100, parts[i].To));
            part.Format.Line = NoLine;
        }

        VectorShape share = Text(slide, 790, 226, 392, 110, "34%", 92, "17161C", bold: true, tight: true);
        share.TextBody!.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Center;
        _ = Text(slide, 800, 500, 372, 130, "Batteries are swapped at night, when power costs least", 27, "4A4458");

        Card(slide, 72, 426, 660, 230);
        double[] hours = [18, 34, 62, 96, 128, 104, 70, 52, 48, 60, 82, 74];
        for (int i = 0; i < hours.Length; i++)
        {
            VectorShape bar = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(108 + (50 * i), 606 - hours[i], 30, hours[i]));
            bar.Format.Fill = i == 4 ? Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, "FF3D7F"), Stop(100, "FF8A3D")) : Fill.Solid(ColorSpec.FromHex("17161C").WithAlpha(Ratio.FromPercent(82)));
            bar.Format.Line = NoLine;
        }
    }

    private static void Card(Slide slide, double x, double y, double width, double height)
    {
        VectorShape card = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(x, y, width, height));
        card.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(9000 * 330 / Math.Min(width, height)));
        card.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(60), new GradientStop(Ratio.Zero, White(0.82)), new GradientStop(Ratio.One, White(0.52)));
        card.Format.Line = LineProperties.Solid(White(0.9), Length.FromPoints(1.5));
    }

    private static ColorSpec White(double alpha)
    {
        return ColorSpec.FromHex("FFFFFF").WithAlpha(Ratio.FromFraction(alpha));
    }

    // ---- Blocks ----

    private static void Blocks(Slide slide)
    {
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, "E9E4FF"), Stop(100, "FFFFFF")));
        _ = Text(slide, 72, 60, 520, 260, "A city,\nby floor\nspace", 84, "1B1140", bold: true, tight: true);
        _ = Text(slide, 72, 606, 460, 60, "One block for each district", 30, "5B4F86");
        double[,] heights = { { 60, 90, 120, 70, 40 }, { 80, 150, 210, 130, 60 }, { 110, 230, 300, 180, 90 }, { 70, 140, 190, 110, 50 }, { 40, 70, 90, 60, 30 } };
        const double Side = 92;
        const double Step = 98;
        for (int row = 0; row < 5; row++)
        {
            for (int column = 0; column < 5; column++)
            {
                double height = heights[row, column];
                double x = 846 + ((column - row) * Step * 0.866);
                double y = 236 + ((column + row) * Step * 0.5);
                bool tallest = height >= 300;
                VectorShape block = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(x - (Side / 2), y - (Side / 2), Side, Side));
                block.Format.Fill = Fill.Solid(ColorSpec.FromHex(tallest ? "FF5C39" : height >= 150 ? "6D5BFF" : "A79BFF"));
                block.Format.Line = NoLine;
                block.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.IsometricTopUp, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
                block.Format.Shape3D = new Shape3D(Pixels(height), Pixels(height), null, PresetMaterial.Matte, null, null, ColorSpec.FromHex(tallest ? "E23F1D" : height >= 150 ? "4B39E0" : "8273F2"), null);
            }
        }
    }

    // ---- Lettering ----

    private static void Loud(Slide slide)
    {
        slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("12060F")));
        string[] rings = ["FFE12E", "FFB52E", "FF8638", "FF5C4D", "FF3D74", "E0329B", "A32BB5", "6726B0", "3B1C82"];
        for (int i = rings.Length - 1; i >= 0; i--)
        {
            VectorShape ring = Disc(slide, 900, 330, 110 + (68 * i), Fill.None);
            ring.Format.Line = LineProperties.Solid(ColorSpec.FromHex(rings[i]).WithAlpha(Ratio.FromPercent(88 - (7 * i))), Length.FromPoints(15 - i));
        }

        VectorShape word = Text(slide, 40, 246, 1220, 360, "Loud", 420, "FFFFFF", bold: true, tight: true);
        foreach (Run run in word.TextBody!.Paragraphs[0].Runs)
        {
            run.Properties.Fill = Fill.LinearGradient(Angle.FromDegrees(20), Stop(0, "FFE12E"), Stop(45, "FF7A3D"), Stop(100, "FF2E88"));
        }

        _ = Text(slide, 72, 52, 560, 120, "Four bands,\none old gasworks", 44, "FFFFFF", bold: true, tight: true);
        _ = Text(slide, 72, 626, 700, 50, "12 August, doors at eight", 30, "FFD7C2");
    }

    // ---- Tools ----

    private static LineProperties NoLine { get; } = new() { Fill = Fill.None };

    private static GradientStop Stop(double percent, string color)
    {
        return new(Ratio.FromPercent(percent), ColorSpec.FromHex(color));
    }

    private static VectorShape Disc(Slide slide, double x, double y, double radius, Fill fill)
    {
        VectorShape disc = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
        disc.Format.Fill = fill;
        disc.Format.Line = NoLine;
        return disc;
    }

    private static void Glowing(Slide slide, double x, double y, double radius, string color, double strength)
    {
        var center = new RelativeRect(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50));
        _ = Disc(slide, x, y, radius, Fill.PathGradient(PathShadeKind.Circle, center,
            new GradientStop(Ratio.Zero, ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(strength))), new GradientStop(Ratio.FromPercent(68), ColorSpec.FromHex(color).WithAlpha(Ratio.Zero)), new GradientStop(Ratio.One, ColorSpec.FromHex(color).WithAlpha(Ratio.Zero))));
    }

    private static VectorShape Path(Slide slide, string path, Fill fill)
    {
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
        shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
        shape.Format.Fill = fill;
        shape.Format.Line = NoLine;
        return shape;
    }

    private static VectorShape Text(Slide slide, double x, double y, double width, double height, string text, double size, string color, bool bold = false, bool tight = false, string? font = null, bool right = false)
    {
        VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(x, y, width, height), text);
        Style(box.TextBody!, size, color, bold, font);
        foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
        {
            paragraph.Properties.LineSpacing = tight ? TextSpacing.FromPercent(Ratio.FromPercent(86)) : paragraph.Properties.LineSpacing;
            paragraph.Properties.Alignment = right ? ParagraphAlignment.Right : paragraph.Properties.Alignment;
        }

        return box;
    }

    private static void Style(VectorShape shape, double size, string color, bool bold)
    {
        Style(shape.TextBody!, size, color, bold, null);
    }

    private static void Style(TextBody body, double size, string color, bool bold, string? font)
    {
        foreach (RunProperties run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties))
        {
            run.Size = Pixels(size);
            run.Bold = bold;
            run.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Latin = font is null ? run.Latin : new TextFont(font);
        }
    }

    private static Length Pixels(double value)
    {
        return Length.FromInches(value / 96);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));
    }
}
