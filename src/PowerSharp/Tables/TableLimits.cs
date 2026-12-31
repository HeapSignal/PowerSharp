// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Tables;

/// <summary>The limits of the size of a table (spec 13 section 8, FR-TBL-300): those of the load of the presentation, or the defaults of <see cref="ResourceLimits"/>.</summary>
internal static class TableLimits
{
    internal static ResourceLimits Defaults { get; } = new();

    /// <summary>Gets the name of the first limit that a grid of this size exceeds, with its value, or <see langword="null"/>; no rows or columns count as one.</summary>
    internal static (LimitId Id, long Limit)? Exceeded(long rows, long columns, ResourceLimits? limits = null)
    {
        limits ??= Defaults;
        if (rows > limits.MaxTableRows)
        {
            return (LimitIds.MaxTableRows, limits.MaxTableRows);
        }

        if (columns > limits.MaxTableColumns)
        {
            return (LimitIds.MaxTableColumns, limits.MaxTableColumns);
        }

        return (Int128)Math.Max(rows, 1) * Math.Max(columns, 1) > limits.MaxTableCells ? (LimitIds.MaxTableCells, limits.MaxTableCells) : null;
    }

    /// <summary>Refuses a table of more rows, columns or cells than the limits allow, as the reader refuses one in a file.</summary>
    internal static void Require(Presentation? presentation, long rows, long columns)
    {
        ResourceLimits limits = presentation?.Slides.Limits ?? Defaults;
        if (Exceeded(rows, columns, limits) is null)
        {
            return;
        }

        using var budget = new ResourceBudget(limits, presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        _ = budget.Check(LimitIds.MaxTableRows, rows);
        _ = budget.Check(LimitIds.MaxTableColumns, columns);
        _ = budget.Check(LimitIds.MaxTableCells, (long)Int128.Min((Int128)Math.Max(rows, 1) * Math.Max(columns, 1), long.MaxValue));
    }
}

public sealed partial class Table
{
    // The limits for the edits, as the reader applies them to a file.
    internal void CheckTableSize(long rows, long columns)
    {
        TableLimits.Require(Presentation, rows, columns);
    }
}
