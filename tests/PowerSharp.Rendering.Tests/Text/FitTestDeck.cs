// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>
/// One slide and a font whose lines can be worked out by hand: every character is half as wide as the font size, and a line is 1.2 times as high.
/// </summary>
internal sealed class FitTestDeck : IDisposable
{
    /// <param name="ascent">The ascent of the font in thousandths; its descent is 200. Only the text of charts has lines of this height.</param>
    public FitTestDeck(short ascent = 800)
    {
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Add(Presentation.Layouts[0]);
        foreach (Shape placeholder in Slide.Shapes.Shapes.ToArray())
        {
            Slide.Shapes.Shapes.Remove(placeholder);
        }

        TextBody probe = AddTextBox("x");
        var options = new FontOptions();
        Fonts = FontProvider.Create(options with
        {
            Sources = options.Sources with { MemoryFonts = [CreateFont(probe.Paragraphs[0].GetEffectiveEndProperties().Latin.Typeface, ascent: ascent)], IncludeSystemFonts = false },
        });
        Slide.Shapes.Shapes.Remove((VectorShape)probe.Owner!);
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public FontProvider Fonts { get; }

    /// <summary>Adds a text box at (100, 100) pt whose insets are 0 and whose text has 20 pt, so that a line is 24 pt high and a character 10 pt wide.</summary>
    public TextBody AddTextBox(string text, double width = 200, double height = 24, Autofit? autofit = null)
    {
        VectorShape shape = Slide.Shapes.Shapes.AddTextBox(Bounds(100, 100, width, height), text);
        TextBody body = shape.TextBody!;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        if (autofit is not null)
        {
            body.Properties.Autofit = autofit;
        }

        SetSize(body, 20);
        return body;
    }

    public static void SetSize(TextBody body, double points)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            run.Properties.Size = Length.FromPoints(points);
        }
    }

    public static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public void Dispose()
    {
        Fonts.Dispose();
        Presentation.Dispose();
    }

    // A TrueType font with the characters U+0020 to U+007E, and those of further ranges in ascending order, without outlines.
    internal static byte[] CreateFont(string family, ushort advance = 500, short ascent = 800, params ReadOnlySpan<(int First, int Last)> ranges)
    {
        return MetricTestFont.Create(family, advance, ascent, ranges);
    }
}
