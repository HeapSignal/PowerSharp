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

    /// <summary>What the page leaves out of the code: the spacing and colors of the text, and a chart that has nothing but its columns and a time for each hour.</summary>
    public static void Finish(VectorShape title, VectorShape note, Chart chart)
    {
        var tight = TextSpacing.FromPercent(Ratio.FromPercent(84));
        title.TextBody!.Paragraphs[0].Properties.LineSpacing = tight;
        foreach (Paragraph paragraph in note.TextBody!.Paragraphs)
        {
            paragraph.Properties.LineSpacing = tight;
            foreach (Run run in paragraph.Runs)
            {
                run.Properties.Bold = true;
                run.Properties.Fill = Fill.Solid(ColorSpec.FromHex("FFD9A0"));
            }
        }

        note.TextBody.Paragraphs[1].Runs.First().Properties.Size = Length.FromPoints(30);
        chart.RemoveTitle();
        chart.HideLegend();
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(17);
        chart.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromHex("9CC4C1"));
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 60;
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.Format.Line = new LineProperties { Fill = Fill.None };
            axis.MajorTickMark = TickMark.None;
            axis.SetGridlines(major: false, minor: false);
            if (axis.Kind == AxisKind.Value)
            {
                axis.TickLabelPosition = TickLabelPosition.None;
            }
            else
            {
                axis.TickLabelSkip = 4;
            }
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
