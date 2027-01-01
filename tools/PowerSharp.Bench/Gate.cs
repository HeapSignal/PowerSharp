// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench;

/// <summary>What the pull-request gate decided, and why.</summary>
public sealed record GateOutcome(bool Passed, IReadOnlyList<ComparisonEntry> Entries, string Summary)
{
    /// <summary>Nothing was compared, or a benchmark is missing after the change: the gate has not seen that the change is no slower.</summary>
    public bool IsIncomplete => Entries.Count == 0 || Entries.Any(static entry => entry.Verdict == ComparisonVerdict.Missing);
}

/// <summary>
/// The pull-request quick gate (FR-NFR-070): the candidate is compared with the baseline of the main branch, and a regression fails unless the
/// change carries the label <see cref="AcceptedLabel"/> and its description has a line <c>Perf justification: ...</c>.
/// </summary>
public static class Gate
{
    public const string AcceptedLabel = "perf-accepted";

    public const string JustificationPrefix = "Perf justification:";

    /// <summary>The text after the first line of <paramref name="description"/> that starts with <see cref="JustificationPrefix"/>.</summary>
    public static string? Justification(string? description)
    {
        foreach (string line in (description ?? string.Empty).Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(JustificationPrefix, StringComparison.OrdinalIgnoreCase) && trimmed.Length > JustificationPrefix.Length)
            {
                return trimmed[JustificationPrefix.Length..].Trim();
            }
        }

        return null;
    }

    public static GateOutcome Judge(BenchmarkRun baseline, BenchmarkRun candidate, IEnumerable<string> labels, string? description)
    {
        ArgumentNullException.ThrowIfNull(labels);
        IReadOnlyList<ComparisonEntry> entries = Comparer.Compare(baseline, candidate);
        if (entries.Count == 0)
        {
            return new GateOutcome(false, entries, "there are no results to compare");
        }

        string[] missing = [.. entries.Where(static entry => entry.Verdict == ComparisonVerdict.Missing).Select(static entry => entry.Id)];
        if (missing.Length > 0)
        {
            return new GateOutcome(false, entries, "not measured with the change: " + string.Join(", ", missing));
        }

        int regressions = entries.Count(entry => entry.Verdict == ComparisonVerdict.Regression);
        if (regressions == 0)
        {
            return new GateOutcome(true, entries, "no regression");
        }

        string found = regressions == 1 ? "1 regression" : FormattableString.Invariant($"{regressions} regressions");
        if (!labels.Contains(AcceptedLabel, StringComparer.Ordinal))
        {
            return new GateOutcome(false, entries, found);
        }

        return Justification(description) is { } reason
            ? new GateOutcome(true, entries, found + " accepted: " + reason)
            : new GateOutcome(false, entries, found + $"; the label {AcceptedLabel} needs a line '{JustificationPrefix} ...' in the description");
    }
}
