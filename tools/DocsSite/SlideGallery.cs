// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Export.Svg;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.DocsSite;

/// <summary>What the slides of the site have in common: the theme, the fonts, and the drawing as SVG.</summary>
internal static class SlideGallery
{
    /// <summary>The font of the site, which the slides use too, so the same pictures come out on every computer.</summary>
    public const string Font = "Archivo";

    public static FontOptions Fonts(string assets)
    {
        return new()
        {
            Sources = new FontSourceSet { Folders = [Path.Combine(assets, "fonts")], IncludeSystemFonts = false },
            DefaultRegularFont = Font,
        };
    }

    /// <summary>A deck in the colors of the site.</summary>
    public static Presentation NewDeck()
    {
        var deck = Presentation.Create();
        Theme theme = deck.Masters[0].Theme;
        ThemeColors colors = theme.Colors;
        colors.Dark1 = ColorSpec.FromSrgb(0x17, 0x16, 0x1C);
        colors.Dark2 = ColorSpec.FromSrgb(0x46, 0x44, 0x50);
        colors.Light2 = ColorSpec.FromSrgb(0xEF, 0xEE, 0xEA);
        colors.Accent1 = ColorSpec.FromSrgb(0x2B, 0x3B, 0xFF);
        colors.Accent2 = ColorSpec.FromSrgb(0xFF, 0xE1, 0x2E);
        colors.Accent3 = ColorSpec.FromSrgb(0xFF, 0x5C, 0x39);
        colors.Accent4 = ColorSpec.FromSrgb(0x00, 0x8F, 0x7A);
        colors.Accent5 = ColorSpec.FromSrgb(0x9D, 0xA5, 0xFF);
        colors.Accent6 = ColorSpec.FromSrgb(0xB8, 0x2E, 0x6B);
        theme.Fonts.Major.Latin = theme.Fonts.Major.Latin with { Typeface = Font };
        theme.Fonts.Minor.Latin = theme.Fonts.Minor.Latin with { Typeface = Font };
        return deck;
    }

    /// <summary>What the page leaves out of the code: the text of the note, no outlines, and a quiet chart with white text.</summary>
    public static void Finish(VectorShape note, VectorShape arrow, Chart chart)
    {
        RunProperties text = note.TextBody!.Paragraphs[0].Runs.First().Properties;
        text.Size = Length.FromPoints(28);
        text.Bold = true;
        text.Fill = Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Dark1));
        LineProperties none = new() { Fill = Fill.None };
        note.Format.Line = arrow.Format.Line = none;
        SolidFill white = Fill.Solid(ColorSpec.FromHex("FFFFFF"));
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(18);
        chart.TextFormat.DefaultRun.Fill = white;
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 45;
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.Format.Line = none;
            axis.MajorGridlines?.Format.Line = LineProperties.Solid(ColorSpec.FromHex("FFFFFF").WithAlpha(Ratio.FromPercent(18)), Length.FromPoints(1));
        }
    }

    /// <summary>Draws a slide as SVG with outlines for its text; every shape carries its name in <c>data-shape</c>.</summary>
    public static string Draw(Slide slide, FontOptions fonts)
    {
        SvgExportOptions options = SvgExportOptions.Wysiwyg with
        {
            CoordinateDecimals = 2,
            Rendering = new RenderOptions { Fonts = fonts },
            Callbacks = new SvgCallbacks(OnShape: static context => context.SetData("shape", context.Shape.Name)),
        };
        return slide.ToSvgString(options);
    }
}
