// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A glyph run at its place, with what it stands for (RR-LYT-001).</summary>
/// <param name="Run">
/// The glyphs from left to right, with the baseline origin in the frame of the layout. A run with <see cref="IsUpright"/> advances along the
/// line too, but its origin is on the center line of the column.
/// </param>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Style">The formatting, with the style key of the paint.</param>
public sealed record PositionedGlyphRun(GlyphRun Run, int ParagraphIndex, int LineIndex, int Start, int Length, LayoutRunStyle Style)
{
    /// <summary>Gets a value indicating whether the glyphs of vertical text stand upright instead of lying along the line.</summary>
    public bool IsUpright { get; init; }

    /// <summary>
    /// Gets a value indicating whether the origins of the glyphs are their vertical origins on the center line. Otherwise upright glyphs have the
    /// metrics of horizontal text, and their origins are on their baselines.
    /// </summary>
    public bool HasVerticalMetrics { get; init; }

    /// <summary>Gets the variation instance of the face; the default for a static face.</summary>
    public VariationCoordinates Coordinates { get; init; }

    /// <summary>Gets the vertical stretch of each glyph for equal character heights (<c>normalizeH</c>), or <see langword="null"/>.</summary>
    public IReadOnlyList<GlyphHeightTransform>? HeightTransforms { get; init; }
}

/// <summary>A bullet or number at its place (RR-LYT-012).</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the first line of the paragraph in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Bounds">The box of the picture, or of the advance and the height of the line for a label.</param>
/// <param name="StyleKey">The style key of the color of the bullet.</param>
/// <param name="PictureId">The handle of the picture, or -1 for a label.</param>
/// <param name="GlyphRuns">The glyphs of the label; empty for a picture.</param>
public sealed record PositionedBullet(int ParagraphIndex, int LineIndex, RectangleF Bounds, int StyleKey, int PictureId, IReadOnlyList<PositionedGlyphRun> GlyphRuns);

/// <summary>The place of characters on a line that belong together, for example a ligature or a letter with its accents.</summary>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Left">The left edge in points in the frame of the layout.</param>
/// <param name="Right">The right edge.</param>
public readonly record struct TextClusterBox(int Start, int Length, float Left, float Right);

/// <summary>Where a text that starts at the top of its area keeps its lines when the height of the text rectangle changes (NFR-TBL-003).</summary>
/// <param name="Box">The settings of the text.</param>
/// <param name="BlockHeightPt">The height of the lines.</param>
/// <param name="TopPt">Where they start.</param>
internal readonly record struct ResizeLimits(TextBoxSettings Box, double BlockHeightPt, float TopPt)
{
    /// <summary>Tells whether the lines stay where they are in a rectangle of the same width, and fit.</summary>
    /// <param name="textRectangle">The rectangle.</param>
    internal bool Allow(SizeF textRectangle)
    {
        // The decision of BodyLayouter. A row of a table is as high as the text of one of its cells, so that many texts end at the edge.
        var area = TextArea.Get(textRectangle, Box);
        return BlockHeightPt - area.HeightPt <= ColumnLayout.Tolerance && TopPt == (float)area.TopPt;
    }
}

/// <summary>
/// The positions of the text of a body (chapter 12 section 3.4). All positions are in points in the frame of the layout: the origin is the corner
/// of the text area inside the insets where the first line of text at the top starts, x runs along the lines to the right and y from line to
/// line. <see cref="FrameTransform"/> leads from there to the text rectangle.
/// </summary>
/// <remarks>The object does not change and can be used from several threads.</remarks>
public sealed partial class TextLayout
{
    // What a light layout shares with that of the text it was made after.
    private readonly CommonParts _common;

    // A light layout (LineLayouter) has only what a drawing needs. The rest comes from the full layout of the same text.
    private readonly LineLayouter? _source;
    private readonly string? _text;
    private TextLayout? _full;

    internal TextLayout(LayoutLine[] lines, LineContent[] content, PositionedGlyphRun[] runs, PositionedBullet[] bullets, PositionedInlineObject[] objects, LayoutColumn[] columns, RectangleF bounds, Matrix3x2 frameTransform, OverflowInfo overflow, AutofitResult? autofit, LayoutTrace trace, (float Start, float End) frameEdges)
    {
        _common = new CommonParts(content, Array.AsReadOnly(bullets), Array.AsReadOnly(objects), Array.AsReadOnly(columns), frameTransform, overflow, autofit, trace, frameEdges);
        Lines = Array.AsReadOnly(lines);
        GlyphRuns = Array.AsReadOnly(runs);
        ContentBounds = bounds;
    }

    /// <summary>Initializes the light layout of a text on one line.</summary>
    /// <param name="source">What makes the full layout.</param>
    /// <param name="text">The text.</param>
    /// <param name="pattern">The layout of another text in the same place, whose line is as high.</param>
    /// <param name="line">The line.</param>
    /// <param name="run">Its glyphs.</param>
    internal TextLayout(LineLayouter source, string text, TextLayout pattern, LayoutLine line, PositionedGlyphRun run)
    {
        _common = pattern._common;
        _source = source;
        _text = text;
        Lines = new SingleList<LayoutLine>(line);
        GlyphRuns = new SingleList<PositionedGlyphRun>(run);
        ContentBounds = new RectangleF(line.Bounds.Left, pattern.ContentBounds.Y, line.Bounds.Right - line.Bounds.Left, pattern.ContentBounds.Height);
    }

    /// <summary>Initializes the light layout of a text on several lines.</summary>
    /// <param name="source">What makes the full layout.</param>
    /// <param name="text">The text.</param>
    /// <param name="pattern">The layout of another text in the same place with as many lines, which are as high.</param>
    /// <param name="lines">The lines.</param>
    /// <param name="runs">The glyphs of each line.</param>
    internal TextLayout(LineLayouter source, string text, TextLayout pattern, LayoutLine[] lines, PositionedGlyphRun[] runs)
    {
        _common = pattern._common;
        _source = source;
        _text = text;
        Lines = Array.AsReadOnly(lines);
        GlyphRuns = Array.AsReadOnly(runs);
        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        foreach (LayoutLine line in lines)
        {
            left = Math.Min(left, line.Bounds.Left);
            right = Math.Max(right, line.Bounds.Right);
        }

        ContentBounds = new RectangleF(left, pattern.ContentBounds.Y, right - left, pattern.ContentBounds.Height);
    }

    /// <summary>Gets the columns with lines, in reading order.</summary>
    public IReadOnlyList<LayoutColumn> Columns => _common.Columns;

    /// <summary>Gets the lines in reading order: column by column, and from line to line. Lines that <see cref="Overflow"/> counts as hidden are not in it.</summary>
    public IReadOnlyList<LayoutLine> Lines { get; }

    /// <summary>Gets the glyph runs, line by line from left to right.</summary>
    public IReadOnlyList<PositionedGlyphRun> GlyphRuns { get; }

    /// <summary>Gets the bullets from top to bottom.</summary>
    public IReadOnlyList<PositionedBullet> Bullets => _common.Bullets;

    /// <summary>Gets the inline objects, line by line from left to right.</summary>
    public IReadOnlyList<PositionedInlineObject> InlineObjects => _common.InlineObjects;

    /// <summary>
    /// Gets the box of the text: from the leftmost to the rightmost content, and from the top of the first line to the end of the last one, which
    /// is what anchoring and autofit measure. Text that is too high for its area reaches out of it, also above it.
    /// </summary>
    public RectangleF ContentBounds { get; }

    /// <summary>
    /// Gets the matrix from the frame of the layout to points from the top left corner of the text rectangle of the shape: the insets and the
    /// direction of the text, the rotation of the body and, for upright text, the one that cancels the rotation of the shape. The place of the rectangle in the shape and the transform of the shape come after it.
    /// </summary>
    public Matrix3x2 FrameTransform => _common.FrameTransform;

    /// <summary>Gets whether the text fits its area, and what is hidden or clipped.</summary>
    public OverflowInfo Overflow => HasOverflow ? _common.Overflow : Full.Overflow;

    /// <summary>Gets what the autofit of the body gave, or <see langword="null"/> when it has none.</summary>
    public AutofitResult? Autofit => _common.Autofit;

    /// <summary>Gets what the layout was made from.</summary>
    internal LayoutTrace Trace => IsLight ? Full.Trace : _common.Trace;

    /// <summary>Gets a value indicating whether the layout is a light one, whose text has no decoration.</summary>
    internal bool IsLight => _source is not null;

    /// <summary>Gets a value indicating whether <see cref="Overflow"/> is known without the full layout.</summary>
    internal bool HasOverflow => _source is not { Wraps: false };

    /// <summary>Gets <see cref="OverflowInfo.ExcessHeightPt"/>, which light layouts always know: their line is as high as that of the first text.</summary>
    internal float ExcessHeightPt => _common.Overflow.ExcessHeightPt;

    /// <summary>Gets <see cref="OverflowInfo.HiddenLineCount"/>, which light layouts always know: no line of theirs is hidden.</summary>
    internal int HiddenLineCount => _common.Overflow.HiddenLineCount;

    private LineContent[] Content => IsLight ? Full.Content : _common.Content;

    // The same lines in an area of another height.
    private TextLayout(TextLayout source, SizeF area, OverflowInfo overflow)
    {
        Lines = source.Lines;
        GlyphRuns = source.GlyphRuns;
        ContentBounds = source.ContentBounds;
        _common = source._common with
        {
            Columns = [.. source.Columns.Select(column => column with { Bounds = new RectangleF(column.Bounds.X, column.Bounds.Y, column.Bounds.Width, area.Height) })],
            Overflow = overflow,
            Trace = source.Trace with { Available = area, FirstOverflowParagraph = -1 },
        };
    }

    /// <summary>
    /// Gets the layout of the same text in a rectangle of another height, without breaking its lines again (NFR-TBL-003). This is possible where the text starts at the top and
    /// fits, so that nothing about its lines depends on the height.
    /// </summary>
    /// <param name="input">The input of this layout with the other height.</param>
    /// <returns>The layout, or <see langword="null"/> when the text has to be laid out.</returns>
    internal TextLayout? TryResize(TextLayoutInput input)
    {
        if (GetResizeLimits(input.Box) is not { } limits || !limits.Allow(input.TextRectangle))
        {
            return null;
        }

        var area = TextArea.Get(input.TextRectangle, input.Box);
        return new TextLayout(this, new SizeF((float)area.WidthPt, (float)area.HeightPt), Overflow with { Fits = true, ExcessHeightPt = 0 });
    }

    /// <summary>Gets the rectangles in which the lines of this layout stay where they are, whatever their height, or <see langword="null"/> when there are none.</summary>
    /// <param name="box">The settings of this layout.</param>
    internal ResizeLimits? GetResizeLimits(TextBoxSettings box)
    {
        return !IsLight
            && box is { Anchor: LayoutAnchor.Top, AnchorCenter: false, ColumnCount: <= 1, VerticalType: LayoutVerticalType.Horizontal, Upright: false, RotationDegrees: 0, Autofit.Kind: LayoutAutofitKind.None, VerticalOverflow: LayoutVerticalOverflow.Overflow, HorizontalOverflow: LayoutHorizontalOverflow.Overflow }
            && Overflow is { ExcessWidthPt: 0, HiddenLineCount: 0, ClipRectangle: null }
            ? new ResizeLimits(box, Trace.BlockHeightPt, FrameTransform.M32)
            : null;
    }

    // Threads that ask at the same time compute equal layouts.
    private TextLayout Full
    {
        get
        {
            if (Volatile.Read(ref _full) is { } known)
            {
                return known;
            }

            TextLayout full = _source!.LayoutFully(_text!, isRepeated: true);
            Volatile.Write(ref _full, full);
            return full;
        }
    }

    /// <summary>Gets where the text rectangle starts and ends along the lines, in the frame of the layout, whose origin is the text area.</summary>
    internal (float Start, float End) FrameEdges => _common.FrameEdges;

    /// <summary>Gets the boxes that a range of text covers, for selections and highlights.</summary>
    /// <param name="paragraph">The index of the paragraph.</param>
    /// <param name="start">The offset of the first character in the paragraph of the presentation.</param>
    /// <param name="length">The number of UTF-16 code units.</param>
    /// <returns>One box for each stretch that is seen in one piece, as high as its line.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="length"/> is negative.</exception>
    public IReadOnlyList<RectangleF> GetRangeRectangles(int paragraph, int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var result = new List<RectangleF>();
        long end = (long)start + length;
        for (int i = 0; i < Lines.Count; i++)
        {
            LayoutLine line = Lines[i];
            if (line.ParagraphIndex != paragraph || length == 0)
            {
                continue;
            }

            double left = double.NaN;
            double right = 0;
            foreach (PlacedCluster cluster in Content[i].Aligned.Clusters)
            {
                bool selected = false;
                if (cluster.Index < Content[i].Line.ContentEndCluster)
                {
                    (int from, int count) = Content[i].GetModelRange(cluster.Index);
                    selected = from < end && from + count > start;
                }

                if (selected)
                {
                    // Narrow character spacing can take a cluster back over the ones before it.
                    double edge = cluster.LeftPt + cluster.AdvancePt;
                    right = double.IsNaN(left) ? Math.Max(cluster.LeftPt, edge) : Math.Max(right, Math.Max(cluster.LeftPt, edge));
                    left = double.IsNaN(left) ? Math.Min(cluster.LeftPt, edge) : Math.Min(left, Math.Min(cluster.LeftPt, edge));
                }
                else
                {
                    Flush(line);
                }
            }

            Flush(line);

            void Flush(LayoutLine at)
            {
                if (!double.IsNaN(left))
                {
                    result.Add(new RectangleF((float)left, at.Bounds.Top, (float)(right - left), at.Bounds.Height));
                    left = double.NaN;
                }
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>Gets the places of the characters of a line from left to right, also of spaces, tabs and inline objects.</summary>
    /// <param name="line">The index of the line in <see cref="Lines"/>.</param>
    /// <returns>The places. A hyphen that the layout added has none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> is not the index of a line.</exception>
    public IReadOnlyList<TextClusterBox> GetClusterBoxes(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, Lines.Count);
        LineContent content = Content[line];
        var result = new List<TextClusterBox>(content.Aligned.Clusters.Length);
        foreach (PlacedCluster cluster in content.Aligned.Clusters)
        {
            if (cluster.Index < content.Line.ContentEndCluster)
            {
                (int start, int length) = content.GetModelRange(cluster.Index);
                result.Add(new TextClusterBox(start, length, (float)cluster.LeftPt, (float)(cluster.LeftPt + cluster.AdvancePt)));
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>
    /// Gets the highlights, underlines and strikethroughs, line by line. A renderer draws the highlights of a line before its glyphs and
    /// the others after them (RR-LYT-007).
    /// </summary>
    /// <param name="compatibility">
    /// Whose rules apply where PowerPoint differs from chapter 12: the profile that laid the text out; <see langword="null"/> for
    /// <see cref="LayoutCompatibility.PowerPoint"/>.
    /// </param>
    /// <returns>The outlines.</returns>
    public IReadOnlyList<TextDecoration> GetDecorations(LayoutCompatibility? compatibility = null)
    {
        return IsLight ? [] : DecorationBuilder.Build(Lines, Content, FrameEdges, compatibility ?? LayoutCompatibility.PowerPoint);
    }

    /// <summary>
    /// Gets the item that is the whole text, with the areas of its first line and of the others, when nothing about it is special: plain text from left to right in the face that its
    /// formatting names, whose lines end between words.
    /// </summary>
    internal (LayoutItem Item, LayoutParagraphStyle Style, LineArea Area, LineArea? Following)? GetPlainItem()
    {
        LineContent[] content = Content;
        if (content is not [{ Paragraph: { FontScale: 1, Paragraph: { Items: [{ Kind: LayoutItemKind.Text, Level: 0, Face: not null, Origin: FallbackOrigin.Primary, Orientation: LayoutItemOrientation.Horizontal, SyntheticBold: false, SyntheticItalic: false, UsesSmallCapsFeature: false, SizeScale: 1, Mapped: null } item], Source.Style: var style } paragraph } }, ..])
        {
            return null;
        }

        for (int i = 0; i < content.Length; i++)
        {
            if (!ReferenceEquals(content[i].Paragraph.Paragraph, paragraph)
                || content[i].Line is not { OverhangPt: 0, Hyphen: null, Tabs.Count: 0 } line
                || line.Reason != (i == content.Length - 1 ? LineEndReason.ParagraphEnd : LineEndReason.Opportunity))
            {
                return null;
            }
        }

        return (item, style, content[0].Line.Area, content.Length > 1 ? content[1].Line.Area : null);
    }

    /// <summary>All but the lines and their glyphs.</summary>
    private sealed record CommonParts(
        LineContent[] Content,
        IReadOnlyList<PositionedBullet> Bullets,
        IReadOnlyList<PositionedInlineObject> InlineObjects,
        IReadOnlyList<LayoutColumn> Columns,
        Matrix3x2 FrameTransform,
        OverflowInfo Overflow,
        AutofitResult? Autofit,
        LayoutTrace Trace,
        (float Start, float End) FrameEdges);

    /// <summary>What a line was made of.</summary>
    internal sealed record LineContent(BrokenParagraph Paragraph, BrokenLine Line, AlignedLine Aligned)
    {
        internal (int Start, int Length) GetModelRange(int cluster)
        {
            LayoutCluster value = Paragraph.Clusters[cluster];
            return Paragraph.Paragraph.GetModelRange(value.Start, value.Length);
        }

        internal bool IsRightToLeft(int cluster)
        {
            foreach (VisualSegment segment in Aligned.Segments)
            {
                if (cluster >= segment.FirstCluster && cluster < segment.FirstCluster + segment.ClusterCount)
                {
                    return segment.IsRightToLeft;
                }
            }

            return false;
        }
    }
}
#pragma warning restore PSR003
