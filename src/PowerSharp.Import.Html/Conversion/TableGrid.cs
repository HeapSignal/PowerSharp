// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Tables;

namespace PowerSharp.Import.Html;

/// <summary>A cell of a table with its place.</summary>
/// <param name="Node">The <c>td</c> or <c>th</c> element.</param>
/// <param name="RowNode">The <c>tr</c> element.</param>
/// <param name="Row">The first row, from 0.</param>
/// <param name="Column">The first column, from 0.</param>
/// <param name="RowSpan">The number of rows.</param>
/// <param name="ColumnSpan">The number of columns.</param>
internal readonly record struct GridCell(HtmlNode Node, HtmlNode RowNode, int Row, int Column, int RowSpan, int ColumnSpan);

/// <summary>
/// The rows, columns and cells of a table by the table model of WHATWG HTML section 4.9.12, in the order in which a browser shows the rows (FR-IMP-385).
/// </summary>
/// <remarks>Cells never overlap, and a row or a column in which no cell starts does not exist: a browser gives it no size, and a <c>colspan</c> of 1000 would make 1000 of them.</remarks>
internal sealed class TableGrid
{
    // The largest spans of the standard.
    private const int MaxColumnSpan = 1000;
    private const int MaxRowSpan = 65_534;

    private TableGrid(IReadOnlyList<GridCell> cells, int rowCount, HtmlNode?[] columns, IReadOnlyList<HtmlNode> captions)
    {
        Cells = cells;
        RowCount = rowCount;
        Columns = columns;
        Captions = captions;
    }

    /// <summary>Gets the cells by rows and in a row by columns.</summary>
    internal IReadOnlyList<GridCell> Cells { get; }

    /// <summary>Gets the number of rows.</summary>
    internal int RowCount { get; }

    /// <summary>Gets the <c>col</c> element of each column, or <see langword="null"/> for one without.</summary>
    internal IReadOnlyList<HtmlNode?> Columns { get; }

    /// <summary>Gets the captions.</summary>
    internal IReadOnlyList<HtmlNode> Captions { get; }

    /// <summary>Reads a table.</summary>
    /// <param name="table">The <c>table</c> element.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="conversion">The document.</param>
    /// <returns>The grid, or <see langword="null"/> for a table without cells and for one with more cells than a table of a presentation may have.</returns>
    internal static TableGrid? Read(HtmlNode table, InlineFormat format, HtmlConversion conversion)
    {
        var cells = new List<GridCell>();
        var captions = new List<HtmlNode>();
        var columns = new List<HtmlNode?>();
        int rowCount = 0;
        IReadOnlyList<HtmlNode> children = InlineTables.InDisplayOrder(table);
        for (int i = 0; i < children.Count; i++)
        {
            HtmlNode child = children[i];
            if (child.Kind != HtmlNodeKind.Element || !conversion.Contains(child))
            {
                continue;
            }

            if (child.IsElement("caption"))
            {
                captions.Add(child);
            }
            else if (child.IsElement("colgroup"))
            {
                AddColumns(child, columns);
            }
            else if (InlineTables.IsRowGroup(child) && conversion.Cascade.Compute(child, format.Style) is { Display: not DisplayKind.None } style
                && !ReadGroup(child, style, conversion, cells, ref rowCount))
            {
                return null;
            }
        }

        return cells.Count == 0 ? null : Compress(cells, rowCount, columns, captions);
    }

    private static void AddColumns(HtmlNode group, List<HtmlNode?> columns)
    {
        HtmlNode[] own = [.. group.Children.Where(static child => child.IsElement("col"))];
        foreach (HtmlNode column in own.Length > 0 ? own : [group])
        {
            int span = HtmlDimension.ReadSpan(column.GetAttribute("span"), MaxColumnSpan);
            for (int i = 0; i < span && columns.Count < MaxColumnSpan; i++)
            {
                columns.Add(column);
            }
        }
    }

    private static bool ReadGroup(HtmlNode group, ComputedStyle groupStyle, HtmlConversion conversion, List<GridCell> cells, ref int rowCount)
    {
        var rows = new List<(HtmlNode Node, ComputedStyle Style)>();
        IReadOnlyList<HtmlNode> children = group.Children;
        for (int i = 0; i < children.Count; i++)
        {
            HtmlNode row = children[i];
            if (row.IsElement("tr") && conversion.Contains(row) && conversion.Cascade.Compute(row, groupStyle) is { Display: not DisplayKind.None } style)
            {
                rows.Add((row, style));
            }
        }

        // For each column the first row that no cell above reaches.
        var free = new List<int>();
        int end = rowCount + rows.Count;
        foreach ((HtmlNode row, ComputedStyle style) in rows)
        {
            int column = 0;
            IReadOnlyList<HtmlNode> own = row.Children;
            for (int i = 0; i < own.Count; i++)
            {
                HtmlNode cell = own[i];
                if (!InlineTables.IsCell(cell) || !conversion.Contains(cell) || conversion.Cascade.Compute(cell, style).Display == DisplayKind.None)
                {
                    continue;
                }

                while (column < free.Count && free[column] > rowCount)
                {
                    column++;
                }

                int most = HtmlDimension.ReadSpan(cell.GetAttribute("colspan"), MaxColumnSpan);
                int rowSpan = IsZero(cell.GetAttribute("rowspan")) ? end - rowCount : Math.Min(HtmlDimension.ReadSpan(cell.GetAttribute("rowspan"), MaxRowSpan), end - rowCount);
                int first = column;

                // Where the standard lets cells overlap, the second one ends before the first.
                while (column < first + most && (column >= free.Count || free[column] <= rowCount))
                {
                    if (column >= free.Count)
                    {
                        free.Add(0);
                    }

                    free[column++] = rowCount + rowSpan;
                    conversion.Guard.Tick();
                }

                cells.Add(new GridCell(cell, row, rowCount, first, rowSpan, column - first));
                if (cells.Count > TableLimits.Defaults.MaxTableCells || first > MaxColumnSpan * 10)
                {
                    return false;
                }
            }

            rowCount++;
        }

        return true;
    }

    private static bool IsZero(string? span)
    {
        return span is not null && span.AsSpan().Trim(" \t\n\f\r") is { Length: > 0 } text && !text.ContainsAnyExcept('0');
    }

    private static TableGrid? Compress(List<GridCell> cells, int rowCount, List<HtmlNode?> columns, List<HtmlNode> captions)
    {
        int width = 0;
        foreach (GridCell cell in cells)
        {
            width = Math.Max(width, cell.Column + cell.ColumnSpan);
        }

        // For each row or column how many before it have a cell that starts there; the last entry counts all.
        int[] rowsBefore = new int[rowCount + 1];
        int[] columnsBefore = new int[width + 1];
        foreach (GridCell cell in cells)
        {
            rowsBefore[cell.Row + 1] = 1;
            columnsBefore[cell.Column + 1] = 1;
        }

        Accumulate(rowsBefore);
        Accumulate(columnsBefore);
        int newRows = rowsBefore[^1];
        int newColumns = columnsBefore[^1];
        if (TableLimits.Exceeded(newRows, newColumns) is not null)
        {
            return null;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            GridCell cell = cells[i];
            int row = rowsBefore[cell.Row];
            int column = columnsBefore[cell.Column];
            cells[i] = cell with
            {
                Row = row,
                Column = column,
                RowSpan = rowsBefore[cell.Row + cell.RowSpan] - row,
                ColumnSpan = columnsBefore[cell.Column + cell.ColumnSpan] - column,
            };
        }

        var kept = new HtmlNode?[newColumns];
        for (int i = 0; i < Math.Min(columns.Count, width); i++)
        {
            if (columnsBefore[i + 1] > columnsBefore[i])
            {
                kept[columnsBefore[i]] = columns[i];
            }
        }

        return new TableGrid(cells, newRows, kept, captions);
    }

    private static void Accumulate(int[] counts)
    {
        for (int i = 1; i < counts.Length; i++)
        {
            counts[i] += counts[i - 1];
        }
    }
}
