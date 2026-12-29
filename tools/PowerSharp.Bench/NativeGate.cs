// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Bench;

/// <summary>A benchmark with both backends: how much faster the native one is.</summary>
public sealed record BackendSpeedup(string Id, double ManagedMs, double NativeMs)
{
    public double Factor => ManagedMs / NativeMs;
}

/// <summary>The decision for one RID.</summary>
/// <param name="Rid">The runtime identifier.</param>
/// <param name="Enabled">Whether the native core is on by default there.</param>
/// <param name="WasEnabled">Whether it was before.</param>
/// <param name="Speedup">The geometric mean of the speed-ups, or 0 without a measurement.</param>
/// <param name="Benchmarks">The benchmarks behind it.</param>
/// <param name="Problems">Why the core is not on by default.</param>
public sealed record NativeGateDecision(string Rid, bool Enabled, bool WasEnabled, double Speedup, IReadOnlyList<BackendSpeedup> Benchmarks, IReadOnlyList<string> Problems);

/// <summary>
/// The enablement gate of the native core (spec 35 section 6.4, NFR-NFR-280 to 282, T35.17.01, T35.17.03). A RID is enabled at a geometric mean of 1.5 or more with all the
/// evidence. One that is enabled stays so down to 1.3, so that the noise of a computer does not switch it back and forth; without its evidence it goes back at once.
/// </summary>
public static partial class NativeGate
{
    public const double EnableAt = 1.5;
    public const double DisableBelow = 1.3;
    public const int FuzzNights = 7;
    public const long MaxBinaryBytes = 8 * 1024 * 1024;

    private const string NativeSuffix = ".native";

    /// <summary>The benchmarks that were measured with both backends on the same computer: <c>x</c> and <c>x.native</c>.</summary>
    /// <exception cref="ArgumentException">The two of a pair come from different computers or commits.</exception>
    public static IReadOnlyList<BackendSpeedup> Pairs(IEnumerable<BenchmarkResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var byId = results.ToDictionary(static result => result.Id, StringComparer.Ordinal);
        List<BackendSpeedup> pairs = [];
        foreach ((string id, BenchmarkResult native) in byId.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (!id.EndsWith(NativeSuffix, StringComparison.Ordinal) || native.Backend != "native" || !byId.TryGetValue(id[..^NativeSuffix.Length], out BenchmarkResult? managed))
            {
                continue;
            }

            if (managed.Environment with { NativeCoreAvailable = native.Environment.NativeCoreAvailable } != native.Environment || managed.CommitSha != native.CommitSha)
            {
                throw new ArgumentException($"{managed.Id} and {id} are not of the same computer and commit", nameof(results));
            }

            pairs.Add(new BackendSpeedup(managed.Id, managed.MedianMs, native.MedianMs));
        }

        return pairs;
    }

    /// <summary>The geometric mean of the speed-ups; 0 for none.</summary>
    public static double GeometricMean(IReadOnlyList<BackendSpeedup> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        return pairs.Count == 0 ? 0 : Math.Exp(pairs.Average(static pair => Math.Log(pair.Factor)));
    }

    /// <param name="rid">The runtime identifier.</param>
    /// <param name="results">The results of the render suite on a computer with that RID.</param>
    /// <param name="evidence">What else the gate asks for.</param>
    /// <param name="wasEnabled">Whether the core is on by default there now.</param>
    public static NativeGateDecision Decide(string rid, IReadOnlyList<BenchmarkResult> results, NativeGateEvidence evidence, bool wasEnabled)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(evidence);
        List<string> problems = [.. evidence.Problems()];
        if (results.FirstOrDefault(result => result.Environment.Rid != rid) is { } other)
        {
            throw new ArgumentException($"{other.Id} was measured on {other.Environment.Rid} and not on {rid}", nameof(results));
        }

        IReadOnlyList<BackendSpeedup> pairs = Pairs(results);
        double speedup = GeometricMean(pairs);
        double needed = wasEnabled ? DisableBelow : EnableAt;
        if (pairs.Count == 0)
        {
            problems.Insert(0, "speed-up: not measured");
        }
        else if (speedup < needed)
        {
            problems.Insert(0, string.Create(CultureInfo.InvariantCulture, $"speed-up: {speedup:0.00}, which is below {needed:0.0}"));
        }

        return new NativeGateDecision(rid, problems.Count == 0, wasEnabled, speedup, pairs, problems);
    }

    /// <summary>The report docs/perf/native-gate.md.</summary>
    /// <param name="decisions">The decision for every RID.</param>
    /// <param name="version">The version of the release.</param>
    /// <param name="commit">The commit that was measured.</param>
    public static string Report(IReadOnlyList<NativeGateDecision> decisions, string version, string commit)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"# Gate of the native core\n\nGenerated by `powersharp-bench native-gate` for {version}, commit {commit}. Do not edit. The rules are in [spec 35](../spec/35-nfr-performance.md) section 6.4:\n");
        text.Append(CultureInfo.InvariantCulture, $"the core is on by default from a speed-up of {EnableAt:0.0} (geometric mean) with all the evidence, and off again below {DisableBelow:0.0} or without it.\n\n");
        text.Append("| RID | Native core | Speed-up | What is missing |\n|---|---|---:|---|\n");
        foreach (NativeGateDecision decision in decisions)
        {
            string state = (decision.Enabled ? "on by default" : "opt-in") + (decision.Enabled == decision.WasEnabled ? string.Empty : ", changed");
            string speedup = decision.Benchmarks.Count == 0 ? "–" : decision.Speedup.ToString("0.00", CultureInfo.InvariantCulture);
            text.Append(CultureInfo.InvariantCulture, $"| {decision.Rid} | {state} | {speedup} | {(decision.Problems.Count == 0 ? "–" : string.Join("<br>", decision.Problems))} |\n");
        }

        foreach (NativeGateDecision decision in decisions.Where(static decision => decision.Benchmarks.Count > 0))
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {decision.Rid}\n\n| Benchmark | Managed ms | Native ms | Speed-up |\n|---|---:|---:|---:|\n");
            foreach (BackendSpeedup pair in decision.Benchmarks)
            {
                text.Append(CultureInfo.InvariantCulture, $"| {pair.Id} | {pair.ManagedMs:0.####} | {pair.NativeMs:0.####} | {pair.Factor:0.00} |\n");
            }
        }

        return text.ToString();
    }

    /// <summary>The source src/PowerSharp.Rendering.Native/NativeDefaults.g.cs: the RIDs that are on by default.</summary>
    public static string DefaultsSource(IEnumerable<NativeGateDecision> decisions)
    {
        string[] rids = [.. decisions.Where(static decision => decision.Enabled).Select(static decision => decision.Rid).Order(StringComparer.Ordinal)];
        if (rids.FirstOrDefault(static rid => !Rid().IsMatch(rid)) is { } odd)
        {
            throw new ArgumentException($"'{odd}' is no runtime identifier", nameof(decisions));
        }

        string entries = rids.Length == 0 ? "[]" : "\n    [\n" + string.Concat(rids.Select(static rid => $"        new(\"{rid}\", 0),\n")) + "    ]";
        return "// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n\n// <auto-generated>\n// Written by \"powersharp-bench native-gate\" (T35.17.03, NFR-NFR-281). Do not edit.\n// </auto-generated>\n#nullable enable\n\n"
            + "using System.Collections.Generic;\nusing PowerSharp.Rendering.Native.Gate;\n\nnamespace PowerSharp.Rendering.Native;\n\n"
            + "/// <summary>The platforms on which the native core is on by default, by the gate of docs/perf/native-gate.md.</summary>\ninternal static class NativeDefaults\n{\n"
            + "    internal static IReadOnlyList<GateEntry> Entries { get; } =" + (rids.Length == 0 ? " " : string.Empty) + entries + ";\n}\n";
    }

    /// <summary>The RIDs that a source written by <see cref="DefaultsSource"/> enables.</summary>
    public static IReadOnlySet<string> EnabledRids(string source)
    {
        return new HashSet<string>(Entry().Matches(source).Select(static match => match.Groups[1].Value), StringComparer.Ordinal);
    }

    [GeneratedRegex("^[a-z]+(-[a-z0-9]+)+$")]
    private static partial Regex Rid();

    [GeneratedRegex("new\\(\"([a-z0-9-]+)\"")]
    private static partial Regex Entry();
}
