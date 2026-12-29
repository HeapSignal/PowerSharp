// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tables;

/// <summary>
/// Lays out tables as PowerPoint 16.0 does (spec 13 section 6.9): the columns have the widths of the grid whatever the width of the frame, and rows grow
/// until their text fits.
/// </summary>
public static class TableLayoutEngine
{
    // The room that PowerPoint leaves for text between the margins of every column of a cell, and between those above and below vertical text: 2 points.
    private const long MinTextExtent = 2 * 12700;

    /// <summary>Lays out a table. The model does not change.</summary>
    /// <param name="table">The table.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static TableLayout Layout(Table table, TableLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        options ??= TableLayoutOptions.Default;
        if (HasOtherFrameWidth(table))
        {
            string? element = ElementRef.TryOf(table, out ElementRef? reference) ? reference.ToString() : null;
            options.Diagnostics.CreateReporter().Report(DiagnosticDescriptors.FrameWidthDiffersFromSum, elementRef: element);
        }

        return Measure(table, CellTextMeasurer.Create(SharedFonts.For(table.Presentation, options.Fonts), cancellationToken: cancellationToken), cancellationToken);
    }

    /// <summary>Tells whether the frame has another width than the grid, by more than 0.01 points (PS1304).</summary>
    internal static bool HasOtherFrameWidth(Table table)
    {
        long width = 0;
        foreach (TableColumn column in table.Columns)
        {
            width += column.Width.Emu;
        }

        return table.Transform?.Extent is { } extent && Math.Abs(extent.Width.Emu - width) > RowHeightSolver.Tolerance;
    }

    /// <summary>
    /// Lays out a table without keeping the texts of its cells. Of each text only its box remains, so that the layouts of large tables do not outlive their cell: they are what the time of
    /// the garbage collector goes to (NFR-TBL-003).
    /// </summary>
    internal static TableLayout Measure(Table table, CellTextMeasurer measurer, CancellationToken cancellationToken)
    {
        return LayOut(table, measurer, texts: null, cancellationToken);
    }

    /// <summary>Lays out a table and keeps the texts of its cells.</summary>
    internal static TableContentLayout Build(Table table, CellTextMeasurer measurer, CancellationToken cancellationToken)
    {
        var texts = new List<CellText?>();
        TableLayout layout = LayOut(table, measurer, texts, cancellationToken);
        return new TableContentLayout(layout, texts!);
    }

    private static TableLayout LayOut(Table table, CellTextMeasurer measurer, List<CellText?>? texts, CancellationToken cancellationToken)
    {
        List<PlacedCell> cells = FindCells(table, cancellationToken);
        long[] widths = GetColumnWidths(table, cells);
        long[] heights = new long[table.Rows.Count];
        for (int i = 0; i < heights.Length; i++)
        {
            heights[i] = table.Rows[i].Height.Emu;
        }

        // Only text with horizontal lines can make a row higher. Its width is known, so it is laid out first, in the declared height.
        var extents = new CellExtent?[cells.Count];
        var needs = new TrackNeed[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PlacedCell cell = cells[i];
            long needed = MinTextExtent;
            CellText? text = null;
            if (cell.Box.VerticalType == LayoutVerticalType.Horizontal)
            {
                text = measurer.Measure(cell.Cell, cell.Box, new SizeF(Points(Sum(widths, cell.Area.Column, cell.Area.ColumnSpan)), Points(Sum(heights, cell.Area.Row, cell.Area.RowSpan))));
                extents[i] = CellExtent.Of(text);
                needed = Length.FromPoints(text.BlockHeight).Emu;
            }

            texts?.Add(text);
            needs[i] = new TrackNeed(cell.Area.Row, cell.Area.RowSpan, needed + cell.MarginHeight);
        }

        long[] declared = heights;
        heights = RowHeightSolver.SolveRows(declared, needs);
        Length[] rowOffsets = GetOffsets(heights);
        Length[] columnOffsets = GetOffsets(widths);
        long width = Sum(widths, 0, widths.Length);
        if (table.Options.RightToLeft)
        {
            for (int i = 0; i < columnOffsets.Length; i++)
            {
                columnOffsets[i] = new Length(width - columnOffsets[i].Emu - widths[i]);
            }
        }

        var layouts = new CellLayout[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PlacedCell cell = cells[i];
            TableRange area = cell.Area;
            long height = Sum(heights, area.Row, area.RowSpan);
            var bounds = new Rect2D(
                columnOffsets[table.Options.RightToLeft ? area.LastColumn : area.Column],
                rowOffsets[area.Row],
                new Length(Sum(widths, area.Column, area.ColumnSpan)),
                new Length(height));
            var rectangle = new SizeF(Points(bounds.Width.Emu), Points(height));
            CellExtent extent;
            if (extents[i] is { } known && height == Sum(declared, area.Row, area.RowSpan))
            {
                extent = known;
            }
            else if (texts is null && extents[i] is { Limits: { } limits } same && limits.Allow(rectangle))
            {
                extent = same with { Fits = true };
            }
            else
            {
                // The formatting depends only on the width, so that a cell that was measured gives the same text again.
                CellText text = texts?[i] is { } first ? measurer.Resize(first, rectangle.Height) : measurer.Measure(cell.Cell, cell.Box, rectangle);
                if (texts is not null)
                {
                    texts[i] = text;
                }

                extent = CellExtent.Of(text);
            }

            RectangleF lines = extent.Bounds;
            layouts[i] = new CellLayout(
                area.Row,
                area.Column,
                area.RowSpan,
                area.ColumnSpan,
                bounds,
                new Rect2D(bounds.X + Length.FromPoints(lines.X), bounds.Y + Length.FromPoints(lines.Y), Length.FromPoints(lines.Width), Length.FromPoints(lines.Height)),
                new Length(needs[i].Required),
                !extent.Fits);
        }

        return new TableLayout(columnOffsets, rowOffsets, ToLengths(widths), ToLengths(heights), new Size2D(new Length(width), new Length(Sum(heights, 0, heights.Length))), layouts);
    }

    /// <summary>Finds the cells that are shown: the origins of merged areas and the cells outside of them.</summary>
    internal static List<PlacedCell> FindCells(Table table, CancellationToken cancellationToken)
    {
        var cells = new List<PlacedCell>();
        for (int row = 0; row < table.Rows.Count; row++)
        {
            for (int column = 0; column < table.Columns.Count; column++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TableRange area = table.GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
                if (area.Row != row || area.Column != column)
                {
                    continue;
                }

                TableCell cell = table[row, column];
                EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
                cells.Add(new PlacedCell(
                    cell,
                    area,
                    CellBox.Of(format),
                    format.MarginLeft.Value.Emu + format.MarginRight.Value.Emu,
                    format.MarginTop.Value.Emu + format.MarginBottom.Value.Emu));
            }
        }

        return cells;
    }

    private static long[] GetColumnWidths(Table table, List<PlacedCell> cells)
    {
        long[] widths = new long[table.Columns.Count];
        for (int i = 0; i < widths.Length; i++)
        {
            widths[i] = table.Columns[i].Width.Emu;
        }

        return RowHeightSolver.SolveColumns(
            widths,
            cells.ConvertAll(static cell => new TrackNeed(cell.Area.Column, cell.Area.ColumnSpan, cell.MarginWidth + (cell.Area.ColumnSpan * MinTextExtent))));
    }

    private static Length[] GetOffsets(long[] sizes)
    {
        var offsets = new Length[sizes.Length];
        long offset = 0;
        for (int i = 0; i < sizes.Length; i++)
        {
            offsets[i] = new Length(offset);
            offset += sizes[i];
        }

        return offsets;
    }

    private static Length[] ToLengths(long[] sizes)
    {
        return Array.ConvertAll(sizes, static size => new Length(size));
    }

    private static long Sum(long[] sizes, int first, int count)
    {
        long sum = 0;
        for (int i = first; i < first + count; i++)
        {
            sum += sizes[i];
        }

        return sum;
    }

    private static float Points(long emu)
    {
        return (float)new Length(emu).ToPoints();
    }
}

/// <summary>What the layout of a table takes from the text of a cell.</summary>
/// <param name="Bounds">The box of the lines.</param>
/// <param name="Fits">Whether the text fits into the cell.</param>
/// <param name="Limits">In which heights the lines stay where they are, or <see langword="null"/> when they have to be laid out again.</param>
internal readonly record struct CellExtent(RectangleF Bounds, bool Fits, ResizeLimits? Limits)
{
    internal static CellExtent Of(CellText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new CellExtent(text.GetBounds(), text.Layout.Overflow.Fits, text.Layout.GetResizeLimits(text.Input.Box));
    }
}

/// <summary>A cell or merged area that is shown.</summary>
/// <param name="Cell">The cell, for an area its origin.</param>
/// <param name="Area">The place in the grid.</param>
/// <param name="Box">The settings of its text box.</param>
/// <param name="MarginWidth">The left and the right margin together, in EMU.</param>
/// <param name="MarginHeight">The top and the bottom margin together, in EMU.</param>
internal readonly record struct PlacedCell(TableCell Cell, TableRange Area, CellBox Box, long MarginWidth, long MarginHeight);

/// <summary>A layout with the texts of its cells.</summary>
/// <param name="Layout">The layout.</param>
/// <param name="Texts">The text of every entry of <see cref="TableLayout.Cells"/>.</param>
internal sealed record TableContentLayout(TableLayout Layout, IReadOnlyList<CellText> Texts);
