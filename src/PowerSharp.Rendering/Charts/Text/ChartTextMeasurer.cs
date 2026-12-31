// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A chart text after layout (T17.02.01).</summary>
/// <param name="Owner">What laid out the text and makes its body.</param>
/// <param name="Input">The text.</param>
/// <param name="Box">The settings of the box of the layout.</param>
/// <param name="Layout">The layout.</param>
/// <param name="Lines">The box around the lines, before the rotation of the text.</param>
/// <param name="Wraps">Whether lines break at the width of the box.</param>
internal sealed record ChartTextBlock(ChartTextMeasurer Owner, ChartTextInput Input, TextBoxSettings Box, TextLayout Layout, RectangleF Lines, bool Wraps) : ISceneTextSource
{
    private TextBody? _body;

    /// <summary>Gets the body with the text, which only a drawing needs.</summary>
    internal TextBody Body => _body ?? GetBody();

    /// <summary>Gets <see cref="Body"/>, which is made once: a drawn text can be read by several threads.</summary>
    public TextBody GetBody()
    {
        return _body ?? Interlocked.CompareExchange(ref _body, Owner.CreateBody(Input, Wraps), null) ?? _body;
    }

    internal int LineCount => Layout.Lines.Count;

    /// <summary>Gets the width of the lines, before the rotation.</summary>
    internal double TextWidth => Lines.Width;

    /// <summary>Gets the height of the lines, before the rotation.</summary>
    internal double TextHeight => Lines.Height;

    internal double LineHeight => LineCount > 0 ? TextHeight / LineCount : 0;

    /// <summary>Gets the clockwise rotation in degrees.</summary>
    internal double RotationDegrees { get; init; }

    /// <summary>Gets the width of the box around the rotated text.</summary>
    internal double Width => Extent(TextWidth, TextHeight);

    /// <summary>Gets the height of the box around the rotated text.</summary>
    internal double Height => Extent(TextHeight, TextWidth);

    /// <summary>Gets the size of a box that is larger than the text, around the rotated box.</summary>
    /// <param name="along">How much longer the box is than the lines.</param>
    /// <param name="across">How much higher the box is than the lines.</param>
    internal (double Width, double Height) GetBox(double along, double across)
    {
        return (Extent(TextWidth + along, TextHeight + across), Extent(TextHeight + across, TextWidth + along));
    }

    private double Extent(double along, double across)
    {
        // Quarter turns are exact.
        (double sine, double cosine) = (RotationDegrees % 180) switch
        {
            0 => (0.0, 1.0),
            90 or -90 => (1.0, 0.0),
            _ => DeterministicMath.SinCos(RotationDegrees * Math.PI / 180),
        };
        return (Math.Abs(cosine) * along) + (Math.Abs(sine) * across);
    }
}

/// <summary>
/// Lays out the text of a chart with the paragraph engine of chapter 12 (T17.02.01, RR-CHR-005). A text is laid out once for each width, however often the
/// passes of the chart layout ask for it.
/// </summary>
internal sealed class ChartTextMeasurer
{
    // A chart with more labels mostly repeats their texts, or shows few of them.
    private const int MaxReserved = 256;

    private static readonly SearchValues<char> s_words = SearchValues.Create(" 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    // The control characters below the space, and the ends of lines and paragraphs of Unicode.
    private static readonly SearchValues<char> s_breaks = SearchValues.Create(
        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u0009\u000A\u000B\u000C\u000D\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F\u0085\u2028\u2029");

    private readonly ModelNode _owner;
    private readonly TextLayoutInputBuilder _inputs;
    private readonly Func<TextLayoutInput, bool, TextLayout> _layOut;
    private readonly EffectiveTheme? _theme;

    // Most texts are laid out in one way only, which the text keeps itself (ChartTextInput.Block): these are the others.
    private readonly Dictionary<(ChartTextInput Text, double Width, double? Rotation), ChartTextBlock> _blocks = [];

    // The input of a text on one line, for each formatting: the resolution of the formatting costs more than the layout of a label.
    private readonly Dictionary<(ChartTextStyle Style, ParagraphAlignment Alignment, bool Wraps, bool IsRightToLeft), TextLayoutInput> _lines = [];
    private readonly Dictionary<(string Text, ChartTextStyle Style, ParagraphAlignment Alignment), ChartTextInput> _labels = [];

    // The light layouts of texts on one line, for each formatting, or null where a text needs the full layout.
    private readonly Func<TextLayoutInput, bool, LineLayouts?>? _getLight;
    private readonly Dictionary<(ChartTextStyle Style, ParagraphAlignment Alignment, bool IsTitle, bool IsRightToLeft), (TextBoxSettings Box, LineLayouts? Layouts)> _light = [];

    // One style for all that were made of the same formats: each series has its own style for its labels.
    private readonly Dictionary<ChartTextStyle, ChartTextStyle> _styles = new(ChartTextStyle.SourceComparer);

    // The heights of plain texts of several lines: they go with the font, which goes with the formatting and the script, and with the number of lines.
    private readonly Dictionary<(ChartTextStyle Style, bool HasLetters, int Lines), double> _heights = [];
    private readonly CancellationToken _ct;

    /// <summary>Creates a measurer.</summary>
    /// <param name="owner">The frame of the chart, which gives the theme and the language of the page.</param>
    /// <param name="inputs">Builds the inputs of the layouts. Who draws the text has to use the same one, as it knows the paints.</param>
    /// <param name="layOut">Lays out a text; the second argument tells whether it is that of a title.</param>
    /// <param name="theme">The theme of the chart when it is not that of the page; it gives the fonts.</param>
    internal ChartTextMeasurer(ModelNode owner, TextLayoutInputBuilder inputs, Func<TextLayoutInput, bool, TextLayout> layOut, EffectiveTheme? theme = null)
    {
        _theme = theme;
        _owner = owner;
        _inputs = inputs;
        _layOut = layOut;
    }

    private ChartTextMeasurer(ModelNode owner, TextLayoutInputBuilder inputs, Func<TextLayoutInput, bool, TextLayout> layOut, Func<TextLayoutInput, bool, LineLayouts?> getLight, EffectiveTheme? theme, CancellationToken ct)
        : this(owner, inputs, layOut, theme)
    {
        _getLight = getLight;
        _ct = ct;
    }

    /// <summary>Creates a measurer for a frame on a page.</summary>
    internal static ChartTextMeasurer Create(PageBuildState page, ModelNode owner, EffectiveTheme? theme = null)
    {
        (TextLayoutOptions options, TextLayoutOptions titles) = GetOptions(SessionFonts.LayoutOptions(page.Options));
        TextLayoutCache layouts = page.Request.Caches.TextLayouts;
        IFontProvider fonts = page.Snapshot.Fonts;
        return new ChartTextMeasurer(
            owner,
            page.TextInputs,
            (input, isTitle) => layouts.GetOrLayout(input, fonts, isTitle ? titles : options, page.CancellationToken),
            (input, isTitle) => layouts.GetLines(input, fonts, isTitle ? titles : options),
            theme,
            page.CancellationToken);
    }

    /// <summary>Creates a measurer without a page.</summary>
    internal static ChartTextMeasurer Create(IFontProvider fonts, ModelNode owner, EffectiveTheme? theme = null, CancellationToken ct = default)
    {
        (TextLayoutOptions options, TextLayoutOptions titles) = GetOptions(TextLayoutOptions.Default);
        return new ChartTextMeasurer(
            owner,
            new TextLayoutInputBuilder(),
            (input, isTitle) => TextLayoutEngine.Layout(input, fonts, isTitle ? titles : options, ct),
            (input, isTitle) => LineLayouter.Create(input, fonts, isTitle ? titles : options) is { } layouter ? new LineLayouts(layouter) : null,
            theme,
            ct);
    }

    // A line of a chart is as high as its font, in titles with the external leading, as measured in PowerPoint; a caller who chose other rules than those of PowerPoint keeps them.
    private static (TextLayoutOptions Texts, TextLayoutOptions Titles) GetOptions(TextLayoutOptions options)
    {
        return options.Compatibility == LayoutCompatibility.PowerPoint
            ? (options with { Compatibility = LayoutCompatibility.PowerPointCharts }, options with { Compatibility = LayoutCompatibility.PowerPointChartTitles })
            : (options, options);
    }

    /// <summary>Lays out a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxWidth">The length at which lines break, before the rotation; infinity for none.</param>
    /// <param name="rotationDegrees">A rotation that replaces the declared one, or <see langword="null"/>.</param>
    internal ChartTextBlock Measure(ChartTextInput text, double maxWidth = double.PositiveInfinity, double? rotationDegrees = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool wraps = double.IsFinite(maxWidth);
        double rotation = rotationDegrees ?? text.RotationDegrees;
        ChartTextBlock? first = text.Block;
        if (!wraps && first is not null && first.Owner == this && first.RotationDegrees == rotation)
        {
            return first;
        }

        if (_blocks.TryGetValue((text, maxWidth, rotationDegrees), out ChartTextBlock? known))
        {
            return known;
        }

        TextBoxSettings box;
        TextLayout layout;
        if (!wraps && _getLight is not null && IsLine(text) && GetLight(text) is { Layouts: { } layouts } light)
        {
            (box, layout) = (light.Box, layouts.GetOrLayout(text.Text, _ct));
        }
        else
        {
            TextLayoutInput input = CreateInput(text, wraps, new SizeF(wraps ? (float)Math.Max(maxWidth, 1) : 0, 0));
            (box, layout) = (input.Box, _layOut(input, text.IsTitle));
        }

        var block = new ChartTextBlock(this, text, box, layout, GetBounds(layout), wraps) { RotationDegrees = rotation };
        if (!wraps && first?.Owner != this)
        {
            text.Block = block;
        }
        else
        {
            _blocks.Add((text, maxWidth, rotationDegrees), block);
        }

        return block;
    }

    private (TextBoxSettings Box, LineLayouts? Layouts) GetLight(ChartTextInput text)
    {
        (ChartTextStyle, ParagraphAlignment, bool, bool) key = (GetShared(text.Style), text.Alignment, text.IsTitle, text.IsRightToLeft);
        if (!_light.TryGetValue(key, out (TextBoxSettings Box, LineLayouts? Layouts) known))
        {
            TextLayoutInput input = CreateInput(text, wraps: false, default);
            known = (input.Box, _getLight!(input, text.IsTitle));
            _light.Add(key, known);
        }

        return known;
    }

    /// <summary>Makes room for the layouts of a number of texts with one formatting.</summary>
    internal void Reserve(ChartTextInput text, int count)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_getLight is not null && IsLine(text))
        {
            GetLight(text).Layouts?.Reserve(Math.Min(count, MaxReserved));
        }
    }

    private ChartTextStyle GetShared(ChartTextStyle style)
    {
        if (_styles.TryGetValue(style, out ChartTextStyle? known))
        {
            return known;
        }

        _styles.Add(style, style);
        return style;
    }

    private TextLayoutInput CreateInput(ChartTextInput text, bool wraps, SizeF size)
    {
        (ChartTextStyle, ParagraphAlignment, bool, bool) key = (GetShared(text.Style), text.Alignment, wraps, text.IsRightToLeft);
        bool isLine = IsLine(text);
        if (isLine && _lines.TryGetValue(key, out TextLayoutInput? known))
        {
            LayoutParagraph line = known.Paragraphs[0];
            return known with { TextRectangle = size, Paragraphs = [line with { Inlines = [new LayoutInline.Text(text.Text, line.Inlines[0].Style, 0, text.Text.Length)] }] };
        }

        TextLayoutInput input = _inputs.Build(CreateBody(text, wraps), size);
        if (isLine && input.Paragraphs is [{ Inlines: [LayoutInline.Text] }])
        {
            _lines.Add(key, input);
        }

        return input;
    }

    // A control character can end a paragraph or a line.
    private static bool IsLine(ChartTextInput text)
    {
        return !text.IsRich && text.Text.Length > 0 && !text.Text.AsSpan().ContainsAny(s_breaks);
    }

    /// <summary>Makes the body of a text, on a shape of its own.</summary>
    internal TextBody CreateBody(ChartTextInput text, bool wraps)
    {
        TextBody body = text.CreateBody(wraps);
        if (_theme is not null)
        {
            UseFonts(body, _theme);
        }

        // The shape connects the body with the theme of the page for the time of the drawing; the frame does not know it.
        var shape = new VectorShape();
        ((ITextBodyOwner)shape).SetTextBody(body);
        shape.AttachTo(_owner);
        return body;
    }

    /// <summary>Tells whether not even one line of a text fits in a height. It is a quick test: a text that does not pass it may still be too high.</summary>
    internal bool IsTooHigh(ChartTextInput text, double height)
    {
        ArgumentNullException.ThrowIfNull(text);

        // The line of another script can be lower than that of digits, but not half as high.
        return !text.IsRich && height < MeasureLabel("0", text.Style, alignment: text.Alignment).TextHeight / 2;
    }

    /// <summary>
    /// Gets the height of a line of digits with which PowerPoint counts the lines that fit beside an axis: the ascent, the descent and the line gap of the font, each to the nearest 1/200 pt. Measured for
    /// 15 sizes of Arial from 8 to 28 pt (corpus/charts/axis-scaling/README.md).
    /// </summary>
    internal double GetGridLineHeight(ChartTextStyle style)
    {
        const double StepsPerPoint = 200;
        if (MeasureLabel("0", style).Layout.Lines is not [var line, ..])
        {
            return 0;
        }

        // The lines of titles have the line gap above their text, those of labels do not.
        double gap = Measure(new ChartTextInput("0", style) { IsTitle = true }, rotationDegrees: 0).Layout.Lines is [var title, ..] ? title.AscentPt - line.AscentPt : 0;
        return (Steps(line.AscentPt) + Steps(line.DescentPt) + Steps(gap)) / StepsPerPoint;

        static double Steps(double points)
        {
            return Math.Round(points * StepsPerPoint, MidpointRounding.AwayFromZero);
        }
    }

    /// <summary>Gets the ascent and the descent of the font of a formatting in points, of which PowerPoint makes the distances around the axes.</summary>
    internal (double Ascent, double Descent) GetFont(ChartTextStyle style)
    {
        ChartTextBlock digit = MeasureLabel("0", style);
        return digit.Layout.Lines is [var line, ..] ? (line.AscentPt, digit.TextHeight - line.AscentPt) : (0, 0);
    }

    /// <summary>Lays out a short text on one line, once for each text and formatting.</summary>
    internal ChartTextBlock MeasureLabel(string text, ChartTextStyle style, double rotationDegrees = 0, ParagraphAlignment alignment = ParagraphAlignment.Center)
    {
        style = GetShared(style);
        if (!_labels.TryGetValue((text, style, alignment), out ChartTextInput? input))
        {
            input = new ChartTextInput(text, style) { Alignment = alignment };
            _labels.Add((text, style, alignment), input);
        }

        return Measure(input, rotationDegrees: rotationDegrees);
    }

    /// <summary>
    /// Counts the lines that a text has in a width without laying it out, or gets <see langword="null"/> where only the layout can tell: only words of ASCII letters and digits
    /// with one space between them are counted, and only when no line comes near the end of the space, as the glyphs of two lines do not influence each other.
    /// </summary>
    /// <param name="line">The text on one line, not rotated.</param>
    /// <param name="maxWidth">The length at which lines break.</param>
    internal static int? CountLines(ChartTextBlock line, double maxWidth)
    {
        ArgumentNullException.ThrowIfNull(line);
        string text = line.Input.Text;
        if (!IsPlain(line) || line.Layout.GlyphRuns[0].Run is not { SourceText.Length: var length } run || length != text.Length)
        {
            return null;
        }

        // More than the kerning with a space that a line loses at its end.
        double margin = Math.Max(1, line.TextHeight / 12);
        ReadOnlySpan<float> advances = run.Positions.Advances;
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
        int lines = 1;
        double start = 0;
        double word = 0;
        double pen = 0;
        for (int i = 0; i < advances.Length; i++)
        {
            bool isSpace = text[clusters[i].Start] == ' ';
            if (isSpace && clusters[i].Length != 1)
            {
                return null;
            }

            pen += advances[i];
            if (isSpace)
            {
                word = pen;
            }
            else if (i + 1 == advances.Length || text[clusters[i + 1].Start] == ' ')
            {
                // The end of a word: it goes on, or it starts the next line.
                if (Math.Abs(pen - start - maxWidth) < margin)
                {
                    return null;
                }

                if (pen - start > maxWidth)
                {
                    if (word == start || pen - word > maxWidth - margin)
                    {
                        return null;
                    }

                    start = word;
                    lines++;
                }
            }
        }

        return lines;
    }

    /// <summary>Gets the height of texts with the formatting of another one on a number of lines, or <see langword="null"/> when none was laid out.</summary>
    internal double? FindHeight(ChartTextBlock line, int lines)
    {
        ArgumentNullException.ThrowIfNull(line);
        return _heights.TryGetValue((GetShared(line.Input.Style), HasLetters(line.Input.Text), lines), out double height) ? height : null;
    }

    /// <summary>Keeps the height of a text for which <see cref="CountLines"/> gave a number.</summary>
    internal void RememberHeight(ChartTextBlock line, int lines, double height)
    {
        ArgumentNullException.ThrowIfNull(line);
        _heights[(GetShared(line.Input.Style), HasLetters(line.Input.Text), lines)] = height;
    }

    // Text in the one font of its formatting, without two spaces in a row and without any at the ends.
    private static bool IsPlain(ChartTextBlock line)
    {
        string text = line.Input.Text;
        return !line.Input.IsRich
            && line.RotationDegrees == 0
            && line.Layout is { Lines.Count: 1, GlyphRuns.Count: 1 }
            && (line.Layout.IsLight || line.Layout.GetPlainItem() is not null)
            && text is not ([] or [' ', ..] or [.., ' '])
            && !text.AsSpan().ContainsAnyExcept(s_words)
            && !text.Contains("  ", StringComparison.Ordinal);
    }

    private static bool HasLetters(string text)
    {
        return text.AsSpan().ContainsAnyInRange('A', 'z');
    }

    // The body is laid out on the page, so that the fonts of another theme are named in it.
    private static void UseFonts(TextBody body, EffectiveTheme theme)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                if (item switch { Run run => run.Properties, TextField field => field.Properties, LineBreak lineBreak => lineBreak.Properties, _ => null } is { } target)
                {
                    Use(target);
                }
            }

            Use(paragraph.EndProperties);
        }

        void Use(RunProperties properties)
        {
            properties.Latin = Find(properties.Latin);
            properties.EastAsian = Find(properties.EastAsian);
            properties.ComplexScript = Find(properties.ComplexScript);
        }

        TextFont? Find(TextFont? font)
        {
            return font?.ThemeReference is { } reference && theme.ResolveTypeface(reference, script: null) is { Length: > 0 } typeface ? new TextFont(typeface) : font;
        }
    }

    private static RectangleF GetBounds(TextLayout layout)
    {
        if (layout.Lines.Count == 0)
        {
            return default;
        }

        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LayoutLine line = layout.Lines[i];
            var a = Vector2.Transform(new Vector2(line.Bounds.Left, line.Bounds.Top), layout.FrameTransform);
            var b = Vector2.Transform(new Vector2(line.Bounds.Right, line.Bounds.Bottom), layout.FrameTransform);
            min = Vector2.Min(min, Vector2.Min(a, b));
            max = Vector2.Max(max, Vector2.Max(a, b));
        }

        return RectangleF.FromEdges(min.X, min.Y, max.X, max.Y);
    }
}
