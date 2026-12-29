// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.LayoutCalibration;

/// <summary>
/// The decks that isolate the layout constants of chapter 12 section 6.21 (S12.25). Every slide is a case and has its name in <see cref="CalibrationDeck.Cases"/>; the text boxes have no
/// insets, so that all positions follow from the numbers here. <c>tools/LayoutCalibration</c> writes the decks for PowerPoint, and the calibration tests lay out the same decks.
/// </summary>
internal static class CalibrationDecks
{
    /// <summary>The family of the decks that do not compare fonts: the open font of the test set, embedded so that PowerPoint draws with it.</summary>
    public const string Family = "Noto Sans";

    private const string Sentence = "Hamburg quick brown fox jumps over the lazy dog";

    /// <summary>Gets the fonts of the line metrics: common ones, half of them with other proportions in <c>hhea</c> than in <c>OS/2</c>.</summary>
    public static IReadOnlyList<string> LineFonts { get; } =
    [
        "Arial", "Calibri", "Cambria", "Times New Roman", "Verdana", "Georgia", "Courier New", "Consolas", "Candara", "Constantia", "Corbel", "Tahoma", "Trebuchet MS", "Century Gothic",
        "Garamond", "Palatino Linotype", "Book Antiqua", "Gill Sans MT", "Franklin Gothic Book", "Aptos", "Lucida Sans Unicode", "Impact", "Comic Sans MS", "Rockwell", "Bookman Old Style",
    ];

    public static IReadOnlyList<CalibrationDeck> All()
    {
        return [Lines(), Styles(), Autofit(), Boxes(), Decorations(), Warps()];
    }

    /// <summary>Line heights, first lines, and the space between paragraphs, a slide for every font and anchor.</summary>
    public static CalibrationDeck Lines()
    {
        var deck = new CalibrationDeck("lines");
        foreach (string font in LineFonts)
        {
            foreach (TextAnchor anchor in (TextAnchor[])[TextAnchor.Top, TextAnchor.Bottom])
            {
                Slide slide = deck.Add($"{font}, {anchor}");
                for (int i = 0; i < LineRules.Count; i++)
                {
                    TextBody body = Box(slide, 10 + (i * 118), 20, 110, 500, "Hxgaa\nHxgbb\nHxgcc", 24, font);
                    body.Properties.Anchor = anchor;
                    foreach (Paragraph paragraph in body.Paragraphs)
                    {
                        LineRules[i].Apply(paragraph.Properties);
                    }

                    body.Properties.SpaceFirstLastParagraph = LineRules[i].Name == "first and last" ? true : null;
                }
            }
        }

        return deck;
    }

    /// <summary>Gets the spacing of the columns of <see cref="Lines"/>.</summary>
    public static IReadOnlyList<(string Name, Action<ParagraphProperties> Apply)> LineRules { get; } =
    [
        ("single", static p => p.LineSpacing = Percent(100)),
        ("80 %", static p => p.LineSpacing = Percent(80)),
        ("150 %", static p => p.LineSpacing = Percent(150)),
        ("exactly 20 pt", static p => p.LineSpacing = Points(20)),
        ("exactly 50 pt", static p => p.LineSpacing = Points(50)),
        ("space in percent", static p => (p.SpaceBefore, p.SpaceAfter) = (Percent(50), Percent(25))),
        ("space in points", static p => (p.SpaceBefore, p.SpaceAfter) = (Points(11), Points(6))),
        ("first and last", static p => (p.SpaceBefore, p.SpaceAfter) = (Points(11), Points(6))),
    ];

    /// <summary>Raised, lowered, small capitals, synthetic bold and italic, and kerning.</summary>
    public static CalibrationDeck Styles()
    {
        var deck = new CalibrationDeck("styles");
        double[] shifts = [30, 50, 10, -25, -50, -10];
        Slide scripts = deck.Add("scripts");
        for (int i = 0; i < shifts.Length; i++)
        {
            Paragraph paragraph = Box(scripts, 20 + (i % 2 * 470), 20 + (i / 2 * 170), 440, 150, "base", 48).Paragraphs[0];
            paragraph.AppendRun("shift", Text(48)).Properties.Baseline = Ratio.FromPercent(shifts[i]);
        }

        Slide capitals = deck.Add("small capitals");
        Paragraph small = Box(capitals, 20, 20, 900, 90, "Hamburg \u00C4\u00E4\u00DF 123 end", 48).Paragraphs[0];
        small.Runs.First().Properties.Caps = TextCaps.Small;
        Paragraph half = Box(capitals, 20, 140, 900, 90, "Hamburg fox", 21).Paragraphs[0];
        half.Runs.First().Properties.Caps = TextCaps.Small;

        foreach ((string name, bool bold, bool italic) in ((string, bool, bool)[])[("regular", false, false), ("bold", true, false), ("italic", false, true), ("bold italic", true, true)])
        {
            Slide slide = deck.Add("synthetic " + name);
            double[] sizes = [12, 18, 24, 40, 66, 96];
            double y = 10;
            foreach (double size in sizes)
            {
                RunProperties run = Box(slide, 20, y, 900, size * 1.3, "Hamburg fox", size).Paragraphs[0].Runs.First().Properties;
                run.Bold = bold;
                run.Italic = italic;
                y += (size * 1.3) + 8;
            }
        }

        foreach (string font in (string[])["Arial", "Calibri"])
        {
            Slide kerning = deck.Add("kerning " + font);
            double?[] minimums = [null, 0, 12, 100];
            for (int i = 0; i < minimums.Length; i++)
            {
                RunProperties run = Box(kerning, 20, 20 + (i * 90), 900, 80, "AVATAR To We P. LT", 48, font).Paragraphs[0].Runs.First().Properties;
                run.KerningMinSize = minimums[i] is { } minimum ? Length.FromPoints(minimum) : null;
            }
        }

        return deck;
    }

    /// <summary>Text that has to shrink, stored scales, and shapes that grow with their text.</summary>
    public static CalibrationDeck Autofit()
    {
        var deck = new CalibrationDeck("autofit");
        string text = string.Join('\n', Enumerable.Repeat("The quick brown fox jumps over the lazy dog while seven wizards pack my box", 6));
        double[] sizes = [11, 13, 14, 16, 17, 18, 20, 24, 32];
        (double Scale, double Reduction)[] stored = [(92.5, 10), (85, 20), (77.5, 20), (70, 20), (62.5, 20), (55, 20), (47.5, 20), (40, 20), (32.5, 20), (25, 20)];
        foreach ((double scale, double reduction) in stored)
        {
            Slide slide = deck.Add(string.Create(CultureInfo.InvariantCulture, $"scale {scale}, {reduction}"));
            for (int i = 0; i < sizes.Length; i++)
            {
                TextBody body = Box(slide, 10 + (i * 105), 10, 100, 500, "Hxgaa\nHxgbb\nHxgcc", sizes[i]);
                body.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(scale), Ratio.FromPercent(reduction));
                body.Paragraphs[1].Properties.SpaceBefore = Points(10);
                body.Paragraphs[2].Properties.SpaceBefore = Percent(50);
            }
        }

        // Not fitted yet: whether PowerPoint fits them when it opens the deck.
        Slide open = deck.Add("not fitted");
        for (int i = 0; i < 4; i++)
        {
            Box(open, 10 + (i * 235), 20, 220, 380 - (i * 90), text, 18).Properties.Autofit = new Autofit.Normal();
        }

        foreach (TextAnchor anchor in (TextAnchor[])[TextAnchor.Top, TextAnchor.Center, TextAnchor.Bottom])
        {
            Slide grow = deck.Add($"shape, {anchor}");
            for (int i = 0; i < 3; i++)
            {
                TextBody body = Box(grow, 20 + (i * 310), 200, 290, i == 0 ? 40 : 60, i == 1 ? "One line" : text[..180], 18);
                body.Properties.Autofit = new Autofit.Shape();
                body.Properties.Anchor = anchor;
                body.Properties.Wrap = i == 2 ? TextWrapping.None : TextWrapping.Square;
            }
        }

        return deck;
    }

    /// <summary>Anchors, clipping, columns, tabs and bullets.</summary>
    public static CalibrationDeck Boxes()
    {
        var deck = new CalibrationDeck("boxes");
        TextAnchor[] anchors = [TextAnchor.Top, TextAnchor.Center, TextAnchor.Bottom, TextAnchor.Justified, TextAnchor.Distributed];
        Slide anchoring = deck.Add("anchors");
        for (int i = 0; i < anchors.Length; i++)
        {
            Box(anchoring, 20 + (i * 185), 40, 170, 300, "Hxgaa\nHxgbb\nHxgcc", 24).Properties.Anchor = anchors[i];
        }

        TextVerticalOverflow[] modes = [TextVerticalOverflow.Overflow, TextVerticalOverflow.Clip, TextVerticalOverflow.Ellipsis];
        foreach (TextVerticalOverflow mode in modes)
        {
            Slide overflow = deck.Add($"overflow {mode}");
            for (int i = 0; i < 3; i++)
            {
                TextBody body = Box(overflow, 20 + (i * 300), 200, 280, 70, Sentence + ". " + Sentence + ". " + Sentence, 20);
                body.Properties.VerticalOverflow = mode;
                body.Properties.Anchor = anchors[i];
                body.Properties.InsetTop = body.Properties.InsetBottom = Length.FromPoints(6);
            }
        }

        foreach (int count in (int[])[2, 3])
        {
            Slide columns = deck.Add($"{count} columns");
            for (int i = 0; i < 3; i++)
            {
                TextBody body = Box(columns, 20 + (i * 310), 40, 290, 200, Sentence + ". " + Sentence + ". " + Sentence + ". " + Sentence, 16);
                body.Properties.ColumnCount = count;
                body.Properties.ColumnSpacing = Length.FromPoints(12);
                body.Properties.Anchor = anchors[i];
            }

            // Too much text for the columns.
            TextBody full = Box(columns, 20, 330, 290, 60, Sentence + ". " + Sentence + ". " + Sentence, 16);
            full.Properties.ColumnCount = count;
            full.Properties.ColumnSpacing = Length.FromPoints(12);
        }

        Slide tabs = deck.Add("tabs");
        (double At, TabStopAlignment Alignment)[] stops =
        [
            (120, TabStopAlignment.Left), (120, TabStopAlignment.Right), (120, TabStopAlignment.Center), (120, TabStopAlignment.Decimal), (260, TabStopAlignment.Left), (260, TabStopAlignment.Right), (260, TabStopAlignment.Center),
            (260, TabStopAlignment.Decimal), (190, TabStopAlignment.Center), (190, TabStopAlignment.Decimal),
        ];
        for (int i = 0; i < stops.Length; i++)
        {
            Paragraph paragraph = Box(tabs, 20 + (i % 4 * 235), 20 + (i / 4 * 170), 200, 150, "ab\t12.345", 20).Paragraphs[0];
            paragraph.Properties.SetTabStops([new TabStop(Length.FromPoints(stops[i].At), stops[i].Alignment)]);
        }

        Slide bullets = deck.Add("bullets");
        (string Character, double Hanging, double Size)[] marks = [("\u2022", 24, 100), ("\u2022", 4, 100), ("MMMM", 24, 100), ("\u2022", 24, 200), ("\u2013", 40, 50), ("MM", 24, 60)];
        for (int i = 0; i < marks.Length; i++)
        {
            Paragraph paragraph = Box(bullets, 20 + (i % 3 * 310), 20 + (i / 3 * 200), 290, 180, Sentence + " " + Sentence, 24).Paragraphs[0];
            paragraph.Properties.MarginLeft = Length.FromPoints(marks[i].Hanging + 10);
            paragraph.Properties.Indent = Length.FromPoints(-marks[i].Hanging);
            paragraph.Properties.Bullet = new Bullet.Character(marks[i].Character);
            paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont(Family));
            paragraph.Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(marks[i].Size));
        }

        Slide pictures = deck.Add("picture bullets");
        (double Size, double Bullet, int Width)[] images = [(20, 100, 8), (40, 100, 8), (72, 100, 8), (40, 50, 8), (40, 200, 8), (40, 100, 16), (40, 100, 4)];
        for (int i = 0; i < images.Length; i++)
        {
            Paragraph paragraph = Box(pictures, 20 + (i % 3 * 310), 20 + (i / 3 * 170), 290, 160, "Hxg", images[i].Size).Paragraphs[0];
            paragraph.Properties.MarginLeft = Length.FromPoints(100);
            paragraph.Properties.Indent = Length.FromPoints(-100);
            paragraph.Properties.Bullet = new Bullet.Picture(deck.Presentation.Images.Add(CalibrationPictures.Png(images[i].Width, 8)).Reference);
            paragraph.Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(images[i].Bullet));
        }

        return deck;
    }

    /// <summary>The 18 styles of underlines and both strikethroughs.</summary>
    public static CalibrationDeck Decorations()
    {
        var deck = new CalibrationDeck("decorations");
        TextUnderline[] styles = [.. Enum.GetValues<TextUnderline>().Where(static style => style is not (TextUnderline.None or TextUnderline.Unknown))];
        foreach (double size in (double[])[24, 60])
        {
            foreach (TextUnderline style in styles)
            {
                Slide slide = deck.Add(string.Create(CultureInfo.InvariantCulture, $"{style}, {size}"));
                Box(slide, 20, 100, 900, 100, "Hxg two", size).Paragraphs[0].Runs.First().Properties.Underline = style;
            }

            foreach (TextStrike style in (TextStrike[])[TextStrike.Single, TextStrike.Double])
            {
                Slide slide = deck.Add(string.Create(CultureInfo.InvariantCulture, $"strike {style}, {size}"));
                Box(slide, 20, 100, 900, 100, "Hxg two", size).Paragraphs[0].Runs.First().Properties.Strike = style;
            }
        }

        Slide mixed = deck.Add("mixed sizes");
        Paragraph paragraph = Box(mixed, 20, 100, 900, 100, "small ", 20).Paragraphs[0];
        paragraph.Runs.First().Properties.Underline = TextUnderline.Single;
        paragraph.AppendRun("large", Text(60)).Properties.Underline = TextUnderline.Single;
        return deck;
    }

    /// <summary>The text warps with one line and with two.</summary>
    public static CalibrationDeck Warps()
    {
        var deck = new CalibrationDeck("warps");
        foreach (string text in (string[])["Sample", "Sample\nhills"])
        {
            foreach (TextWarpPreset preset in Enum.GetValues<TextWarpPreset>().Where(static preset => preset != TextWarpPreset.Unknown))
            {
                Slide slide = deck.Add($"{preset}, {(text.Contains('\n', StringComparison.Ordinal) ? "two lines" : "one line")}");
                TextBody body = Box(slide, 280, 120, 400, 240, text, 60);
                body.Properties.Wrap = TextWrapping.None;
                body.Properties.Warp = new TextWarp(preset);
            }
        }

        return deck;
    }

    private static TextSpacing Percent(double value)
    {
        return TextSpacing.FromPercent(Ratio.FromPercent(value));
    }

    private static TextSpacing Points(double value)
    {
        return TextSpacing.FromPoints(Length.FromPoints(value));
    }

    private static TextBody Box(Slide slide, double x, double y, double width, double height, string text, double size, string font = Family)
    {
        var bounds = new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
        TextBody body = slide.Shapes.Shapes.AddTextBox(bounds, text).TextBody!;
        TextBodyProperties properties = body.Properties;
        properties.InsetLeft = properties.InsetTop = properties.InsetRight = properties.InsetBottom = Length.Zero;
        properties.Wrap = TextWrapping.Square;
        properties.Autofit = new Autofit.None();
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            Format(run.Properties, size, font);
        }

        return body;
    }

    private static RunProperties Text(double size, string font = Family)
    {
        var properties = new RunProperties();
        Format(properties, size, font);
        return properties;
    }

    private static void Format(RunProperties properties, double size, string font)
    {
        properties.Language = "en-US";
        properties.Size = Length.FromPoints(size);
        properties.Latin = new TextFont(font);
        properties.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0));
    }
}

/// <summary>A deck of <see cref="CalibrationDecks"/>.</summary>
internal sealed class CalibrationDeck(string name) : IDisposable
{
    public string Name { get; } = name;

    public Presentation Presentation { get; } = Presentation.Create();

    /// <summary>Gets the names of the slides.</summary>
    public List<string> Cases { get; } = [];

    public Slide Add(string name)
    {
        Slide slide = Presentation.Slides.Add(Presentation.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        slide.DrawsMasterShapes = false;
        Cases.Add(name);
        return slide;
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}
