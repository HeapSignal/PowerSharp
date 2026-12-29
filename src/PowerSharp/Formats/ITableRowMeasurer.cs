// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Tables;

namespace PowerSharp.Formats;

/// <summary>What the writer of the PPT format needs from a table layout service; the one of the rendering package has it.</summary>
internal interface ITableRowMeasurer
{
    /// <summary>Gets the heights of the rows with the growth that their content causes; the model does not change.</summary>
    IReadOnlyList<Length> MeasureRows(Table table, CancellationToken cancellationToken);
}
