// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The reading order and the spaces of a line of tagged text that is drawn in parts, because the ranges of an animation cut it (FR-SCN-408): what
/// <see cref="TextBodyEmitter"/> does for the whole runs of a line.
/// </summary>
internal sealed class TaggedLine
{
    private readonly TextLayout _layout;
    private readonly TextBodyEmitter.TabbedText _tabs;
    private readonly bool _joinsParagraphs;
    private readonly List<PositionedGlyphRun> _runs;
    private readonly List<PositionedInlineObject> _objects;
    private readonly int[]? _ranks;
    private readonly int _firstRank;
    private readonly bool _isRightToLeft;

    /// <summary>Initializes a new instance of the <see cref="TaggedLine"/> class.</summary>
    /// <param name="inputs">The sources of the objects.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="segments">The parts of the line from left to right.</param>
    /// <param name="tabs">The tabs of the text.</param>
    /// <param name="joinsParagraphs">Whether the paragraphs share one element.</param>
    /// <param name="firstRank">The number of runs and objects in the lines before.</param>
    internal TaggedLine(TextLayoutInputBuilder inputs, TextLayout layout, List<TextSegment> segments, TextBodyEmitter.TabbedText tabs, bool joinsParagraphs, int firstRank)
    {
        _layout = layout;
        _tabs = tabs;
        _joinsParagraphs = joinsParagraphs;
        _firstRank = firstRank;
        _runs = [.. segments.SelectMany(static segment => segment.Glyphs)];
        _objects = [.. segments.SelectMany(static segment => segment.Objects)];
        _isRightToLeft = _runs.Exists(static run => run.Run.IsRightToLeft);
        if (Count > 1 && (_objects.Count > 0 || _runs.Exists(static run => run.Run.BidiLevel != 0)))
        {
            _ranks = LineReadingOrder.Rank(
                [.. _runs.Select(static run => (byte)run.Run.BidiLevel), .. _objects.Select(static _ => (byte)0)],
                [.. _runs.Select(static run => run.Start), .. _objects.Select(placed => LineReadingOrder.GetStart(inputs, placed))]);
        }
    }

    /// <summary>Gets the number of runs and objects.</summary>
    internal int Count => _runs.Count + _objects.Count;

    /// <summary>Draws a run of the line in a tag with its place in the reading order, with the space that separates it from what follows.</summary>
    /// <param name="run">The run.</param>
    /// <param name="line">The line.</param>
    internal void Emit(PositionedGlyphRun run, in TextLineFrame line)
    {
        DisplayListBuilder builder = line.Element.Builder;
        using var scope = EmissionScope.Open(builder);
        int index = _runs.FindIndex(other => ReferenceEquals(other, run));
        if (_ranks is not null)
        {
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Span, readingOrder: _firstRank + _ranks[index])));
        }

        bool isLast = !_runs.Exists(other => other.Start >= run.Start + run.Length);
        bool isBeforeTab = _tabs.HasTabAfter(run);
        bool isBeforeWrap = isLast && !_isRightToLeft && TextBodyEmitter.IsBeforeWrap(_layout, run, _joinsParagraphs);
        GlyphRunEmitter.Emit((isBeforeTab && run.Run.BidiLevel == 0) || isBeforeWrap ? run with { Run = TextBodyEmitter.WithSpace(run.Run) } : run, line);
        GlyphRun? space = isBeforeTab && run.Run.BidiLevel != 0 ? TextBodyEmitter.CreateSpace(run, TextBodyEmitter.GetTabEdge(run, index > 0 ? _runs[index - 1] : null))
            : isLast ? TextBodyEmitter.CreateSpace(_layout, _runs, _joinsParagraphs)
            : null;
        if (space is not null)
        {
            builder.DrawGlyphRun(builder.AddGlyphRun(space));
        }
    }

    /// <summary>Gets the place of an object in the reading order, or <see langword="null"/> when the line is read as it is drawn.</summary>
    internal int? OfObject(PositionedInlineObject placed)
    {
        return _firstRank + _ranks?[_runs.Count + _objects.FindIndex(other => ReferenceEquals(other, placed))];
    }
}
