// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The order in which the parts of a line are read when it is not the order in which they are drawn (FR-SCN-408, spec 24 section 6.17): the glyph runs of a
/// line are drawn from left to right, also where some of them are read from right to left, and its equations after its runs.
/// </summary>
internal sealed class LineReadingOrder
{
    private readonly int _firstRun;
    private readonly int _firstObject;
    private readonly int _runCount;
    private readonly int[] _ranks;

    private LineReadingOrder(int firstRun, int firstObject, int runCount, int[] ranks)
    {
        _firstRun = firstRun;
        _firstObject = firstObject;
        _runCount = runCount;
        _ranks = ranks;
    }

    /// <summary>Finds the order of the line that starts with a run or an object, or <see langword="null"/> when it is read as it is drawn.</summary>
    /// <param name="inputs">The sources of the objects.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="firstRun">The index of the first run that is not drawn yet.</param>
    /// <param name="firstObject">The index of the first object that is not drawn yet.</param>
    internal static LineReadingOrder? Find(TextLayoutInputBuilder inputs, TextLayout layout, int firstRun, int firstObject)
    {
        if (firstRun == layout.GlyphRuns.Count)
        {
            return null;
        }

        int line = layout.GlyphRuns[firstRun].LineIndex;
        bool canDiffer = false;
        int endRun = firstRun;
        for (; endRun < layout.GlyphRuns.Count && layout.GlyphRuns[endRun].LineIndex == line; endRun++)
        {
            canDiffer |= layout.GlyphRuns[endRun].Run.BidiLevel != 0;
        }

        int endObject = firstObject;
        for (; endObject < layout.InlineObjects.Count && layout.InlineObjects[endObject].LineIndex <= line; endObject++)
        {
            canDiffer = true;
        }

        int runCount = endRun - firstRun;
        int count = runCount + endObject - firstObject;
        if (!canDiffer || count < 2)
        {
            return null;
        }

        // The runs of a field, or of a text whose capitals have another length, all have the start of the whole: their levels tell their order. Rule L2 undoes itself.
        byte[] levels = new byte[count];
        int[] starts = new int[count];
        for (int i = 0; i < count; i++)
        {
            bool isRun = i < runCount;
            levels[i] = isRun ? (byte)layout.GlyphRuns[firstRun + i].Run.BidiLevel : (byte)0;
            starts[i] = isRun ? layout.GlyphRuns[firstRun + i].Start : GetStart(inputs, layout.InlineObjects[firstObject + i - runCount]);
        }

        return Rank(levels, starts) is { } ranks ? new LineReadingOrder(firstRun, firstObject, runCount, ranks) : null;
    }

    /// <summary>Gets the place of each part of a line in the reading order, or <see langword="null"/> when that is the order of the parts.</summary>
    /// <param name="levels">The bidirectional levels of the parts, which are in visual order.</param>
    /// <param name="starts">Where the parts start in the text.</param>
    internal static int[]? Rank(byte[] levels, int[] starts)
    {
        int count = levels.Length;
        int[] byLevel = new int[count];
        LineReordering.Reorder(levels, new BidiLineKind[count], 0, byLevel);
        int[] read = [.. byLevel.OrderBy(part => starts[part])];
        int[] ranks = new int[count];
        bool differs = false;
        for (int i = 0; i < count; i++)
        {
            ranks[read[i]] = i;
            differs |= read[i] != i;
        }

        return differs ? ranks : null;
    }

    /// <summary>Gets the reading-order index of a run. The indices of a text rise from line to line.</summary>
    internal int OfRun(int run)
    {
        return _firstRun + _firstObject + _ranks[run - _firstRun];
    }

    /// <summary>Gets the reading-order index of an object.</summary>
    internal int OfObject(int inlineObject)
    {
        return _firstRun + _firstObject + _ranks[_runCount + inlineObject - _firstObject];
    }

    /// <summary>Tells whether a run, which is not the first of the line, is read right after the one that is drawn before it.</summary>
    internal bool IsReadAfterPrevious(int run)
    {
        return _ranks[run - _firstRun] == _ranks[run - _firstRun - 1] + 1;
    }

    /// <summary>Gets where an object starts in its paragraph: where its item does.</summary>
    internal static int GetStart(TextLayoutInputBuilder inputs, PositionedInlineObject placed)
    {
        InlineItem item = inputs.ObjectSources[placed.ObjectId].Item;
        if (item.Paragraph is not { } paragraph)
        {
            return 0;
        }

        int index = 0;
        while (!ReferenceEquals(paragraph.Items[index], item))
        {
            index++;
        }

        return AgentText.GetItemStart(paragraph, index);
    }
}
