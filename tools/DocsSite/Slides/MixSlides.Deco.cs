// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.DocsSite.Slides;

/// <content>A grand hotel of 1925: polished gold on emerald, everything in its place on both sides of the middle.</content>
internal static partial class MixSlides
{
    private const double Middle = 640;
    private const double EmblemHeight = 208;
    private const string Shine = "E6C473";
    private const string Night = "04120F";

    private static void Deco(Slide slide, int topic, int teller, Words words)
    {
        slide.Background.SetFill(Radial("12604D", "0A3B30", "05201A", "030E0C"));
        Wallpaper(slide);
        Sunburst(slide, Middle, topic == Numbers ? 340 : EmblemHeight, rising: topic == Numbers);
        Frame(slide);

        switch (topic)
        {
            case Heist:
                Vault(slide, Middle, EmblemHeight);
                break;
            case Wedding:
                Rings(slide, Middle, EmblemHeight);
                break;
            case Numbers:
                Skyline(slide, teller);
                break;
            default:
                Rocket(slide, Middle, EmblemHeight);
                break;
        }

        // The title has two lines, each in a box of its own, so each has the whole shine of the gold.
        string[] lines = words.Title.ToUpperInvariant().Split('\n', 2);
        double size = Math.Min(78, 1010 / (lines.Max(static line => line.Length) * 0.79));
        for (int i = 0; i < lines.Length; i++)
        {
            // The last letter has a space behind it too, so the box stands half a space to the right.
            Spaced(Write(slide, 60 + (size * 0.05), 390 + (i * 78), 1160, 78, lines[i].Replace('\n', ' '), size, Gradient(90, "FFF3C9", "F3D486", "C79A45", "FBE6A8", "D2A650"), ParagraphAlignment.Center), size * 0.1);
        }

        Spaced(Write(slide, 200, 556, 880, 44, words.Line.Replace('\n', ' '), 31, Paint("F6E9C6"), ParagraphAlignment.Center), 1.6);
        Medallion(slide, teller, Middle, 666);
    }

    // Polished metal: light and dark follow each other.
    private static GradientFill Gold(double degrees = 45)
    {
        return Gradient(degrees, "99691F", "F1D07E", "FFF6D2", "C08E35", "FBE7AC", "A87628");
    }

    private static void Spaced(VectorShape text, double pixels)
    {
        foreach (Run run in text.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Spacing = Pixels(pixels);
        }
    }

    // Scallops hang in the upper corners like curtains, so faint that they are first felt and then seen.
    private static void Wallpaper(Slide slide)
    {
        foreach (int side in (int[])[-1, 1])
        {
            IEnumerable<string> scallops =
                from row in Enumerable.Range(0, 7)
                from column in Enumerable.Range(0, (8 - row) / 2)
                from radius in (double[])[50, 34, 18]
                select HalfCircle(Middle + (side * (532 - (column * 100) - (row % 2 * 50))), 98 + (row * 50), radius);
            _ = Draw(slide, string.Concat(scallops), Fill.None, new LineProperties { Fill = Gradient(90, Shine + "70", Shine + "38", Shine + "18"), Width = Pixels(2) });
        }
    }

    private static string HalfCircle(double x, double y, double radius)
    {
        double k = radius * 0.5523;
        return $"M{Point(x - radius, y)} C{Point(x - radius, y - k)} {Point(x - k, y - radius)} {Point(x, y - radius)} C{Point(x + k, y - radius)} {Point(x + radius, y - k)} {Point(x + radius, y)} ";
    }

    // A whole sun, or the upper half of one that rises. Behind the words the light is dimmed.
    private static void Sunburst(Slide slide, double x, double y, bool rising)
    {
        _ = Draw(slide, string.Concat(Enumerable.Range(0, rising ? 17 : 32).Select(i => (i * 11.25) - 180).Select(turn => $"M{Point(x, y)} L{Polar(x, y, 500, turn - 2.6)} L{Polar(x, y, 500, turn + 2.6)} Z ")), Radial("FFD98AC0", "F2C25E50", "F2C25E00", "F2C25E00"));
        Light(slide, x, rising ? y - 130 : y, rising ? 210 : 300, rising ? 210 : 300, "FFD27A", 0.45);
        if (!rising)
        {
            _ = Draw(slide, Ellipse(x, 486, 480, 84), Paint("051D17C0"), effects: Blurred(64));
        }
    }

    // Two fine lines with steps in the corners, and a quarter of a sun in the lower ones.
    private static void Frame(Slide slide)
    {
        foreach ((double inset, double step, double width) in ((double, double, double)[])[(24, 18, 4), (38, 18, 1.5)])
        {
            (double X, double Y)[] corner = [(inset, inset + (2 * step)), (inset + step, inset + (2 * step)), (inset + step, inset + step), (inset + (2 * step), inset + step), (inset + (2 * step), inset)];
            IEnumerable<(double X, double Y)> top = corner.Concat(corner.Reverse().Select(static point => (1280 - point.X, point.Y)));
            _ = Draw(slide, $"M{string.Join(" L", top.Concat(top.Reverse().Select(static point => (point.X, 720 - point.Y))).Select(static point => Point(point.Item1, point.Item2)))} Z", Fill.None,
                new LineProperties { Fill = Gold(20), Width = Pixels(width) });
        }

        foreach ((double x, double first) in ((double, double)[])[(74, -90), (1206, -180)])
        {
            _ = Draw(slide, string.Concat(Enumerable.Range(0, 7).Select(i => $"M{Polar(x, 646, 26, first + (i * 15))} L{Polar(x, 646, i % 2 == 0 ? 92 : 74, first + (i * 15))} ")), Fill.None, Line(Shine, 2.5));
            _ = Draw(slide, Arc(x, 646, 18, first, first + 90), Fill.None, Line(Shine, 2.5));
        }
    }

    private static void Medallion(Slide slide, int teller, double x, double y)
    {
        _ = Draw(slide, $"M{Point(x - 150, y + 20)} L{Point(x - 58, y + 20)} M{Point(x - 120, y + 10)} L{Point(x - 58, y + 10)} M{Point(x + 58, y + 20)} L{Point(x + 150, y + 20)} M{Point(x + 58, y + 10)} L{Point(x + 120, y + 10)}", Fill.None, Line(Shine, 2));
        _ = Draw(slide, Circle(x, y, 46), Gold(), Line(Night, 5));
        _ = Draw(slide, Circle(x, y, 37), Radial("0F5141", "05201A"), Line("7A5018", 2));
        Sign(slide, teller, x - 21, y - 21, 42, Gradient(90, "FFF3C9", "E3BC62", "F6DC94"));
    }

    private static void Vault(Slide slide, double x, double y)
    {
        // The frame, the bolts that hold the door in it, and the door.
        _ = Draw(slide, Circle(x, y, 163) + Circle(x, y, 153), Gold(135), Line(Night, 2));
        _ = Draw(slide, string.Concat(Enumerable.Range(0, 12).Select(i => i * 30).Select(turn => $"M{Polar(x, y, 130, turn - 5)} L{Polar(x, y, 158, turn - 4.4)} L{Polar(x, y, 158, turn + 4.4)} L{Polar(x, y, 130, turn + 5)} Z ")), Gold(90), Line(Night, 1.5));
        _ = Draw(slide, Circle(x, y, 138) + Circle(x, y, 104), Gold(), Line(Night, 2));
        _ = Draw(slide, Around(x, y, 121, 12, 5.5), Paint("6B4512"));
        _ = Draw(slide, Circle(x, y, 104), Radial("146B56", "0A3B30", Night), Line(Night, 4));
        _ = Draw(slide, Circle(x, y, 95) + Circle(x, y, 89), Fill.None, Line(Shine, 1.5));
        _ = Draw(slide, string.Concat(Enumerable.Range(0, 6).Select(i => (i * 60) - 90).Select(turn => $"M{Polar(x, y, 16, turn - 26)} L{Polar(x, y, 74, turn - 4)} L{Polar(x, y, 74, turn + 4)} L{Polar(x, y, 16, turn + 26)} Z ")), Gold(110));
        _ = Draw(slide, Around(x, y, 76, 6, 9), Gold(20));
        _ = Draw(slide, Circle(x, y, 50) + Circle(x, y, 39), Gold(20), Line(Night, 2));
        _ = Draw(slide, Circle(x, y, 22), Gold(), Line(Night, 2));
        _ = Draw(slide, Circle(x, y, 8), Paint(Night));
    }

    // Small circles on a large one.
    private static string Around(double x, double y, double radius, int count, double size)
    {
        return string.Concat(Enumerable.Range(0, count).Select(i => (i * 2 * Math.PI / count) - (Math.PI / 2)).Select(angle => Circle(x + (radius * Math.Cos(angle)), y + (radius * Math.Sin(angle)), size)));
    }

    private static void Rings(Slide slide, double x, double y)
    {
        // The fan: long leaves with round tips.
        double foot = y + 64;
        for (int i = -5; i <= 5; i++)
        {
            double turn = (i * 15) - 90;
            double length = 206 - (Math.Abs(i) * 7);
            (double left, double right) = (turn - 6.4, turn + 6.4);

            // A leaf begins behind the rings.
            double along = (47 * Math.Sin(Math.Abs(i) * Math.PI / 12)) - (10 * Math.Cos(i * Math.PI / 12));
            double start = along + Math.Sqrt((along * along) + 2591);
            _ = Draw(slide, $"M{Polar(x, foot, start, left)} L{Polar(x, foot, length - 18, left)} C{Polar(x, foot, length + 6, left)} {Polar(x, foot, length + 6, right)} {Polar(x, foot, length - 18, right)} L{Polar(x, foot, start, right)} Z",
                i % 2 == 0 ? Gold(90) : Radial("146B56", "0A3B30"), Line(i % 2 == 0 ? Night : Shine, 2));
        }

        // The right ring lies on the left one, and below the left one lies on the right.
        (double left, double right) centers = (x - 47, x + 47);
        double middle = y + 74;
        foreach ((double center, double from, double to) in ((double, double, double)[])[(centers.left, 0, 360), (centers.right, 0, 360), (centers.left, 20, 84)])
        {
            _ = Draw(slide, Band(center, middle, 80, 60, from, to), Gold(center < x ? 45 : 135), from == 0 ? Line(Night, 3) : null);
        }

        _ = Draw(slide, Arc(centers.left, middle, 80, 18, 86) + " " + Arc(centers.left, middle, 60, 18, 86), Fill.None, Line(Night, 3));
    }

    // A piece of a ring, or all of it. The two points that begin a piece give it the frame of the whole ring, and so the same shine.
    private static string Band(double x, double y, double outer, double inner, double from, double to)
    {
        return to - from >= 360 ? Circle(x, y, outer) + Circle(x, y, inner) : $"M{Point(x - outer, y - outer)} L{Point(x - outer, y - outer)} Z M{Point(x + outer, y + outer)} L{Point(x + outer, y + outer)} Z {Arc(x, y, outer, from, to)} L{Arc(x, y, inner, to, from)[1..]} Z";
    }

    private static void Rocket(Slide slide, double x, double y)
    {
        // The moon lies on its back, and the rocket stands in it.
        _ = Draw(slide, $"M{Point(x - 138, y - 30)} C{Point(x - 160, y + 66)} {Point(x - 88, y + 160)} {Point(x, y + 160)} C{Point(x + 88, y + 160)} {Point(x + 160, y + 66)} {Point(x + 138, y - 30)} "
            + $"C{Point(x + 126, y + 46)} {Point(x + 74, y + 96)} {Point(x, y + 96)} C{Point(x - 74, y + 96)} {Point(x - 126, y + 46)} {Point(x - 138, y - 30)} Z", Gold(0), Line(Night, 2));
        foreach (int side in (int[])[-1, 1])
        {
            // One half is drawn, and the other is the same with a minus before each x.
            string minus = side < 0 ? "-" : "";
            _ = Draw(slide, Place($"M{minus}16 40 C{minus}52 54 {minus}62 84 {minus}58 118 C{minus}46 100 {minus}32 92 {minus}14 90 Z", x, y), Gold(side < 0 ? 60 : 120), Line(Night, 2));
            _ = Draw(slide, Place($"M0 -158 C{minus}32 -112 {minus}42 -40 {minus}26 84 L0 84 Z", x, y), side < 0 ? Gradient(0, "B98836", "FFF5CF", "E3BC62") : Gradient(0, "C99A41", "8C5E1C", "D9AE55"), Line(Night, 1.5));
        }

        _ = Draw(slide, Place("M-7 84 L0 138 L7 84 Z M-20 84 L-14 116 L-10 84 Z M20 84 L14 116 L10 84 Z", x, y), Paint("FFF5CF"));
        foreach (int port in (int[])[-62, -26, 10])
        {
            _ = Draw(slide, Circle(x, y + port, 11), Radial("146B56", Night), Line("FFF0BE", 3));
        }

        _ = Draw(slide, Spark(x - 98, y - 88, 27) + Spark(x + 98, y - 88, 27) + Spark(x - 60, y - 134, 15) + Spark(x + 60, y - 134, 15), Paint("FFF0BE"));
    }

    private static string Spark(double x, double y, double size)
    {
        double waist = size * 0.15;
        return $"M{Point(x, y - size)} L{Point(x + waist, y - waist)} L{Point(x + size, y)} L{Point(x + waist, y + waist)} L{Point(x, y + size)} L{Point(x - waist, y + waist)} L{Point(x - size, y)} L{Point(x - waist, y - waist)} Z ";
    }

    // The towers are the columns of a chart. What stands beside and above them is drawn to their size.
    private static void Skyline(Slide slide, int teller)
    {
        const double Left = 372;
        const double Width = 536;
        const double Ground = 340;
        const double Height = 216;
        (string name, double[] values) = s_quarters[teller];
        double column = Width / values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            double x = Left + ((i + 0.5) * column);
            double top = values[i] / values.Max() * Height;
            foreach ((double half, double share) in ((double, double)[])[(58, 0.5), (47, 0.76)])
            {
                _ = Shape(slide, PresetShape.Rectangle, x - half, Ground - (top * share), 2 * half, top * share, Gradient(0, "6E4814", "C99A41", "C99A41", "6E4814"), Line(Night, 2));
            }

            _ = Draw(slide, $"M{Point(x - 3, Ground - top)} L{Point(x, Ground - top - 36)} L{Point(x + 3, Ground - top)} Z M{Point(x - 14, Ground - top)} L{Point(x - 14, Ground - top - 8)} L{Point(x + 14, Ground - top - 8)} L{Point(x + 14, Ground - top)} Z", Gradient(0, "A87628", "FFF0BE", "FFF0BE", "A87628"));
        }

        Chart chart = AddChart(slide, teller, ChartVariant.ClusteredColumn, Left, Ground - Height, Width, Height + 50, 27, "F6E9C6");
        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, X: 0, Y: 0, Width: 1, Height: Height / (Height + 50));
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.Scaling = new AxisScaling(Minimum: 0, Maximum: values.Max());
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 86;
        DataSeries series = chart.Series[0];
        series.Format.Fill = Gradient(0, "A87628", "FFF0BE", "D3A345", "FFF5CF", "D3A345", "FFF0BE", "A87628");
        series.Format.Line = Line(Night, 1.5);
        series.DataLabels!.Position = DataLabelPosition.InsideEnd;
        series.DataLabels.TextFormat.DefaultRun.Fill = Paint("2B1A04");
        _ = Draw(slide, $"M{Point(Left - 60, Ground)} L{Point(Left + Width + 60, Ground)} M{Point(Left - 30, Ground + 6)} L{Point(Left + Width + 30, Ground + 6)}", Fill.None, Line(Shine, 2.5));
        _ = Shape(slide, PresetShape.Rectangle, Middle - 196, 38, 392, 40, Paint("05201A"), Line(Shine, 1.5));
        Spaced(Write(slide, 341.5, 42, 600, 32, name.ToUpperInvariant(), 24, Paint("F6E9C6"), ParagraphAlignment.Center), 3);
    }
}
