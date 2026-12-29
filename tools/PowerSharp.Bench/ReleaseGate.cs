// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Bench;

/// <summary>A budget that a release may miss, by decision of the owner (docs/perf/exceptions.md).</summary>
/// <param name="Id">The requirement.</param>
/// <param name="Reason">Why, for the release notes.</param>
/// <param name="ApprovedBy">Who approved it.</param>
/// <param name="Until">The last day on which it counts.</param>
public sealed record BudgetWaiver(string Id, string Reason, string ApprovedBy, DateOnly Until);

/// <summary>What the gate decided, and the text for the job summary and the release notes.</summary>
public sealed record ReleaseGateOutcome(bool Passed, IReadOnlyList<string> Problems, string Notes);

/// <summary>
/// The release gate (FR-NFR-072, T35.09.04): every budget of spec 35 section 9 is met on R1 for the commit of the release, or the owner approved an exception, which the
/// release notes then list. Results of another computer or another commit prove nothing and are refused.
/// </summary>
public static partial class ReleaseGate
{
    /// <summary>The computer whose times count.</summary>
    public const string Machine = "R1";

    /// <summary>The path of the exceptions below the root of the repository.</summary>
    public const string ExceptionsPath = "docs/perf/exceptions.md";

    /// <summary>Reads the table of docs/perf/exceptions.md: budget, reason, approved by, until.</summary>
    /// <exception cref="FormatException">A row has no reason, no approval or no date.</exception>
    public static IReadOnlyList<BudgetWaiver> ReadExceptions(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        List<BudgetWaiver> exceptions = [];
        foreach (string line in markdown.Split('\n').Where(static line => Row().IsMatch(line)))
        {
            string[] cells = [.. line.Trim().Trim('|').Split('|').Select(static cell => cell.Trim())];
            if (cells.Length != 4 || cells[1].Length == 0 || cells[2].Length == 0 || cells[2].StartsWith("pending", StringComparison.OrdinalIgnoreCase)
                || !DateOnly.TryParseExact(cells[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly until))
            {
                throw new FormatException($"the exception of {cells[0]} needs a reason, a name that approved it and a date such as 2027-03-31");
            }

            exceptions.Add(new BudgetWaiver(cells[0], cells[1], cells[2], until));
        }

        return exceptions;
    }

    /// <param name="budgets">The budgets as numbers.</param>
    /// <param name="required">The IDs of the budgets of the specification (<see cref="BudgetCoverageCheck.BudgetIds"/>).</param>
    /// <param name="results">The results, of one or more files.</param>
    /// <param name="exceptions">The approved exceptions.</param>
    /// <param name="commit">The commit of the release.</param>
    /// <param name="today">The day of the release.</param>
    public static ReleaseGateOutcome Judge(PerfBudgets budgets, IReadOnlyList<string> required, IReadOnlyList<BenchmarkResult> results, IReadOnlyList<BudgetWaiver> exceptions, string commit, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(required);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(exceptions);
        ArgumentException.ThrowIfNullOrWhiteSpace(commit);
        List<string> problems = [];
        foreach (string machine in results.Select(static result => result.Environment.Machine).Where(static machine => machine != Machine).Distinct(StringComparer.Ordinal))
        {
            problems.Add($"there are results of the computer '{machine}'; only those of {Machine} count");
        }

        foreach (string other in results.Select(static result => result.CommitSha).Where(sha => sha != commit).Distinct(StringComparer.Ordinal))
        {
            problems.Add($"there are results of commit '{other}' and not of the release, {commit}");
        }

        HashSet<string> known = [.. budgets.Budgets.Select(static budget => budget.Id)];
        problems.AddRange(required.Where(id => !known.Contains(id)).Select(static id => $"{id} is not in {PerfBudgets.DefaultPath}"));

        List<string> accepted = [];
        foreach (BudgetOutcome outcome in BudgetJudge.Judge(budgets, results).Where(static outcome => outcome.State == BudgetState.Unmet))
        {
            string figures = string.Join("; ", outcome.Limits.Zip(outcome.Measured, static (limit, value) => $"{limit}: {value}"));
            if (exceptions.FirstOrDefault(exception => exception.Id == outcome.Id && exception.Until >= today) is { } exception)
            {
                accepted.Add($"- {outcome.Id}: {figures}. Accepted by {exception.ApprovedBy}: {exception.Reason}");
            }
            else
            {
                problems.Add($"{outcome.Id} is not met: {figures}");
            }
        }

        StringBuilder notes = new("## Performance budgets\n\n");
        if (problems.Count > 0)
        {
            notes.Append("The performance gate did not pass:\n\n").AppendJoin('\n', problems.Select(static problem => "- " + problem)).Append('\n');
        }
        else if (accepted.Count == 0)
        {
            notes.Append("Every budget of spec 35 is met.\n");
        }

        if (accepted.Count > 0)
        {
            notes.Append(problems.Count > 0 ? "\n" : string.Empty).Append("Budgets that this release does not meet:\n\n").AppendJoin('\n', accepted).Append('\n');
        }

        return new ReleaseGateOutcome(problems.Count == 0, problems, notes.ToString());
    }

    [GeneratedRegex(@"^\|\s*NFR-[A-Z]+-\d+\s*\|")]
    private static partial Regex Row();
}
