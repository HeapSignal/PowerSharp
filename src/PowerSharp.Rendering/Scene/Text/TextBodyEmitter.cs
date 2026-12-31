// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Lays out and draws the text of a shape (FR-SCN-130, spec 24 section 6.6).</summary>
internal sealed class TextBodyEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
        {
            return;
        }

        if (!InlineMathEmitter.TryDrawFallback(element, body))
        {
            Emit(element, body);
            InlineMathEmitter.FinishText(element, body);
        }
    }

    private static void Emit(ElementContext element, TextBody body)
    {
        PageBuildState page = element.Page;
        var placement = TextBoxPlacement.Of(element);
        TextLayoutInput input = page.TextInputs.Build(body, placement.Size, placement.RotationDegrees);
        var threeD = Text3DApproximator.Of(element, body, out Matrix3x2? projection);
        using var view = EmissionScope.Open(element.Builder);
        if (input.Box.Warp is not null)
        {
            // The glyphs of warped text are bent together, so ranges of it are not told apart: it shows until all of them are hidden.
            if (page.Animation?.IsHidden(element, body) == true || TextWarpEngine.TryEmit(element, body, input, placement, threeD, projection))
            {
                return;
            }
        }
        else
        {
            TextWarpEngine.ReportUnknown(element, body);
        }

        bool isNotes = NotesBodyEmitter.IsNotesBody(element);
        if (isNotes)
        {
            if (NotesContinuation.Create(element, input) is { } flow)
            {
                if (projection is { } fixedView)
                {
                    element.Builder.PushTransform(fixedView);
                }

                Matrix3x2 place = flow.First.FrameTransform * placement.RectangleTransform;
                var shown = new SceneText(element.Ref, body, flow.First, place, TextMetricsBuilder.GetAvailable(input.TextRectangle, input.Box), GetLinks(body, flow.First)) { Lines = new LineRange(0, flow.FirstLines) };
                Emit(element, shown, isStacked: false, clip: null);
                return;
            }

            input = NotesBodyEmitter.CutOverflow(input);
        }

        TextLayoutOptions options = SessionFonts.LayoutOptions(page.Options);
        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, options, page.CancellationToken);
        Matrix3x2 transform = layout.FrameTransform * placement.RectangleTransform;
        if (projection is not null)
        {
            projection = Text3DApproximator.Center(element, projection, Text3DApproximator.GetInk(layout, transform));
            element.Builder.PushTransform(projection!.Value);
        }

        var text = new SceneText(element.Ref, body, layout, transform, TextMetricsBuilder.GetAvailable(input.TextRectangle, input.Box), GetLinks(body, layout)) { ThreeD = threeD, Projection = projection };
        Emit(element, text, IsStacked(input.Box.VerticalType), isNotes ? NotesBodyEmitter.GetClip(element, layout) : layout.Overflow.ClipRectangle);
    }

    /// <summary>Gets the bounds of the text of a shape on the page, or <see langword="null"/> for warped text, which stays near the shape. The layout is that of <see cref="Emit(ElementContext)"/>.</summary>
    internal static RectangleF? GetBounds(ElementContext element)
    {
        PageBuildState page = element.Page;
        var placement = TextBoxPlacement.Of(element);
        TextLayoutInput input = page.TextInputs.Build(element.TextBody!, placement.Size, placement.RotationDegrees);
        if (input.Box.Warp is not null)
        {
            return null;
        }

        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
        RectangleF bounds = PathTransform.Transform(ShapeOutline.OfBox(new SizeF(layout.ContentBounds.Width, layout.ContentBounds.Height)).Boundary, Matrix3x2.CreateTranslation(layout.ContentBounds.X, layout.ContentBounds.Y) * layout.FrameTransform * placement.RectangleTransform).Bounds;
        bounds = Text3DApproximator.Of(element, element.TextBody!, out Matrix3x2? projection)?.Extend(bounds) ?? bounds;
        projection = projection is null ? null : Text3DApproximator.Center(element, projection, Text3DApproximator.GetInk(layout, layout.FrameTransform * placement.RectangleTransform));
        return projection is { } camera ? AffineCameraProjector.Project(bounds, camera) : bounds;
    }

    /// <summary>Draws text that is laid out.</summary>
    /// <param name="element">The shape that shows the text.</param>
    /// <param name="text">The text and its place.</param>
    /// <param name="isStacked">Whether the characters stand one below the other.</param>
    /// <param name="clip">What is shown of the frame of the layout, or <see langword="null"/> for everything.</param>
    internal static void Emit(ElementContext element, SceneText text, bool isStacked, RectangleF? clip)
    {
        element.Page.Texts.Add(text.SeenIn(element));
        using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(element.Builder, PaintRole.Text);
        if (element.Page.Animation is { } animation && animation.GetRanges(element, text.Body) is { Count: > 0 } ranges)
        {
            animation.EmitText(element, text, isStacked, clip, ranges);
            return;
        }

        using BuilderScope scope = element.Builder.Transform(text.Transform);
        using BuilderScope clipping = TextClipEmitter.Push(element.Builder, clip);
        using var flow = TextFlow.Of(element, text);
        EmitLines(element, text, isStacked, flow);
    }

    /// <summary>Tells whether the characters of a text direction stand one below the other.</summary>
    internal static bool IsStacked(LayoutVerticalType vertical)
    {
        return vertical is LayoutVerticalType.WordArtVertical or LayoutVerticalType.WordArtVerticalRtl;
    }

    /// <summary>
    /// Draws the lines in their order. Per line that is: highlights, glyph runs in visual order after the bullet, underlines and strikethroughs, links. A run
    /// is drawn with its outline. With markers of runs or finer ones each of these parts is drawn with all that belongs to it (<see cref="TextUnitEmitter"/>).
    /// </summary>
    private static void EmitLines(ElementContext element, SceneText text, bool isStacked, TextFlow flow)
    {
        TextLayout layout = text.Layout;
        IReadOnlyList<TextDecoration> decorations = layout.GetDecorations();
        var links = TextLinkEmitter.Of(element.Page, text);
        int nextDecoration = 0;
        int nextRun = 0;
        int nextObject = 0;
        int nextBullet = 0;
        TabbedText? tabs = null;
        bool isWhole = text.ThreeD is not null && flow.UnitMarkers is null && !element.IsTextInvisible;
        if (isWhole)
        {
            EmitOutlines(element, text, isStacked);
        }

        for (int line = 0; line < layout.Lines.Count; line++)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            if (text.Lines?.Contains(line) == false)
            {
                Skip(line);
                continue;
            }

            TextLineFrame frame = text.GetFrame(element, line, isStacked);
            frame = isWhole ? frame with { ThreeD = null } : frame;
            flow.Enter(layout.Lines[line].ParagraphIndex);
            if (flow.UnitMarkers is null && IsNext(TextDecorationKind.Highlight, line))
            {
                using EmissionScope highlights = flow.OpenHighlights();
                using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(element.Builder, PaintRole.Fill);
                for (; IsNext(TextDecorationKind.Highlight, line); nextDecoration++)
                {
                    DecorationEmitter.Emit(decorations[nextDecoration], frame);
                }
            }

            for (; nextBullet < layout.Bullets.Count && layout.Bullets[nextBullet].LineIndex == line; nextBullet++)
            {
                EffectiveRunProperties? run = GetRun(layout.Bullets[nextBullet], frame);
                using EmissionScope label = flow.OpenLabel();
                using EmissionScope effects = TextEffectEmitter.Open(run is null ? null : TextEffectEmitter.Get(run), run?.Outline, frame);
                BulletEmitter.Emit(layout.Bullets[nextBullet], frame);
            }

            flow.BeginText();
            if (flow.UnitMarkers is { } markers)
            {
                (int run, int placed, int decoration) = (nextRun, nextObject, nextDecoration);
                for (; nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex <= line; nextRun++)
                {
                }

                for (; nextObject < layout.InlineObjects.Count && layout.InlineObjects[nextObject].LineIndex <= line; nextObject++)
                {
                }

                for (; nextDecoration < decorations.Count && decorations[nextDecoration].LineIndex <= line; nextDecoration++)
                {
                }

                List<TextSegment> segments = markers.Units!.GetSegments(
                    layout, line, layout.GlyphRuns.Take(run..nextRun), layout.InlineObjects.Take(placed..nextObject), decorations.Take(decoration..nextDecoration));
                TextUnitEmitter.Emit(segments, frame, markers, layout.Lines[line].ParagraphIndex, links);
                continue;
            }

            int firstRun = nextRun;
            LineReadingOrder? order = flow.HasElement ? LineReadingOrder.Find(element.Page.TextInputs, layout, firstRun, nextObject) : null;
            while (nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex == line)
            {
                nextRun = EmitRuns(layout, nextRun, frame, flow.IsTagged ? tabs ??= new TabbedText(text.Body) : null, order, flow.JoinsParagraphs);
            }

            if (flow.IsTagged && CreateSpace(layout, firstRun, nextRun, flow.JoinsParagraphs) is { } space)
            {
                element.Builder.DrawGlyphRun(element.Builder.AddGlyphRun(space));
            }

            for (; nextObject < layout.InlineObjects.Count && layout.InlineObjects[nextObject].LineIndex <= line; nextObject++)
            {
                InlineMathEmitter.Emit(layout.InlineObjects[nextObject], frame, order?.OfObject(nextObject));
            }

            for (; IsNext(TextDecorationKind.Underline, line) || IsNext(TextDecorationKind.Strikethrough, line); nextDecoration++)
            {
                TextDecoration decoration = decorations[nextDecoration];
                EffectiveRunProperties run = element.Page.TextInputs.Paints[decoration.StyleKey].Run;
                using EmissionScope effects = TextEffectEmitter.Open(TextEffectEmitter.Get(run), DecorationEmitter.GetOutline(decoration.Kind, run), frame);
                DecorationEmitter.Emit(decorations[nextDecoration], frame);
            }

            links.Emit(line);
        }

        void Skip(int line)
        {
            for (; nextDecoration < decorations.Count && decorations[nextDecoration].LineIndex <= line; nextDecoration++)
            {
            }

            for (; nextBullet < layout.Bullets.Count && layout.Bullets[nextBullet].LineIndex <= line; nextBullet++)
            {
            }

            for (; nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex <= line; nextRun++)
            {
            }

            for (; nextObject < layout.InlineObjects.Count && layout.InlineObjects[nextObject].LineIndex <= line; nextObject++)
            {
            }
        }

        bool IsNext(TextDecorationKind kind, int line)
        {
            return nextDecoration < decorations.Count && decorations[nextDecoration].LineIndex == line && decorations[nextDecoration].Kind == kind;
        }
    }

    /// <summary>Draws the outlines of text in 3D, which are no part of the structure: the glyph runs above them are.</summary>
    private static void EmitOutlines(ElementContext element, SceneText text, bool isStacked)
    {
        using var artifact = EmissionScope.Open(element.Builder);
        if (element.Structure == ElementStructure.Blocks)
        {
            element.Builder.BeginArtifact(ArtifactKind.Layout);
        }

        var frames = new TextLineFrame[text.Layout.Lines.Count];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = text.GetFrame(element, i, isStacked);
        }

        text.ThreeD!.Draw(TextWarpEngine.GetPieces(text.Layout, element.Page.TextInputs.Paints, units: null), piece => frames[piece.Line], TextElementMarkers.Of(text.Body, element.Page.Options));
    }

    /// <summary>Draws the runs of a line from an index on that have the same effects, which are one layer, and gets the index behind them.</summary>
    private static int EmitRuns(TextLayout layout, int start, in TextLineFrame line, TabbedText? tagged, LineReadingOrder? order, bool joinsParagraphs)
    {
        DisplayListBuilder builder = line.Element.Builder;
        RunEffectGroup group = RunEffectGrouper.GetGroup(layout.GlyphRuns, start, line.Element.Page.TextInputs.Paints);
        using EmissionScope layer = TextEffectEmitter.Open(group.Effects, group.WidestOutline, line);
        int depth = builder.ScopeDepth;
        for (int i = start; i < group.End; i++)
        {
            if (order is not null && (i == start || !order.IsReadAfterPrevious(i)))
            {
                builder.CloseScopesTo(depth);
                builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Span, readingOrder: order.OfRun(i))));
            }

            PositionedGlyphRun run = layout.GlyphRuns[i];
            bool isBeforeTab = tagged?.HasTabAfter(run) == true;
            GlyphRunEmitter.Emit((isBeforeTab && run.Run.BidiLevel == 0) || (tagged is not null && IsBeforeWrap(layout, i, joinsParagraphs)) ? run with { Run = WithSpace(run.Run) } : run, line);
            if (isBeforeTab && run.Run.BidiLevel != 0 && CreateSpace(run, GetTabEdge(layout, i)) is { } space)
            {
                builder.DrawGlyphRun(builder.AddGlyphRun(space));
            }
        }

        builder.CloseScopesTo(depth);

        return group.End;
    }

    // Whether white space or a line break follows the run and then another line of the paragraph. A line with right-to-left text gets a space of its own instead:
    // readers order the replacement text of a run like glyphs, so it would stand at the wrong side of the word.
    private static bool IsBeforeWrap(TextLayout layout, int index, bool joinsParagraphs)
    {
        PositionedGlyphRun run = layout.GlyphRuns[index];
        if (!IsBeforeWrap(layout, run, joinsParagraphs))
        {
            return false;
        }

        // The runs of a line are in visual order.
        int first = index;
        while (first > 0 && layout.GlyphRuns[first - 1].LineIndex == run.LineIndex)
        {
            first--;
        }

        for (int i = first; i < layout.GlyphRuns.Count && layout.GlyphRuns[i].LineIndex == run.LineIndex; i++)
        {
            if (layout.GlyphRuns[i].Start >= run.Start + run.Length || layout.GlyphRuns[i].Run.IsRightToLeft)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether more text follows the end of the line of a run, whose words must not run into those of the next line.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="run">The run.</param>
    /// <param name="joinsParagraphs">Whether the next paragraph belongs to the same element.</param>
    internal static bool IsBeforeWrap(TextLayout layout, PositionedGlyphRun run, bool joinsParagraphs)
    {
        LayoutLine line = layout.Lines[run.LineIndex];
        return line.EndReason != LineEndReason.ParagraphEnd ? run.Start + run.Length < line.Start + line.Length
            : joinsParagraphs && layout.GlyphRuns[^1].LineIndex > run.LineIndex;
    }

    // Makes the space at the end of a line with right-to-left text, beyond its last word. It is drawn without a paint, as invisible text.
    private static GlyphRun? CreateSpace(TextLayout layout, int first, int end, bool joinsParagraphs)
    {
        for (int i = first; i < end; i++)
        {
            if (layout.GlyphRuns[i].Run.IsRightToLeft)
            {
                return CreateSpace(layout, [.. layout.GlyphRuns.Skip(first).Take(end - first)], joinsParagraphs);
            }
        }

        return null;
    }

    /// <summary>Makes the space at the end of a line with right-to-left text, or gets <see langword="null"/> when it needs none.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="line">The runs of the line, or parts of them.</param>
    /// <param name="joinsParagraphs">Whether the next paragraph belongs to the same element.</param>
    internal static GlyphRun? CreateSpace(TextLayout layout, IReadOnlyList<PositionedGlyphRun> line, bool joinsParagraphs)
    {
        PositionedGlyphRun? last = null;
        bool isRightToLeft = false;
        bool isLeft = true;
        foreach (PositionedGlyphRun next in line)
        {
            isRightToLeft |= next.Run.IsRightToLeft;
            isLeft &= next.Run.BidiLevel != 0;
            last = last is null || next.Start > last.Start ? next : last;
        }

        if (!isRightToLeft || last is null || !IsBeforeWrap(layout, last, joinsParagraphs))
        {
            return null;
        }

        // In a left-to-right paragraph some text has level 0, unless the whole line is right-to-left.
        RectangleF bounds = layout.Lines[last.LineIndex].Bounds;
        return CreateSpace(last, (isLeft ? bounds.Left : bounds.Right, isLeft));
    }

    // The side of a run in a line with right-to-left text at which the tab behind it is: that of the text that follows it.
    private static (float X, bool IsLeft) GetTabEdge(TextLayout layout, int index)
    {
        PositionedGlyphRun run = layout.GlyphRuns[index];
        return GetTabEdge(run, index > 0 && layout.GlyphRuns[index - 1] is { } before && before.LineIndex == run.LineIndex ? before : null);
    }

    internal static (float X, bool IsLeft) GetTabEdge(PositionedGlyphRun run, PositionedGlyphRun? before)
    {
        bool isLeft = before is not null && before.Start > run.Start;
        float right = run.Run.Origin.X;
        foreach (float advance in run.Run.Positions.Advances)
        {
            right += advance;
        }

        return (isLeft ? run.Run.Origin.X : right, isLeft);
    }

    /// <summary>Makes a space beside a place of a line.</summary>
    internal static GlyphRun? CreateSpace(PositionedGlyphRun beside, (float X, bool IsLeft) edge)
    {
        GlyphRun run = beside.Run;
        if (beside.IsUpright || run.Orientation != GlyphOrientation.Horizontal || run.Face is not FontFace face || !face.TryGetGlyph(' ', out ushort glyph))
        {
            return null;
        }

        float advance = face.GetAdvance(glyph, vertical: false) * run.EmSize / face.UnitsPerEm;
        var origin = new PointF(edge.IsLeft ? edge.X - advance : edge.X, run.Origin.Y);
        return GlyphRun.Create(
            run.Face, run.EmSize, [glyph], GlyphPositions.FromAdvances([advance]), origin, run.Orientation, bidiLevel: 0, run.Language, " ", [new GlyphCluster(0, 1)]);
    }

    /// <summary>
    /// Adds a space to the text of a run: the words of a tagged file must have white space between them, also where a line ends (ISO 32000-2 section 14.8.2.6.2).
    /// It has no glyph.
    /// </summary>
    internal static GlyphRun WithSpace(GlyphRun run)
    {
        return GlyphRun.Create(
            run.Face, run.EmSize, run.GlyphIds, run.Positions, run.Origin, run.Orientation, run.BidiLevel, run.Language, run.SourceText + " ", run.Clusters, run.GlyphForms, run.SyntheticStyle);
    }

    internal static EffectiveRunProperties? GetRun(PositionedBullet bullet, in TextLineFrame line)
    {
        return bullet.GlyphRuns.Count > 0 ? line.Element.Page.TextInputs.Paints[bullet.GlyphRuns[0].Style.StyleKey].Run : null;
    }

    internal static List<TextLinkArea> GetLinks(TextBody body, TextLayout layout)
    {
        var links = new List<TextLinkArea>();
        int start = 0;
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            foreach (HyperlinkRange range in body.Paragraphs[i].GetHyperlinkRanges())
            {
                if (range.Click is { } click)
                {
                    IReadOnlyList<RectangleF> rectangles = layout.GetRangeRectangles(i, range.Range.Start - start, range.Range.Length);
                    if (rectangles.Count > 0)
                    {
                        links.Add(new TextLinkArea(click, i, range.Range.Start - start, range.Range.Length, rectangles));
                    }
                }
            }

            // Ranges count from the start of the body, where a line feed joins the paragraphs.
            start++;
            IReadOnlyList<InlineItem> items = body.Paragraphs[i].Items;
            for (int j = 0; j < items.Count; j++)
            {
                start += items[j].AgentLength;
            }
        }

        return links;
    }

    /// <summary>Finds the tabs of a text. A tab has no glyph, so the words on both sides of it would be one word for readers that follow the structure.</summary>
    internal sealed class TabbedText(TextBody body)
    {
        private int _paragraph = -1;
        private string? _text;

        /// <summary>Tells whether a tab follows a run in the text.</summary>
        internal bool HasTabAfter(PositionedGlyphRun run)
        {
            if (run.ParagraphIndex != _paragraph)
            {
                _paragraph = run.ParagraphIndex;
                Paragraph paragraph = body.Paragraphs[_paragraph];
                _text = paragraph.Items.Any(static item => item is Run { Text: { } text } && text.Contains('\t', StringComparison.Ordinal)) ? AgentText.GetText(paragraph) : null;
            }

            int end = run.Start + run.Length;
            return end < _text?.Length && _text[end] == '\t';
        }
    }
}
