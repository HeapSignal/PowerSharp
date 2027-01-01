// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf;

/// <summary>A <c>table:table-column</c> of the ODF file.</summary>
/// <param name="StyleName">The style of the column, or <see langword="null"/>.</param>
/// <param name="CellStyleName">The style of the cells that name none, or <see langword="null"/>.</param>
/// <param name="Count">The number of columns that the element stands for.</param>
internal sealed record OdfSourceColumn(string? StyleName, string? CellStyleName, int Count);

/// <summary>A cell of the ODF file, covered or not.</summary>
/// <param name="StyleName">The style that the element names, or <see langword="null"/> when its style is that of the row or the column.</param>
/// <param name="Count">The number of cells that the element stands for.</param>
internal sealed record OdfSourceCell(string? StyleName, int Count);

/// <summary>A <c>table:table-row</c> of the ODF file.</summary>
/// <param name="StyleName">The style of the row, or <see langword="null"/>.</param>
/// <param name="CellStyleName">The style of the cells that name none, or <see langword="null"/>.</param>
/// <param name="Count">The number of rows that the element stands for.</param>
/// <param name="Cells">The cells.</param>
internal sealed record OdfSourceRow(string? StyleName, string? CellStyleName, int Count, IReadOnlyList<OdfSourceCell> Cells);

/// <summary>
/// How the ODF file said the look and the size of a table (FR-ODP-371). The model has the look of each cell and the sizes that the frame gives the rows; which of it came from a table template, from the default
/// cell style of a row or a column, and which size the file stated, is only here. It is used while nothing in the table has changed.
/// </summary>
/// <param name="StyleName">The style of the table, or <see langword="null"/>.</param>
/// <param name="TemplateName">The table template, or <see langword="null"/>.</param>
/// <param name="Columns">The columns.</param>
/// <param name="Rows">The rows.</param>
/// <param name="Width">The width of the frame, or <see langword="null"/>.</param>
/// <param name="Height">The height of the frame, or <see langword="null"/>.</param>
internal sealed record OdfSourceTable(
    string? StyleName, string? TemplateName, IReadOnlyList<OdfSourceColumn> Columns, IReadOnlyList<OdfSourceRow> Rows, Length? Width, Length? Height)
{
    /// <summary>Gets a value indicating whether the table has a name of its own, beside that of its frame.</summary>
    internal bool HasName { get; init; } = true;
}
