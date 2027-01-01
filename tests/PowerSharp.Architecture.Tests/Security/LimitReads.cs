// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>Finds the limits of <c>ResourceLimits</c> that a source text reads, by its text: a limit that nothing reads can be set and does nothing.</summary>
internal static partial class LimitReads
{
    // The characters before a member that tell whose member it is.
    private const int Window = 160;

    /// <summary>Gets the names of the limits that a source text reads.</summary>
    /// <param name="code">The text of a C# file, masked by <see cref="CodeMasker"/>.</param>
    /// <param name="limits">The names of the limits to look for.</param>
    /// <returns>
    /// The names after a dot that are not those of a preset or of the type itself (<c>ResourceLimits.Server.MaxGroupDepth</c> reads a default, not what the caller set), nor the identifier of a limit that is only
    /// named in an error (<c>ThrowLimitExceeded(LimitIds.MaxGroupDepth, …)</c>).
    /// </returns>
    public static IEnumerable<string> Find(string code, IReadOnlySet<string> limits)
    {
        foreach (Match match in Member().Matches(code))
        {
            if (!limits.Contains(match.Groups["name"].Value))
            {
                continue;
            }

            string before = code[Math.Max(0, match.Index - Window)..match.Index];
            Match owner = Owner().Match(before);
            if (!owner.Success)
            {
                continue;
            }

            string name = owner.Groups["name"].Value;
            bool isRead = name switch
            {
                "ResourceLimits" or "Server" or "Untrusted" or "TrustedDesktop" => false,

                // A budget looks the value up by the identifier.
                "LimitIds" => BudgetCall().IsMatch(before[..owner.Index]),

                // A name that begins with a capital and has nothing before it is a type, whose constant is no limit that a caller set.
                "Limits" => true,
                _ => owner.Groups["dot"].Success || !char.IsUpper(name[0]),
            };
            if (isRead)
            {
                yield return match.Groups["name"].Value;
            }
        }
    }

    [GeneratedRegex(@"\.\s*(?<name>[A-Z]\w*)\b(?!\s*=[^=>])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Member();

    [GeneratedRegex(@"(?<dot>\.\s*)?(?<name>\b\w+|[)\]])\s*[?!]?\s*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Owner();

    [GeneratedRegex(@"\b(?!Throw)(?!Report)[A-Z]\w*\(\s*(?:[^();]*,\s*)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex BudgetCall();
}
