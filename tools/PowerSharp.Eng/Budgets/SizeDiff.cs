// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Eng.Budgets;

/// <summary>What grew.</summary>
internal readonly record struct SizeChange(string Name, long Before, long After)
{
    public long Growth => After - Before;
}

/// <summary>Compares the size statistics of two NativeAOT programs by assembly, namespace and type (T02.09.06, NFR-PLT-002, NFR-PLT-004).</summary>
internal static class SizeDiff
{
    /// <summary>How many increases a table shows.</summary>
    public const int Shown = 20;

    /// <summary>The largest increases, the largest first; those of the same size by name.</summary>
    /// <param name="before">The sizes of the program before.</param>
    /// <param name="after">The sizes of the program now.</param>
    /// <param name="name">What the sizes are added up by.</param>
    public static IReadOnlyList<SizeChange> Largest(IReadOnlyDictionary<SizeOwner, long> before, IReadOnlyDictionary<SizeOwner, long> after, Func<SizeOwner, string> name)
    {
        Dictionary<string, long> old = Sum(before, name);
        Dictionary<string, long> now = Sum(after, name);
        return
        [
            .. now.Select(pair => new SizeChange(pair.Key, old.GetValueOrDefault(pair.Key), pair.Value)).Where(static change => change.Growth > 0)
                .OrderByDescending(static change => change.Growth).ThenBy(static change => change.Name, StringComparer.Ordinal).Take(Shown),
        ];
    }

    /// <summary>The report in Markdown.</summary>
    /// <param name="before">The sizes of the program before.</param>
    /// <param name="after">The sizes of the program now.</param>
    public static string ToMarkdown(IReadOnlyDictionary<SizeOwner, long> before, IReadOnlyDictionary<SizeOwner, long> after)
    {
        StringBuilder report = new();
        long old = before.Values.Sum();
        long now = after.Values.Sum();
        report.Append(CultureInfo.InvariantCulture, $"Code and data: {old:N0} bytes before, {now:N0} now ({now - old:+#,0;-#,0;0}).\n");
        Write(report, "Assembly", Largest(before, after, static owner => owner.Assembly));
        Write(report, "Namespace", Largest(before, after, static owner => $"{owner.Assembly}: {(owner.Namespace.Length == 0 ? "(none)" : owner.Namespace)}"));
        Write(report, "Type", Largest(before, after, static owner => $"{owner.Assembly}: {(owner.Namespace.Length == 0 ? string.Empty : owner.Namespace + ".")}{owner.Type}"));
        return report.ToString();
    }

    private static Dictionary<string, long> Sum(IReadOnlyDictionary<SizeOwner, long> sizes, Func<SizeOwner, string> name)
    {
        Dictionary<string, long> sums = new(StringComparer.Ordinal);
        foreach ((SizeOwner owner, long size) in sizes)
        {
            string key = name(owner);
            sums[key] = sums.GetValueOrDefault(key) + size;
        }

        return sums;
    }

    private static void Write(StringBuilder report, string title, IReadOnlyList<SizeChange> changes)
    {
        if (changes.Count == 0)
        {
            report.Append(CultureInfo.InvariantCulture, $"\n{title}: nothing grew.\n");
            return;
        }

        report.Append(CultureInfo.InvariantCulture, $"\n| {title} | Before | Now | Growth |\n|---|---:|---:|---:|\n");
        foreach (SizeChange change in changes)
        {
            report.Append(CultureInfo.InvariantCulture, $"| `{change.Name}` | {change.Before:N0} | {change.After:N0} | +{change.Growth:N0} |\n");
        }
    }
}
