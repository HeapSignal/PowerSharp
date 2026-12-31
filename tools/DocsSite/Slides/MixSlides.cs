// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Export.Svg;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.DocsSite.Slides;

/// <summary>A word that can stand in a gap of the sentence "Make a slide about …, told by …, looking like …".</summary>
internal sealed record MixWord(string Id, string Name);

/// <summary>
/// The slides behind the sentence with three gaps on the first page: 4 topics, 3 tellers and 4 looks make 48 slides. The words of a slide come from
/// its topic and its teller; how they stand there, and what is drawn beside them, comes from its look. Places and sizes are in pixels of a slide of 1280 by 720.
/// </summary>
internal static partial class MixSlides
{
    public static readonly IReadOnlyList<MixWord> Topics = [new("heist", "a heist"), new("wedding", "a wedding"), new("numbers", "quarterly numbers"), new("moon", "a trip to the moon")];

    public static readonly IReadOnlyList<MixWord> Tellers = [new("cat", "a cat"), new("pirate", "a pirate"), new("lawyer", "a lawyer")];

    public static readonly IReadOnlyList<MixWord> Looks = [new("deco", "a grand hotel of 1925"), new("neon", "neon at night"), new("swiss", "a Swiss poster"), new("paper", "kindergarten")];

    // The title of each slide and what stands below it, both with their line breaks. One row for each topic, one text for each teller.
    private static readonly Words[][] s_words =
    [
        [
            new("The plan\nwas perfect", "Then we saw\na red dot."),
            new("We robbed\na bank", "We buried the money.\nWe lost the map."),
            new("My client\nwas not\nthere", "He would like\nhis ladder back."),
        ],
        [
            new("You may\nnow feed\nthe cat", "The dress was white.\nThen I sat on it."),
            new("I gave her\nmy hand", "It was the only\none I had."),
            new("Till death\ndo us part*", "* or 30 days after\nwritten notice"),
        ],
        [
            new("We knocked\n38% off\nthe table", "The other 62%\nis next."),
            new("Profit is up.\nThe ship\nis down.", "About 40\nmeters down."),
            new("We billed\n26 hours\na day", "Two of them were\nfor this slide."),
        ],
        [
            new("The moon\nis not milk", "We flew 384,000 km\nto lick it."),
            new("The moon\nhas a sea", "It is dry.\nWe brought a boat."),
            new("One small\nstep for man", "Please sign here\nbefore you take it."),
        ],
    ];

    // The quarterly numbers of each teller. From 13 glasses to 8, that is 38% off the table.
    private static readonly (string Name, double[] Values)[] s_quarters = [("Glasses on the table", [13, 13, 13, 8]), ("Chests of gold", [2, 4, 7, 11]), ("Hours billed a day", [19, 22, 24, 26])];

    private static readonly Action<Slide, int, int, Words>[] s_looks = [Deco, Neon, Swiss, Paper];

    private static readonly string[][] s_pictures =
    [
        ["an Art Deco poster in gold on emerald with a sunburst behind", "the round door of a vault", "two rings under a fan", "a skyline of towers that is a chart", "a rocket that stands in a crescent moon"],
        ["neon signs on a brick wall above a wet street, with", "a mask and a diamond", "two rings and a heart", "a glowing chart", "a rocket and a crescent moon"],
        ["a Swiss poster with huge black type and, in one color,", "the dial of a safe", "two rings that hold each other", "a column chart", "half a moon with an orbit"],
        ["a collage of cut paper with letters on colored cards and", "a safe with googly eyes", "a wedding cake with googly eyes", "a paper chart under a sun with googly eyes", "a rocket and a moon with googly eyes"],
    ];

    /// <summary>Puts the words and the picture on an empty slide. The numbers are places in <see cref="Topics"/>, <see cref="Tellers"/> and <see cref="Looks"/>.</summary>
    public static void Build(Slide slide, int topic, int teller, int look)
    {
        s_looks[look](slide, topic, teller, s_words[topic][teller]);
    }

    /// <summary>What is to be seen on a slide, for those who do not see it.</summary>
    public static string Picture(int topic, int teller, int look)
    {
        (string title, string line) = s_words[topic][teller];
        string chart = topic == Numbers ? $" {s_quarters[teller].Name}: {string.Join(", ", s_quarters[teller].Values.Select(static (value, i) => string.Create(CultureInfo.InvariantCulture, $"{value} in Q{i + 1}")))}." : "";
        return $"A slide about {Topics[topic].Name}, told by {Tellers[teller].Name}: {s_pictures[look][0]} {s_pictures[look][topic + 1]}. It says: {Flat(title)}. {Flat(line)}.{chart}";
    }

    private static string Flat(string text)
    {
        return text.Replace('\n', ' ').Trim('*', ' ', '.');
    }

    /// <summary>
    /// Draws a slide as <see cref="SlideGallery.Draw"/> does, but smaller, because the page loads many of them. Glow and shadow are filters of SVG and not pictures. What
    /// nobody can use in a picture is not there: the text to select over the outlines, and the names of the shapes. The points of a path are counted from the point before.
    /// </summary>
    public static string Draw(Slide slide, FontOptions fonts)
    {
        string svg = slide.ToSvgString(SvgExportOptions.Wysiwyg with { Effects = SvgEffectsMode.Filters, CoordinateDecimals = 1, Accessibility = false, Rendering = new RenderOptions { Fonts = fonts } });
        svg = Longer().Replace(Unused().Replace(svg, ""), "").Replace("matrix(1 0 0 1 ", "translate(", StringComparison.Ordinal);
        svg = AbsolutePath().Replace(svg, static path => Relative(path.Value));
        return FillThenLine().Replace(svg, "$1$2$3");
    }

    private const int Heist = 0;
    private const int Wedding = 1;
    private const int Numbers = 2;

    // ---- Neon: tubes that glow on a wall, and a wet street ----

    private static void Neon(Slide slide, int topic, int teller, Words words)
    {
        (string light, string glow, string second, string secondGlow) = topic switch
        {
            Heist => ("FFF08A", "FFB000", "8DF6FF", "00B4FF"),
            Wedding => ("FF9ADF", "FF1F9C", "FFF08A", "FFB000"),
            Numbers => ("9DFFB8", "00E05A", "8DF6FF", "00B4FF"),
            _ => ("8DF6FF", "00B4FF", "FF9ADF", "FF1F9C"),
        };
        const double Street = 560;
        slide.Background.SetFill(Gradient(90, "120C24", "2A1B45", "1C1232"));
        var bricks = new StringBuilder();
        for (int row = 0; row < 10; row++)
        {
            _ = bricks.Append(CultureInfo.InvariantCulture, $"M0 {row * 56} L1280 {row * 56} ");
            for (int column = 0; column < 9; column++)
            {
                double x = (column * 156) + (row % 2 * 78);
                _ = bricks.Append(CultureInfo.InvariantCulture, $"M{x} {row * 56} L{x} {(row + 1) * 56} ");
            }
        }

        _ = Draw(slide, bricks.ToString(), Fill.None, Line("07040F", 5));
        Light(slide, 270, 290, 420, 330, secondGlow, 0.42);
        Light(slide, 890, 250, 560, 330, glow, 0.5);
        _ = Shape(slide, PresetShape.Rectangle, 0, Street, 1280, 720 - Street, Gradient(90, "05030C", "150E26"));

        // What the wet street gives back: the tubes upside down, and the title as calm bands of light that fade away.
        _ = Draw(slide, Ellipse(276, Street + 34, 220, 22), Paint(secondGlow + "60"), effects: Blurred(40));
        (double Down, double Half, string Alpha)[] bands = [(26, 330, "70"), (60, 290, "50"), (94, 240, "34"), (128, 180, "1E")];
        foreach ((double down, double half, string alpha) in bands)
        {
            _ = Draw(slide, Ellipse(890, Street + down, half, 10), Paint(glow + alpha), effects: Blurred(20));
        }

        Tubes(slide, topic, teller, (light, glow), (second, secondGlow), Street);
        _ = Draw(slide, "M0 560 L1280 560", Fill.None, Line("000000", 8));
        _ = Draw(slide, Ellipse(210, 672, 150, 13) + Ellipse(960, 690, 220, 14) + Ellipse(640, 632, 90, 7), Fill.None, Line("FFFFFF30", 2));

        string[] lines = words.Title.Split('\n');
        double size = Math.Min(150, Math.Min(720 / (lines.Max(static line => line.Length) * 0.55), 330 / (lines.Length * 0.92)));
        double top = 34 + ((330 - (lines.Length * size * 0.92)) / 2);
        _ = Write(slide, 520, top, 740, 340, words.Title, size, Fill.None, ParagraphAlignment.Center, spacing: 84, outline: Line(light, 5), effects: Glowing(glow, 20));

        // The box with the line, and the sign of the teller beside it.
        _ = Shape(slide, PresetShape.RoundRectangle, 536, 412, 588, 104, Paint("0A0616C0"), Line(second, 5), Glowing(secondGlow, 14));
        Center(Write(slide, 548, 412, 564, 104, words.Line, 43, Paint("FFFFFF"), ParagraphAlignment.Center, spacing: 88));
        _ = Shape(slide, PresetShape.Ellipse, 1146, 410, 108, 108, Paint("0A0616C0"), Line("FF9A8A", 5), Glowing("FF3A1F", 14));
        Sign(slide, teller, 1170, 434, 60, Paint("FFC2B8"));

        _ = Draw(slide, string.Concat(Enumerable.Range(0, 44).Select(static i => (X: i * 791 % 1280, Y: i * 389 % 700)).Select(static drop => $"M{drop.X} {drop.Y} L{drop.X - 7} {drop.Y + 34} ")), Fill.None, Line("CFE4FF38", 2));
    }

    // Each picture is drawn twice: on the wall, and upside down in the wet street.
    private static void Tubes(Slide slide, int topic, int teller, (string Light, string Glow) first, (string Light, string Glow) second, double street)
    {
        if (topic == Numbers)
        {
            _ = Write(slide, 40, 56, 470, 50, s_quarters[teller].Name, 36, Paint("FFFFFF"), ParagraphAlignment.Center);
            Chart chart = AddChart(slide, teller, ChartVariant.ClusteredColumn, 40, 110, 470, 420, 32, second.Light);
            chart.Series[0].Format.Fill = Fill.None;
            chart.Series[0].Format.Line = Line(second.Light, 6);
            chart.Series[0].Format.Effects = Glowing(second.Glow, 14);
            return;
        }

        (string Path, (string Light, string Glow) Color)[] tubes = topic switch
        {
            Heist =>
            [
                ("M64 150 C120 84 210 104 276 140 C342 104 432 84 488 150 C500 230 440 286 372 280 C320 276 300 226 276 226 C252 226 232 276 180 280 C112 286 52 230 64 150 Z "
                    + "M122 186 C146 158 194 160 222 196 C196 224 148 226 122 186 Z M430 186 C406 158 358 160 330 196 C356 224 404 226 430 186 Z", second),
                ("M196 334 L356 334 L408 392 L276 524 L144 392 Z M144 392 L408 392 M196 334 L228 392 L276 524 L324 392 L356 334 M228 392 L276 334 L324 392", first),
                ("M96 330 L96 374 M74 352 L118 352 M456 440 L456 492 M430 466 L482 466", ("FFFFFF", "FF9AF0")),
            ],
            Wedding =>
            [
                (Circle(196, 370, 122), second),
                (Circle(346, 370, 122), second),
                ("M150 182 L242 182 L270 214 L196 270 L122 214 Z M122 214 L270 214 M164 214 L196 270 L228 214", ("8DF6FF", "00B4FF")),
                (Heart(306, 74, 156), first),
            ],
            _ =>
            [
                ("M392 74 C286 104 232 200 262 300 C292 398 392 446 492 410 C410 400 352 344 340 268 C328 190 346 122 392 74 Z", ("FFF08A", "FFB000")),
                ("M92 414 C70 330 86 230 154 160 C222 230 238 330 216 414 Z " + Circle(154, 272, 30) + "M80 352 L40 420 L48 456 L92 414 M228 352 L268 420 L260 456 L216 414", second),
                ("M120 438 C112 480 132 500 154 530 C176 500 196 480 188 438 M154 440 L154 478", ("FFB27A", "FF5A00")),
                ("M464 168 L464 212 M442 190 L486 190 M66 104 L66 140 M48 122 L84 122 M420 300 L420 324 M408 312 L432 312", first),
            ],
        };
        foreach ((string path, (string light, string glow)) in tubes)
        {
            string mirrored = Pair().Replace(path, pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Groups[1].Value} {street + 6 + ((street - double.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture)) * 0.36):0.#}"));
            _ = Draw(slide, mirrored, Fill.None, Line(glow + "78", 9));
            _ = Draw(slide, path, Fill.None, Line(light, 8), Glowing(glow, 20));
        }
    }

    // ---- A Swiss poster: a grid, huge type, one shape and one color ----

    private static void Swiss(Slide slide, int topic, int teller, Words words)
    {
        const string Ink = "111111";
        const string Ground = "F4F2EC";
        string color = ((string[])["F0301C", "FF6FA8", "2456FF", "FFB800"])[topic];
        slide.Background.SetFill(Paint(Ground));
        switch (topic)
        {
            case Heist:
                _ = Draw(slide, Circle(980, 40, 228), Paint(color));
                _ = Draw(slide, Ticks(980, 40, 182, 214, 60), Fill.None, Line(Ground, 5) with { Cap = LineCap.Flat });
                _ = Draw(slide, Circle(980, 40, 140), Paint(Ground));
                _ = Draw(slide, Circle(980, 40, 82), Paint(Ink));
                _ = Draw(slide, Ray(980, 40, 130, 50, 134, 18), Paint(Ink));
                _ = Draw(slide, Circle(980, 40, 27), Paint(color));
                break;
            case Wedding:
                // Each ring has a border in the color of the ground where it lies on the other one.
                foreach ((string border, string ring) in ((string, string)[])[(Circle(850, 180, 200), Circle(850, 180, 200)), (Circle(1118, 180, 200), Circle(1118, 180, 200)), (Arc(850, 180, 200, -80, -16), Arc(850, 180, 200, -82, -14))])
                {
                    _ = Draw(slide, border, Fill.None, Line(Ground, 108) with { Cap = LineCap.Flat });
                    _ = Draw(slide, ring, Fill.None, Line(color, 84) with { Cap = LineCap.Flat });
                }

                break;
            case Numbers:
                Chart chart = AddChart(slide, teller, ChartVariant.ClusteredColumn, 736, 40, 520, 656, 44, Ink);
                chart.Series[0].Format.Fill = Paint(color);
                break;
            default:
                // Half a moon, and the other half in stripes.
                _ = Draw(slide, "M940 -210 C791 -210 670 -89 670 60 C670 209 791 330 940 330 Z", Paint(color));
                _ = Draw(slide, string.Concat(Enumerable.Range(0, 9).Select(static i => i * 40).Select(static y => $"M940 {y} L{Point(940 + Math.Sqrt((270 * 270) - Math.Pow(y - 60, 2)), y)} ")), Fill.None, Line(color, 14) with { Cap = LineCap.Flat });
                _ = Draw(slide, "M620 196 C800 206 1120 140 1300 -10", Fill.None, Line(Ink, 5));
                _ = Draw(slide, Circle(1086, 111, 28), Paint(Ink));
                break;
        }

        // The size of the title follows from its longest line, and its last line stands at the same place on every poster.
        string[] lines = words.Title.Split('\n');
        double size = Math.Min((topic == Numbers ? 430 : 390) / (lines.Length * 0.82), (topic == Numbers ? 660 : 1180) / (lines.Max(static line => line.Length) * 0.54));
        double height = lines.Length * size * 0.85;
        _ = Write(slide, 50, 676 - height, 1220, height, words.Title, size, Paint(Ink), spacing: 78);

        _ = Shape(slide, PresetShape.Rectangle, 56, 40, 500, 8, Paint(Ink));
        Sign(slide, teller, 56, 72, 88, Paint(Ink));
        _ = Write(slide, 172, 70, 420, 200, words.Line, 42, Paint(Ink), spacing: 90);
        if (topic == Numbers)
        {
            _ = Write(slide, 172, 176, 390, 60, s_quarters[teller].Name, 34, Paint(color));
        }
    }

    // ---- Kindergarten: cut paper, glue and googly eyes ----

    private static void Paper(Slide slide, int topic, int teller, Words words)
    {
        (string back, string hill, string ground) = topic switch
        {
            Heist => ("F7C66B", "E58A3C", "8C4A2F"),
            Wedding => ("BFE6F2", "9AD17B", "5FA84F"),
            Numbers => ("FFE58A", "7CCBC0", "2E8F87"),
            _ => ("2B3A78", "5A66A8", "C9C6D6"),
        };
        slide.Background.SetFill(Paint(back));
        Cut(slide, "M-10 590 C140 520 300 600 470 556 C680 500 860 600 1010 540 C1120 500 1220 540 1290 520 L1290 740 L-10 740 Z", Paint(hill));
        Cut(slide, "M-10 664 L60 652 L130 668 L220 646 L330 662 L420 650 L540 672 L650 652 L770 664 L880 642 L1010 660 L1120 644 L1210 658 L1290 640 L1290 740 L-10 740 Z", Paint(ground));

        Cards(slide, words.Title, topic + teller);

        // The line stands on a sheet of school paper, held by two pieces of tape.
        const double Tilt = -2;
        VectorShape sheet = Shape(slide, PresetShape.Rectangle, 60, 420, 660, 138, Paint("FFFFFF"), effects: new EffectList(OuterShadow: Shadow("00000070", 8, 6, 70)));
        Turn(sheet, Tilt);
        Turn(Draw(slide, "M60 460 L720 460 M60 500 L720 500 M60 540 L720 540", Fill.None, Line("9CC4EE", 2)), Tilt);

        Center(Write(slide, 84, 420, 612, 138, words.Line, 50, Paint("26222E"), ParagraphAlignment.Center, spacing: 86, angle: Tilt));
        foreach ((double x, double y, double angle) in ((double, double, double)[])[(20, 420, -40), (670, 398, 38)])
        {
            Turn(Shape(slide, PresetShape.Rectangle, x, y, 96, 34, Fill.Pattern(PresetPattern.WideUpwardDiagonal, Color("FF8FB3"), Color("FFD5E2"))), angle);
        }

        Collage(slide, topic, teller);

        // Who made it.
        string name = ((string[])["Cat, age 4", "Pirate, age 5", "Lawyer, age 6½"])[teller];
        Sign(slide, teller, 62, 604, 74, Paint("FFFFFF"), effects: new EffectList(OuterShadow: Shadow("00000080", 3, 4, 70)));
        _ = Write(slide, 156, 616, 520, 60, name, 44, Paint("FFFFFF"), effects: new EffectList(OuterShadow: Shadow("00000080", 3, 3, 70)));
    }

    // A title with one card for each letter, a little crooked. The cards of one color are one shape.
    private static void Cards(Slide slide, string title, int start)
    {
        (string Color, string Ink)[] cards = [("E8443A", "FFFFFF"), ("FFFFFF", "26222E"), ("2F7DD1", "FFFFFF"), ("FFD23F", "26222E"), ("3FA35B", "FFFFFF"), ("F58AB0", "26222E")];
        string[] paths = new string[cards.Length];
        var letters = new List<(string Letter, double X, double Y, int Card, double Angle)>();
        string[] lines = title.Split('\n');
        double step = Math.Min(102, Math.Min((lines.Length == 2 ? 900 : 760) / lines.Max(static line => line.Length - (0.55 * line.Count(static letter => letter == ' '))), 340 / (lines.Length * 1.14)));
        double y = lines.Length == 2 ? 50 : 214 - (lines.Length * step * 0.57);
        foreach (string line in lines)
        {
            double x = 44;
            foreach (char letter in line)
            {
                int chance = letters.Count + start;
                if (letter != ' ')
                {
                    (double a, double b, int card) = (chance * 5 % 8, chance * 3 % 7, chance * 5 % 7 % cards.Length);
                    paths[card] += $"M{Point(x + a, y + b)} L{Point(x + step - 6 - b, y + a)} L{Point(x + step - 4 - a, y + (step * 1.06) - b)} L{Point(x + b, y + (step * 1.06) - a)} Z ";
                    letters.Add(($"{letter}", x, y, card, (chance * 5 % 13) - 6));
                }

                x += letter == ' ' ? step * 0.45 : step;
            }

            y += step * 1.14;
        }

        foreach ((int i, string path) in paths.Index().Where(static cut => cut.Item is not null))
        {
            Cut(slide, path, Paint(cards[i].Color), 3);
        }

        foreach ((string letter, double left, double top, int card, double angle) in letters)
        {
            Center(Write(slide, left - 10, top, step + 16, step * 1.04, letter, step * 0.9, Paint(cards[card].Ink), ParagraphAlignment.Center, angle: angle));
        }
    }

    private static void Collage(Slide slide, int topic, int teller)
    {
        switch (topic)
        {
            case Heist:
                Cut(slide, "M850 250 L1130 244 L1136 600 L846 606 Z", Paint("5B7083"));
                Cut(slide, "M880 280 L1102 276 L1106 570 L878 574 Z", Paint("2C3742"));
                Cut(slide, "M896 520 L972 518 L984 566 L886 568 Z M1000 518 L1076 516 L1090 564 L990 566 Z M946 466 L1024 464 L1036 512 L936 514 Z", Fill.Pattern(PresetPattern.DottedDiamond, Color("FFF3B0"), Color("F5BE2E")));
                Cut(slide, "M1130 244 L1252 208 L1256 650 L1136 600 Z", Paint("7F97AB"));
                Cut(slide, Circle(1194, 430, 32), Paint("F5BE2E"));
                Cut(slide, "M862 606 L910 604 L906 640 L866 640 Z M1070 602 L1120 600 L1118 636 L1074 638 Z", Paint("2C3742"));
                Eyes(slide, 950, 362, 46);
                _ = Draw(slide, "M930 432 C960 456 1010 456 1046 430", Fill.None, Line("FFFFFF", 8));
                break;
            case Wedding:
                Cut(slide, "M812 520 L1248 512 L1240 660 L820 664 Z", Fill.Pattern(PresetPattern.WideUpwardDiagonal, Color("FFB7CF"), Color("FFFFFF")));
                Cut(slide, "M868 390 L1194 384 L1200 516 L862 522 Z", Paint("F58AB0"));
                Cut(slide, "M930 270 L1132 266 L1138 388 L926 392 Z", Fill.Pattern(PresetPattern.DottedDiamond, Color("E8443A"), Color("FFF6E0")));
                Cut(slide, "M862 384 L1200 378 L1200 410 C1170 440 1150 404 1118 418 C1086 440 1060 404 1028 420 C1000 440 970 406 940 422 C910 440 890 408 862 420 Z M806 512 L1254 504 L1254 536 C1220 566 1190 532 1150 546 C1110 566 1070 532 1030 548 C990 566 950 532 910 548 C870 566 840 536 806 548 Z", Paint("FFFFFF"));
                Cut(slide, Heart(966, 128, 132), Paint("E8443A"));
                Eyes(slide, 1000, 446, 28);
                _ = Draw(slide, "M1014 480 C1024 490 1036 490 1046 478", Fill.None, Line("26222E", 7));
                break;
            case Numbers:
                Cut(slide, string.Concat(Enumerable.Range(0, 12).Select(static i => Ray(1130, 130, i * 30, 78, 122, 11))), Paint("F58A2E"));
                Cut(slide, Circle(1130, 130, 78), Paint("FFC81F"));
                Eyes(slide, 1104, 118, 24);
                _ = Draw(slide, "M1096 156 C1114 176 1146 176 1164 154", Fill.None, Line("26222E", 7));
                Chart chart = AddChart(slide, teller, ChartVariant.ClusteredColumn, 770, 250, 480, 420, 36, "26222E");
                string[] colors = ["E8443A", "2F7DD1", "F58AB0", "3FA35B"];
                PresetPattern[] patterns = [PresetPattern.WideUpwardDiagonal, PresetPattern.DottedDiamond, PresetPattern.LargeCheckerBoard, PresetPattern.DarkHorizontal];
                for (int i = 0; i < colors.Length; i++)
                {
                    DataPointFormat point = chart.Series[0].Points[i].GetOrCreateFormat();
                    point.Format.Fill = Fill.Pattern(patterns[i], Color("FFFFFF"), Color(colors[i]));
                    point.Format.Effects = new EffectList(OuterShadow: Shadow("00000080", 6, 5, 70));
                }

                break;
            default:
                Cut(slide, Circle(1130, 180, 128), Paint("F4EFD8"));
                Cut(slide, Circle(1200, 232, 26) + Circle(1070, 254, 18) + Circle(1160, 92, 16), Paint("D8CFAE"), 2);
                Eyes(slide, 1100, 158, 30);
                _ = Draw(slide, "M1098 212 C1112 226 1138 226 1152 210", Fill.None, Line("26222E", 7));
                Cut(slide, "M880 590 L846 690 L906 650 L936 706 L960 650 L1018 680 L980 588 Z", Paint("F58A2E"));
                Cut(slide, "M862 480 L790 580 L800 624 L872 580 Z M994 476 L1068 572 L1060 618 L988 576 Z", Paint("2F7DD1"));
                Cut(slide, "M930 268 C850 356 838 470 868 596 L992 592 C1020 470 1008 356 930 268 Z", Paint("FFFFFF"));
                Cut(slide, "M930 268 C896 306 874 344 862 386 L996 384 C984 342 962 304 930 268 Z", Paint("E8443A"));
                Cut(slide, Circle(930, 456, 42), Paint("7CCBE8"));
                Cut(slide, "M868 560 L992 556 L992 594 L868 598 Z", Fill.Pattern(PresetPattern.WideUpwardDiagonal, Color("FFD23F"), Color("E8443A")), 2);
                Cut(slide, Star(790, 396, 24) + Star(1200, 400, 28) + Star(1110, 520, 22), Paint("FFD23F"), 3);
                break;
        }
    }

    // A piece of paper is a shape with a shadow.
    private static void Cut(Slide slide, string path, Fill fill, double height = 5)
    {
        _ = Draw(slide, path, fill, effects: new EffectList(OuterShadow: Shadow("00000080", height * 1.4, height, 70)));
    }

    private static void Eyes(Slide slide, double x, double y, double radius)
    {
        double next = x + (radius * 2.1);
        Cut(slide, Circle(x, y, radius) + Circle(next, y - 4, radius), Paint("FFFFFF"), 3);
        _ = Draw(slide, Circle(x + (radius * 0.3), y + (radius * 0.35), radius * 0.5) + Circle(next - (radius * 0.4), y + (radius * 0.2), radius * 0.5), Paint("26222E"));
    }

    // ---- What the looks share ----

    // The sign of the teller: a paw, a hook or a paragraph sign, in a square.
    private static void Sign(Slide slide, int teller, double x, double y, double size, Fill fill, EffectList? effects = null)
    {
        if (teller == 2)
        {
            Center(Write(slide, x - size, y, size * 3, size, "§", size * 1.15, fill, ParagraphAlignment.Center, effects: effects));
            return;
        }

        string path = teller == 0
            ? "M50 46 C68 46 86 66 86 82 C86 98 66 94 50 90 C34 94 14 98 14 82 C14 66 32 46 50 46 Z " + Ellipse(13, 44, 11, 15) + Ellipse(37, 21, 12, 17) + Ellipse(63, 21, 12, 17) + Ellipse(87, 44, 11, 15)
            : "M42 0 L94 0 L88 24 L48 24 Z M60 24 L77 24 L77 62 C77 86 62 100 42 100 C22 100 7 86 7 62 L4 36 L29 62 L22 62 C22 77 30 85 42 85 C54 85 60 77 60 62 Z";
        _ = Draw(slide, Place(path, x, y, size / 100), fill, effects: effects);
    }

    // The numbers of the teller as a chart that has nothing but its columns, their values and the quarters.
    private static Chart AddChart(Slide slide, int teller, ChartVariant type, double x, double y, double width, double height, double size, string color)
    {
        (string name, double[] values) = s_quarters[teller];
        ChartShape frame = slide.Shapes.Shapes.AddChart(type, Box(x, y, width, height), new NewChartData(["Q1", "Q2", "Q3", "Q4"], [new NewChartSeries(name, [.. values])]));
        Chart chart = frame.Chart;
        chart.RemoveTitle();
        chart.HideLegend();
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 34;
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
        foreach (RunProperties run in (RunProperties[])[chart.TextFormat.DefaultRun, chart.Series[0].DataLabels!.TextFormat.DefaultRun])
        {
            (run.Size, run.Bold, run.Fill, run.Latin) = (Pixels(size), true, Paint(color), new TextFont(SlideGallery.Font));
        }

        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.Format.Line = NoLine;
            axis.MajorTickMark = TickMark.None;
            axis.SetGridlines(major: false, minor: false);
            if (axis.Kind == AxisKind.Value)
            {
                axis.TickLabelPosition = TickLabelPosition.None;
                axis.Scaling = new AxisScaling(Minimum: 0);
            }
        }

        return chart;
    }

    private static VectorShape Write(Slide slide, double x, double y, double width, double height, string text, double size, Fill fill, ParagraphAlignment alignment = ParagraphAlignment.Left,
        double spacing = 100, LineProperties? outline = null, EffectList? effects = null, double angle = 0)
    {
        VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(x, y, width, height), text);
        TextBodyProperties body = box.TextBody!.Properties;
        body.InsetLeft = body.InsetTop = body.InsetRight = body.InsetBottom = Length.Zero;
        foreach (Paragraph paragraph in box.TextBody.Paragraphs)
        {
            paragraph.Properties.Alignment = alignment;
            paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(spacing));
            foreach (RunProperties run in paragraph.Runs.Select(static run => run.Properties))
            {
                (run.Size, run.Bold, run.Fill, run.Latin) = (Pixels(size), true, fill, new TextFont(SlideGallery.Font));
                (run.Outline, run.Effects) = (outline, effects);
            }
        }

        Turn(box, angle);
        return box;
    }

    private static void Center(VectorShape text)
    {
        text.TextBody!.Properties.Anchor = TextAnchor.Center;
    }

    private static void Turn(VectorShape shape, double degrees)
    {
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees) };
    }

    private static VectorShape Shape(Slide slide, PresetShape form, double x, double y, double width, double height, Fill fill, LineProperties? line = null, EffectList? effects = null)
    {
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, Box(x, y, width, height));
        (shape.Format.Fill, shape.Format.Line, shape.Format.Effects) = (fill, line ?? NoLine, effects);
        return shape;
    }

    // A shape from the path data of SVG, in pixels of the slide. The paths here have only pairs of numbers, so the frame of the shape can be read from them.
    private static VectorShape Draw(Slide slide, string path, Fill fill, LineProperties? line = null, EffectList? effects = null)
    {
        (double X, double Y)[] points = [.. Pair().Matches(path).Select(static pair => (double.Parse(pair.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture)))];
        (double x, double y) = (points.Min(static point => point.X), points.Min(static point => point.Y));
        (double width, double height) = (Math.Max(1, points.Max(static point => point.X) - x), Math.Max(1, points.Max(static point => point.Y) - y));
        VectorShape shape = Shape(slide, PresetShape.Rectangle, x, y, width, height, fill, line, effects);
        shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(x, y, width, height) });
        return shape;
    }

    [GeneratedRegex(@"(-?[\d.]+) (-?[\d.]+)")]
    private static partial Regex Pair();

    // The same path at another place, and in another size.
    private static string Place(string path, double x, double y, double scale = 1)
    {
        return Pair().Replace(path, pair => Point(x + (double.Parse(pair.Groups[1].Value, CultureInfo.InvariantCulture) * scale), y + (double.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture) * scale)));
    }

    private static string Point(double x, double y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{x:0.#} {y:0.#}");
    }

    private static string Polar(double x, double y, double radius, double degrees)
    {
        return Point(x + (radius * Math.Cos(degrees * Math.PI / 180)), y + (radius * Math.Sin(degrees * Math.PI / 180)));
    }

    private static string Circle(double x, double y, double radius)
    {
        return Ellipse(x, y, radius, radius);
    }

    private static string Ellipse(double x, double y, double a, double b)
    {
        const double K = 0.5523;
        return $"M{Point(x + a, y)} C{Point(x + a, y + (K * b))} {Point(x + (K * a), y + b)} {Point(x, y + b)} C{Point(x - (K * a), y + b)} {Point(x - a, y + (K * b))} {Point(x - a, y)} "
            + $"C{Point(x - a, y - (K * b))} {Point(x - (K * a), y - b)} {Point(x, y - b)} C{Point(x + (K * a), y - b)} {Point(x + a, y - (K * b))} {Point(x + a, y)} Z ";
    }

    private static string Heart(double x, double y, double width)
    {
        return Place("M50 92 C20 66 0 48 0 27 C0 10 12 0 26 0 C37 0 46 6 50 16 C54 6 63 0 74 0 C88 0 100 10 100 27 C100 48 80 66 50 92 Z ", x, y, width / 100);
    }

    private static string Star(double x, double y, double radius)
    {
        return $"M{string.Join(" L", Enumerable.Range(0, 10).Select(i => Polar(x, y, i % 2 == 0 ? radius : radius * 0.45, (i * 36) - 90)))} Z ";
    }

    private static string Ray(double x, double y, double degrees, double from, double to, double spread)
    {
        return $"M{Polar(x, y, from, degrees - spread)} L{Polar(x, y, to, degrees)} L{Polar(x, y, from, degrees + spread)} Z ";
    }

    private static string Ticks(double x, double y, double from, double to, int count)
    {
        return string.Concat(Enumerable.Range(0, count).Select(i => $"M{Polar(x, y, i % 5 == 0 ? from - 14 : from, 360.0 * i / count)} L{Polar(x, y, to, 360.0 * i / count)} "));
    }

    private static string Arc(double x, double y, double radius, double from, double to)
    {
        return $"M{string.Join(" L", Enumerable.Range(0, 17).Select(i => Polar(x, y, radius, from + ((to - from) * i / 16))))}";
    }

    // Light on a wall: a color that fades to nothing.
    private static void Light(Slide slide, double x, double y, double a, double b, string color, double strength)
    {
        string alpha = ((int)(strength * 255)).ToString("X2", CultureInfo.InvariantCulture);
        _ = Shape(slide, PresetShape.Ellipse, x - a, y - b, 2 * a, 2 * b, Radial(color + alpha, color + "00", color + "00"));
    }

    private static EffectList Glowing(string color, double radius)
    {
        return new(Glow: new Glow(Color(color + "90"), Pixels(radius)));
    }

    private static EffectList Blurred(double radius)
    {
        return new(Blur: new Blur(Pixels(radius), true));
    }

    private static OuterShadow Shadow(string color, double blur, double distance, double degrees)
    {
        return OuterShadow.Default(Color(color)) with { BlurRadius = Pixels(blur), Distance = Pixels(distance), Direction = Angle.FromDegrees(degrees), Alignment = RectAlignment.Center };
    }

    private static LineProperties NoLine { get; } = new() { Fill = Fill.None };

    private static LineProperties Line(string color, double width)
    {
        return new() { Fill = Paint(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };
    }

    private static SolidFill Paint(string color)
    {
        return Fill.Solid(Color(color));
    }

    private static GradientFill Gradient(double degrees, params string[] colors)
    {
        return Fill.LinearGradient(Angle.FromDegrees(degrees), Stops(colors));
    }

    private static GradientFill Radial(params string[] colors)
    {
        var half = Ratio.FromPercent(50);
        return Fill.PathGradient(PathShadeKind.Circle, new RelativeRect(half, half, half, half), Stops(colors));
    }

    private static GradientStop[] Stops(string[] colors)
    {
        return [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), Color(color)))];
    }

    // Six digits for red, green and blue. Two more, as in CSS, say how opaque the color is.
    private static ColorSpec Color(string hex)
    {
        var color = ColorSpec.FromHex(hex[..6]);
        return hex.Length == 6 ? color : color.WithAlpha(Ratio.FromFraction(Convert.ToByte(hex[6..], 16) / 255.0));
    }

    private static Length Pixels(double value)
    {
        return Length.FromInches(value / 96);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));
    }

    // ---- A small SVG ----

    [GeneratedRegex("<text [^>]*fill-opacity=\"0\".*?</text>| id=\"s[0-9-]+\"| data-ref=\"[^\"]*\"|(?<=<(rect |path d=\"M[^M\"]*\")[^>]*) fill-rule=\"evenodd\"|(?<=stroke-linejoin=\"round\") stroke-miterlimit=\"[0-9]+\"| (?=/>)", RegexOptions.Singleline)]
    private static partial Regex Unused();

    [GeneratedRegex(@"(?<=[1-9]\d*\.\d)\d+|\b0(?=\.\d)|xlink:(?=href)")]
    private static partial Regex Longer();

    [GeneratedRegex("(?<= d=\")[MLQCZ0-9 .-]+(?=\")")]
    private static partial Regex AbsolutePath();

    // A shape with a fill and a line is written as two equal paths, one for each. One path can have both.
    [GeneratedRegex("(<g transform=\"[^\"]*\">)(<path d=\"[^\"]*\")([^>]*)/></g>\\1\\2 fill=\"none\"")]
    private static partial Regex FillThenLine();

    [GeneratedRegex("([MLQCZ])([^MLQCZ]*)")]
    private static partial Regex PathPart();

    // The same path in fewer letters: each point is counted from the point before, a line that is level or upright has one number, and a curve that goes on in the
    // direction of the one before it leaves out its first point, as most curves of a font can.
    private static string Relative(string path)
    {
        var result = new StringBuilder();
        char last = ' ';
        bool dotted = false;
        (decimal X, decimal Y) now = default, start = default;
        (decimal X, decimal Y)? ahead = null;
        foreach (Match part in PathPart().Matches(path))
        {
            char command = char.ToLowerInvariant(part.Value[0]);
            decimal[] at = [.. part.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static number => decimal.Parse(number, CultureInfo.InvariantCulture))];
            decimal[] steps = [.. at.Select((number, i) => number - (i % 2 == 0 ? now.X : now.Y))];
            (decimal X, decimal Y) end = at.Length == 0 ? start : (at[^2], at[^1]);
            (decimal X, decimal Y) control = command == 'q' ? (at[0], at[1]) : default;
            if (command == 'q' && ahead is { } point && Math.Abs(point.X - at[0]) + Math.Abs(point.Y - at[1]) <= 0.2m)
            {
                (command, steps, control) = ('t', steps[2..], point);
            }
            else if (command == 'l' && (steps[0] == 0 || steps[1] == 0))
            {
                (command, steps) = steps[1] == 0 ? ('h', steps[..1]) : ('v', steps[1..]);
            }

            ahead = command is 'q' or 't' ? ((2 * end.X) - control.X, (2 * end.Y) - control.Y) : null;
            (now, start) = (end, command == 'm' ? end : start);
            _ = result.Append(command == last && command != 'm' ? "" : command);
            foreach (string number in steps.Select(static step => step.ToString("#.###;-#.###;0", CultureInfo.InvariantCulture)))
            {
                bool apart = number[0] == '-' || char.IsLetter(result[^1]) || (number[0] == '.' && dotted);
                _ = result.Append(apart ? "" : " ").Append(number);
                dotted = number.Contains('.', StringComparison.Ordinal);
            }

            last = command;
        }

        return result.ToString();
    }

    /// <summary>What a slide says.</summary>
    private sealed record Words(string Title, string Line);
}
