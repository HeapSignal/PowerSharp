// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

public sealed partial class Presentation
{
    private DiagnosticSummary _loadDiagnostics = DiagnosticSummary.Empty;

    /// <summary>
    /// Gets what the load that made this presentation reported: one entry per code with its severity, count and first diagnostic (spec 05 FR-DIA-048). It is
    /// <see cref="DiagnosticSummary.Empty"/> for a presentation that was made by <c>Create</c> without a template. It does not change after the load, except that a slide which <see cref="LoadOptions.DeferSlideParsing"/> deferred adds what its own read reports.
    /// </summary>
    public DiagnosticSummary LoadDiagnostics => _loadDiagnostics;

    /// <summary>Stores the summary of the load; the reader calls it once the model is built. It does not change <see cref="Version"/>.</summary>
    /// <param name="summary">The frozen summary.</param>
    internal void SetLoadDiagnostics(DiagnosticSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        _loadDiagnostics = summary;
    }

    /// <summary>Adds what the read of a deferred slide reported to <see cref="LoadDiagnostics"/>.</summary>
    /// <param name="summary">The summary of the read.</param>
    internal void AddLoadDiagnostics(DiagnosticSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (summary.Entries.Count == 0 && summary.Dropped == 0)
        {
            return;
        }

        var entries = new List<DiagnosticSummaryEntry>(_loadDiagnostics.Entries);
        foreach (DiagnosticSummaryEntry entry in summary.Entries)
        {
            int known = entries.FindIndex(candidate => candidate.Code == entry.Code);
            if (known < 0)
            {
                entries.Add(entry);
            }
            else
            {
                DiagnosticSummaryEntry before = entries[known];
                entries[known] = before with { Count = before.Count + entry.Count, Severity = before.Severity > entry.Severity ? before.Severity : entry.Severity };
            }
        }

        entries.Sort(static (left, right) => string.CompareOrdinal(left.Code.Value, right.Code.Value));
        _loadDiagnostics = new DiagnosticSummary(entries, _loadDiagnostics.Dropped + summary.Dropped);
    }
}
