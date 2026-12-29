// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>How the <c>General</c> number format shows numbers (spec 16 section 6.13.7, FR-CHM-366).</summary>
public enum GeneralFormatMode
{
    /// <summary>Labels of the data of a chart, its legend and its data table: they follow the rule of a cell. This is the default.</summary>
    Chart = 0,

    /// <summary>A workbook cell of standard width: Excel's 11-character rule.</summary>
    Cell = 1,

    /// <summary>Tick labels of a chart axis: the rule of a cell with 9 characters, of which a minus sign takes one.</summary>
    Axis = 2,
}
