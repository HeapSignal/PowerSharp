// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Release;

/// <summary>
/// The owner decisions without which nothing may be published (T00.05.01, FR-GEN-006): the license is <c>decided</c> and the legal review is
/// <c>approved</c>. "Decided" is not enough for the review: docs/decisions.md keeps <c>approved</c> for reviews.
/// </summary>
internal static partial class ReleaseDecisions
{
    private static readonly (string Id, string Subject, string Status)[] s_required =
    [
        ("D-001", "license", "decided"),
        ("D-011", "legal review of licenses, patents and the origin of the code", "approved"),
    ];

    /// <summary>One line for each decision that forbids a publication; none when it is allowed.</summary>
    /// <param name="markdown">The text of docs/decisions.md.</param>
    public static IReadOnlyList<string> Blockers(string markdown)
    {
        List<string> blockers = [];
        foreach ((string id, string subject, string required) in s_required)
        {
            string[] rows = [.. markdown.Split('\n').Where(line => Row().Match(line) is { Success: true } match && match.Groups[1].Value == id)];
            if (rows is not [var row])
            {
                blockers.Add($"{id} ({subject}) has {(rows.Length == 0 ? "no row" : "more than one row")} in docs/decisions.md");
                continue;
            }

            string[] cells = row.Split('|');
            string status = cells.Length > 5 ? cells[5].Trim() : string.Empty;
            string word = Word().Match(status).Value;
            if (word != required)
            {
                blockers.Add($"{id} ({subject}) is '{(word.Length == 0 ? "without a status" : word)}' in docs/decisions.md and has to be '{required}'");
            }
        }

        return blockers;
    }

    [GeneratedRegex(@"^\|\s*(D-[0-9]{3})\s*\|")]
    private static partial Regex Row();

    // "decided: MIT (...)" is decided; "undecided" or "decided later" would not be the word alone.
    [GeneratedRegex(@"^[a-z-]+(?=$|\s*[:(])")]
    private static partial Regex Word();
}
