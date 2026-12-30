// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// Lays out many short texts that differ only in their characters, such as the labels of a chart or the cells of a table (NFR-CHR-005, NFR-TBL-003, NFR-SCN-001). The first text of printable ASCII characters goes through
/// <see cref="BodyLayouter"/>; the heights of the lines, the face and everything else that does not depend on the characters is taken from its result, so that a further text on as many lines needs only its
/// glyphs, its widths and its places. Only plain words are broken into lines here. The numbers are the same to the last bit. Whatever else a caller asks of such a layout, the full layout answers, which is made at that time.
/// </summary>
/// <remarks>Safe for concurrent use: threads that ask at the same time compute equal patterns.</remarks>
internal sealed class LineLayouter
{
    // A text that comes so near to the end of its line may be broken: the line breaker decides, in steps of its own.
    private const float LineEndMargin = 1;

    // A word that comes so near to the end of its line is left to the line breaker.
    private const float BreakMargin = 0.05f;

    // Longer texts are laid out as any other.
    private const int MaxGlyphs = 64;

    // Texts on more lines are laid out as any other.
    private const int MaxLines = 8;

    private static readonly SearchValues<char> s_words = SearchValues.Create(" 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");
    private static readonly SearchValues<char> s_letters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    // Printable ASCII, as a set: the search for a range of characters boxes them in code that is not optimized yet.
    private static readonly SearchValues<char> s_printable = SearchValues.Create(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

    private readonly TextLayoutInput _input;
    private readonly IFontProvider _fonts;
    private readonly TextLayoutOptions _options;
    private readonly ParagraphShaper _shaper;

    // Letters give a text their script, and a text without any has none: patterns for each, by the number of lines.
    private readonly Pattern?[] _words = new Pattern?[MaxLines];
    private readonly Pattern?[] _numbers = new Pattern?[MaxLines];

    private LineLayouter(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        _input = input;
        _fonts = fonts;
        _options = options;
        _shaper = new ParagraphShaper(fonts, null, options.DisableLigatures, options.Compatibility);
    }

    /// <summary>Creates a layouter for texts with the formatting of an input.</summary>
    /// <param name="input">An input with one paragraph of one text, whose characters do not matter.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options.</param>
    /// <returns>The layouter, or <see langword="null"/> when texts with this formatting need the full layout.</returns>
    internal static LineLayouter? Create(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(options);
        return IsLine(input, options) ? new LineLayouter(input, fonts, options) : null;
    }

    /// <summary>Tells whether an input has one paragraph of one text, with nothing about its formatting that needs the full layout.</summary>
    /// <param name="input">The input.</param>
    /// <param name="options">The options.</param>
    internal static bool IsLine(TextLayoutInput input, TextLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        TextBoxSettings box = input.Box;
        return input is { Transform: null, Paragraphs: [{ Bullet: null, Style: { RightToLeft: false, Alignment: LayoutAlignment.Left or LayoutAlignment.Center or LayoutAlignment.Right }, Inlines: [LayoutInline.Text { IsField: false } text] }] }
            && box is { ColumnCount: <= 1, AnchorCenter: false, VerticalType: LayoutVerticalType.Horizontal, Warp: null, VerticalOverflow: LayoutVerticalOverflow.Overflow }
            && IsFixed(box)
            && !(box.Wrap && options.IsOptimalLineBreaking)
            && text.Style is { Caps: LayoutCaps.None, BaselineShift: 0, Underline: UnderlineStyle.None, Strike: StrikeStyle.None, HighlightKey: null, RightToLeft: false, NormalizeHeight: false, Fonts.Symbol: null };
    }

    // The scale of the text is known, and the size of a shape that follows its text depends on nothing but the height of the line: without wrapping also on its width.
    private static bool IsFixed(TextBoxSettings box)
    {
        return box.Autofit switch
        {
            { Kind: LayoutAutofitKind.None } => true,
            { Kind: LayoutAutofitKind.Shape } => box.Wrap,
            { Kind: LayoutAutofitKind.Normal } autofit => autofit is { IsStale: false, FontScale: 1 },
            _ => false,
        };
    }

    /// <summary>Tells whether the text of an input is one that a light layout can be made of.</summary>
    /// <param name="input">An input for which <see cref="Create"/> gives a layouter.</param>
    internal static bool HasSimpleText(TextLayoutInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Paragraphs[0].Inlines[0] is LayoutInline.Text { SourceOffset: 0, Value: { Length: > 0 and <= MaxGlyphs } value } text && text.SourceLength == value.Length && !value.AsSpan().ContainsAnyExcept(s_printable);
    }

    /// <summary>Gets a value indicating whether lines break at the end of the area. A light layout is only made of a text that does not reach it, so that all fit alike.</summary>
    internal bool Wraps => _input.Box.Wrap;

    /// <summary>Lays out a text.</summary>
    /// <param name="text">The text, not empty and without line breaks.</param>
    /// <param name="cancellationToken">Cancels a full layout.</param>
    /// <param name="input">The input with this text where the caller has it already, for a full layout.</param>
    internal TextLayout Layout(string text, CancellationToken cancellationToken, TextLayoutInput? input = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (text.Length > MaxGlyphs || text.AsSpan().ContainsAnyExcept(s_printable))
        {
            return LayoutFully(text, isRepeated: false, input, cancellationToken);
        }

        Pattern?[] patterns = text.AsSpan().ContainsAny(s_letters) ? _words : _numbers;
        if (Place(text, patterns) is { } light)
        {
            return light;
        }

        TextLayout full = LayoutFully(text, isRepeated: false, input, cancellationToken);
        if (full.Lines.Count is > 0 and <= MaxLines && Volatile.Read(ref patterns[full.Lines.Count - 1]) is null && Pattern.Create(full, _shaper) is { } created)
        {
            var trial = (Pattern?[])patterns.Clone();
            trial[full.Lines.Count - 1] = created;
            if (Place(text, trial) is { } same && IsSame(full, same))
            {
                Volatile.Write(ref patterns[full.Lines.Count - 1], created);
            }
        }

        return full;
    }

    /// <summary>Lays out a text with all that <see cref="TextLayout"/> can tell.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isRepeated">Whether the text was laid out before, so that nothing is reported once more.</param>
    /// <param name="input">The input with this text, or <see langword="null"/> to make it.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal TextLayout LayoutFully(string text, bool isRepeated, TextLayoutInput? input = null, CancellationToken cancellationToken = default)
    {
        if (input is null)
        {
            LayoutParagraph line = _input.Paragraphs[0];
            input = _input with { Paragraphs = [line with { Inlines = [new LayoutInline.Text(text, line.Inlines[0].Style, 0, text.Length)] }] };
        }

        return new BodyLayouter(input, _fonts, _options, isRepeated).Layout(cancellationToken);
    }

    // The steps and their order are those of ParagraphShaper.AddClusters, LineBreaker, LineAligner.Align and BodyLayouter.CreateRun, as sums of floating-point numbers depend on them.
    private TextLayout? Place(string text, Pattern?[] patterns)
    {
        // All patterns ask the same of the shaper; one of several lines also knows the area of the lines behind the first.
        Pattern? pattern = null;
        LineArea? following = null;
        for (int i = 0; i < MaxLines; i++)
        {
            if (Volatile.Read(ref patterns[i]) is { } known)
            {
                pattern ??= known;
                following ??= known.Following;
            }
        }

        if (pattern is null)
        {
            return null;
        }

        FontFace face = pattern.Request.Face;
        foreach (char c in text)
        {
            if (!face.TryGetGlyph(c, out _))
            {
                return null;
            }
        }

        ShapedText shaped = _shaper.Shape(text, pattern.Request);
        int count = shaped.GlyphCount;
        if (count is 0 or > MaxGlyphs || shaped.Direction != TextDirection.LeftToRight || shaped.IsVertical)
        {
            return null;
        }

        ReadOnlySpan<int> sources = shaped.Clusters;
        ReadOnlySpan<GlyphPosition> positions = shaped.Positions;
        float unit = pattern.Request.EmSize / face.UnitsPerEm;

        // The advance of each cluster, at the index of its first glyph.
        Span<float> widths = stackalloc float[MaxGlyphs];
        float pen = pattern.Area.StartPt;
        float contentEnd = pen;
        int glyphs = 0;
        int characters = 0;
        for (int glyph = 0; glyph < count;)
        {
            int first = glyph;
            int start = sources[glyph];
            float advance = 0;
            for (; glyph < count && sources[glyph] == start; glyph++)
            {
                advance += positions[glyph].XAdvance * unit;
            }

            int end = glyph < count ? sources[glyph] : text.Length;
            if (end <= start || (first == 0 && start != 0))
            {
                return null;
            }

            widths[first] = advance + pattern.SpacingPt;
            pen += widths[first];
            if (text.AsSpan(start, end - start).ContainsAnyExcept(' '))
            {
                (contentEnd, glyphs, characters) = (pen, glyph, end);
            }
        }

        if (glyphs == 0)
        {
            return null;
        }

        if (!_input.Box.Wrap || pen - pattern.Area.StartPt < pattern.Area.WidthPt - LineEndMargin)
        {
            return Volatile.Read(ref patterns[0]) is { } single
                ? new TextLayout(this, text, single.Layout, CreateLine(single, 0, 0, text.Length, contentEnd, out double left), CreateRun(text, shaped, widths, new LineSpan(0, glyphs, 0, characters, text.Length, contentEnd), left, single, 0))
                : null;
        }

        Span<LineSpan> lines = stackalloc LineSpan[MaxLines];
        int lineCount = following is { } area ? Break(text, shaped, widths, pattern.Area, area, lines) : 0;
        if (lineCount == 0 || Volatile.Read(ref patterns[lineCount - 1]) is not { } several)
        {
            return null;
        }

        var placed = new LayoutLine[lineCount];
        var runs = new PositionedGlyphRun[lineCount];
        for (int i = 0; i < lineCount; i++)
        {
            LineSpan line = lines[i];
            placed[i] = CreateLine(several, i, line.Start, line.End - line.Start, line.ContentEndPt, out double left);
            runs[i] = CreateRun(text, shaped, widths, line, left, several, i);
        }

        return new TextLayout(this, text, several.Layout, placed, runs);
    }

    /// <summary>Breaks a text of plain words into lines, as <see cref="LineBreaker"/> does.</summary>
    /// <returns>The number of lines, or 0 when only the line breaker can tell.</returns>
    private static int Break(string text, ShapedText shaped, ReadOnlySpan<float> widths, LineArea first, LineArea following, Span<LineSpan> lines)
    {
        if (text[0] == ' ' || text[^1] == ' ' || text.AsSpan().ContainsAnyExcept(s_words) || text.Contains("  ", StringComparison.Ordinal))
        {
            return 0;
        }

        ReadOnlySpan<int> sources = shaped.Clusters;
        int count = sources.Length;
        int lineCount = 0;
        for (int start = 0; start < count;)
        {
            if (lineCount == lines.Length)
            {
                return 0;
            }

            LineArea area = lineCount == 0 ? first : following;
            float limit = area.EndPt + LineBreaker.WidthTolerance;
            float pen = area.StartPt;
            float contentEnd = pen;
            int content = start;
            int next = count;

            // The last place where the line can end, which is behind a space.
            int opportunity = -1;
            (int Content, float ContentEndPt) before = default;
            for (int glyph = start; glyph < count;)
            {
                int cluster = glyph;
                while (glyph < count && sources[glyph] == sources[cluster])
                {
                    glyph++;
                }

                bool isSpace = text[sources[cluster]] == ' ';
                if (isSpace && (glyph < count ? sources[glyph] : text.Length) - sources[cluster] != 1)
                {
                    return 0;
                }

                if (!isSpace && cluster > start && text[sources[cluster] - 1] == ' ')
                {
                    (opportunity, before) = (cluster, (content, contentEnd));
                }

                pen += widths[cluster];
                if (isSpace)
                {
                    continue;
                }

                if (Math.Abs(pen - limit) < BreakMargin)
                {
                    return 0;
                }

                if (pen > limit)
                {
                    // A word that is wider than the line is broken inside, and glyphs that depend on the word before are shaped again.
                    if (opportunity < 0 || IsUnsafe(shaped, opportunity))
                    {
                        return 0;
                    }

                    (next, (content, contentEnd)) = (opportunity, before);
                    break;
                }

                (content, contentEnd) = (glyph, pen);
            }

            lines[lineCount++] = new LineSpan(start, content, sources[start], content < count ? sources[content] : text.Length, next < count ? sources[next] : text.Length, contentEnd);
            start = next;
        }

        return lineCount;
    }

    private static bool IsUnsafe(ShapedText shaped, int glyph)
    {
        GlyphFlags flags = GlyphFlags.None;
        for (int i = glyph; i < shaped.GlyphCount && shaped.Clusters[i] == shaped.Clusters[glyph]; i++)
        {
            flags |= shaped.Flags[i];
        }

        return (flags & GlyphFlags.UnsafeToBreak) != 0;
    }

    private static LayoutLine CreateLine(Pattern pattern, int index, int start, int length, float contentEnd, out double left)
    {
        LineArea area = index == 0 ? pattern.Area : pattern.Following!.Value;
        LayoutLine line = pattern.Layout.Lines[index];
        double width = contentEnd - area.StartPt;
        left = area.StartPt + ((area.WidthPt - width) * pattern.Position);
        return new LayoutLine(0, start, length, new RectangleF((float)left, line.Bounds.Y, (float)width, line.Bounds.Height), line.BaselinePt, line.AscentPt, line.DescentPt, line.EndReason);
    }

    private static PositionedGlyphRun CreateRun(string text, ShapedText shaped, ReadOnlySpan<float> widths, in LineSpan line, double left, Pattern pattern, int index)
    {
        PositionedGlyphRun model = pattern.Layout.GlyphRuns[index];
        FontFace face = pattern.Request.Face;
        float emSize = pattern.Request.EmSize;
        ReadOnlySpan<int> sources = shaped.Clusters;
        ReadOnlySpan<GlyphPosition> positions = shaped.Positions;
        int count = line.EndGlyph - line.FirstGlyph;
        Span<uint> ids = stackalloc uint[MaxGlyphs];
        Span<double> pens = stackalloc double[MaxGlyphs + 1];
        Span<PointF> offsets = stackalloc PointF[MaxGlyphs];
        Span<GlyphCluster> clusters = stackalloc GlyphCluster[MaxGlyphs];
        Span<float> advances = stackalloc float[MaxGlyphs];
        double scale = (double)emSize / face.UnitsPerEm;
        double place = left;
        for (int glyph = line.FirstGlyph; glyph < line.EndGlyph;)
        {
            int first = glyph;
            int start = sources[glyph];
            double at = place;
            for (; glyph < line.EndGlyph && sources[glyph] == start; glyph++)
            {
                GlyphPosition position = positions[glyph];
                int to = glyph - line.FirstGlyph;
                ids[to] = shaped.GlyphIds[glyph];
                pens[to] = at;
                offsets[to] = new PointF((float)(position.XOffset * scale), (float)(-position.YOffset * scale));
                at += (float)(position.XAdvance * scale);
            }

            clusters[(first - line.FirstGlyph)..(glyph - line.FirstGlyph)].Fill(new GlyphCluster(start - line.Start, (glyph < sources.Length ? sources[glyph] : text.Length) - start));
            place += widths[first];
        }

        pens[count] = place;
        for (int i = 0; i < count; i++)
        {
            advances[i] = (float)(pens[i + 1] - pens[i]);
        }

        var run = GlyphRun.Create(
            face,
            emSize,
            ids[..count],
            GlyphPositions.Create(advances[..count], offsets[..count]),
            new PointF((float)pens[0], model.Run.Origin.Y),
            GlyphOrientation.Horizontal,
            model.Run.BidiLevel,
            model.Run.Language,
            text[line.Start..line.ContentEnd],
            clusters[..count]);
        return new PositionedGlyphRun(run, 0, index, line.Start, line.ContentEnd - line.Start, model.Style);
    }

    private static bool IsSame(TextLayout first, TextLayout second)
    {
        if (first.Lines.Count != second.Lines.Count || first.ContentBounds != second.ContentBounds || (second.HasOverflow && second.Overflow.ExcessWidthPt != 0))
        {
            return false;
        }

        for (int i = 0; i < first.Lines.Count; i++)
        {
            if (first.Lines[i] != second.Lines[i] || first.GlyphRuns[i] != second.GlyphRuns[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A line of a text.</summary>
    /// <param name="FirstGlyph">The index of its first glyph.</param>
    /// <param name="EndGlyph">The index of the glyph behind its last word.</param>
    /// <param name="Start">The index of its first character.</param>
    /// <param name="ContentEnd">The index of the character behind its last word.</param>
    /// <param name="End">The index of the first character of the next line.</param>
    /// <param name="ContentEndPt">Where its last word ends when it starts at the start of its area.</param>
    private readonly record struct LineSpan(int FirstGlyph, int EndGlyph, int Start, int ContentEnd, int End, float ContentEndPt);

    /// <summary>What the texts of one kind on one number of lines have in common.</summary>
    /// <param name="Layout">The layout of the first of them, in full.</param>
    /// <param name="Request">What is asked of the shaper.</param>
    /// <param name="Area">Where the first line may be.</param>
    /// <param name="Following">Where the others may be; <see langword="null"/> for one line.</param>
    /// <param name="Position">Where a line stands in the area: 0 at its start, 1 at its end.</param>
    /// <param name="SpacingPt">The character spacing.</param>
    private sealed record Pattern(TextLayout Layout, ShapingRequest Request, LineArea Area, LineArea? Following, double Position, float SpacingPt)
    {
        internal static Pattern? Create(TextLayout layout, ParagraphShaper shaper)
        {
            if (layout.GlyphRuns.Count != layout.Lines.Count || layout.GetPlainItem() is not { } plain)
            {
                return null;
            }

            double position = plain.Style.Alignment switch
            {
                LayoutAlignment.Center => 0.5,
                LayoutAlignment.Right => 1,
                _ => 0,
            };
            return new Pattern(layout, shaper.CreateRequest(plain.Item, plain.Item.Face!, ParagraphShaper.GetEmSize(plain.Item, 1)), plain.Area, plain.Following, position, plain.Item.Style.SpacingPt);
        }
    }
}

/// <summary>A list with one item, which needs no array.</summary>
/// <typeparam name="T">The item.</typeparam>
internal sealed class SingleList<T>(T item) : IReadOnlyList<T>
{
    public int Count => 1;

    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
            return item;
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        yield return item;
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
#pragma warning restore PSR003
