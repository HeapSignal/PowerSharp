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
public sealed record NativeGateDecision(string Rid, bool Enabled, bool WasEnabled, double Speedup, IReadOnlyList<BackendSpeedup> Benchmarks, IReadOnlyList<string> Problems)
{
    /// <summary>The computer of the measurement: its profile or runner, the processor and the system. Empty when nothing was measured.</summary>
    public string Runner { get; init; } = string.Empty;

    /// <summary>The processor features that the native kernels used in the measurement, as <c>PS_CPU_*</c> bits: <c>Auto</c> stays managed without all of them (FR-NAT-193).</summary>
    public ulong CpuFeatures { get; init; }
}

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

    // The instruction sets whose kernels the core chooses by itself (native/crates/ps-simd, `Level::is_automatic`). What else a processor has, such as AVX-512, did not
    // make the measurement faster, so a processor without it is not below its level (T26.15.03, T26.11.06).
    private static readonly (ulong Bit, string Name)[] s_kernelFeatures = [(1UL << 1, "SSE4.1"), (1UL << 2, "AVX2"), (1UL << 16, "NEON"), (1UL << 24, "SIMD128")];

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

    // The profile of docs/perf/machines.md, the processor and the system; empty without a measurement (T26.15.06).
    private static string Runner(IReadOnlyList<BenchmarkResult> results)
    {
        return results.Count == 0 ? string.Empty : $"{results[0].Environment.Machine}: {results[0].Environment.Cpu}, {results[0].Environment.Os}".Replace("|", "/", StringComparison.Ordinal);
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
    /// <param name="stale">Why the results do not count for the native sources of the release (<see cref="NativeSourceAge"/>), or <see langword="null"/>.</param>
    public static NativeGateDecision Decide(string rid, IReadOnlyList<BenchmarkResult> results, NativeGateEvidence evidence, bool wasEnabled, string? stale = null)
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

        ulong found = results.Count == 0 ? 0 : results[0].Environment.NativeCpuFeatures ?? 0;
        ulong level = s_kernelFeatures.Aggregate(0UL, (bits, feature) => bits | (found & feature.Bit));
        if (pairs.Count > 0 && level == 0)
        {
            problems.Insert(0, "processor: the results do not say which kernels were used");
        }

        // Times of other sources say nothing about these, however good they are (FR-NAT-194).
        if (stale is not null && pairs.Count > 0)
        {
            problems.Insert(0, stale);
        }

        return new NativeGateDecision(rid, problems.Count == 0, wasEnabled, speedup, pairs, problems) { Runner = Runner(results), CpuFeatures = level };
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
        text.Append("| RID | Native core | Speed-up | Measured on | What is missing |\n|---|---|---:|---|---|\n");
        foreach (NativeGateDecision decision in decisions)
        {
            string state = (decision.Enabled ? "on by default" : "opt-in") + (decision.Enabled == decision.WasEnabled ? string.Empty : ", changed");
            string speedup = decision.Benchmarks.Count == 0 ? "–" : decision.Speedup.ToString("0.00", CultureInfo.InvariantCulture);
            text.Append(CultureInfo.InvariantCulture, $"| {decision.Rid} | {state} | {speedup} | {(decision.Runner.Length == 0 ? "–" : decision.Runner)} | {(decision.Problems.Count == 0 ? "–" : string.Join("<br>", decision.Problems))} |\n");
        }

        foreach (NativeGateDecision decision in decisions.Where(static decision => decision.Benchmarks.Count > 0))
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {decision.Rid}\n\n| Benchmark | Managed ms | Native ms | Speed-up |\n|---|---:|---:|---:|\n");
            foreach (BackendSpeedup pair in decision.Benchmarks)
            {
                text.Append(CultureInfo.InvariantCulture, $"| {pair.Id} | {pair.ManagedMs:0.####} | {pair.NativeMs:0.####} | {pair.Factor:0.00} |\n");
            }

            if (decision.CpuFeatures != 0)
            {
                string names = string.Join(", ", s_kernelFeatures.Where(feature => (decision.CpuFeatures & feature.Bit) != 0).Select(static feature => feature.Name));
                text.Append(CultureInfo.InvariantCulture, $"\nThe kernels used {names}; a processor without them stays managed.\n");
            }
        }

        return text.ToString();
    }

    /// <summary>The source src/PowerSharp.Rendering.Native/NativeDefaults.g.cs: the RIDs that are on by default.</summary>
    public static string DefaultsSource(IEnumerable<NativeGateDecision> decisions)
    {
        NativeGateDecision[] enabled = [.. decisions.Where(static decision => decision.Enabled).OrderBy(static decision => decision.Rid, StringComparer.Ordinal)];
        if (enabled.FirstOrDefault(static decision => !Rid().IsMatch(decision.Rid)) is { } odd)
        {
            throw new ArgumentException($"'{odd.Rid}' is no runtime identifier", nameof(decisions));
        }

        IEnumerable<string> lines = enabled.Select(static decision => string.Create(CultureInfo.InvariantCulture, $"        new(\"{decision.Rid}\", 0x{decision.CpuFeatures:x}),\n"));
        string entries = enabled.Length == 0 ? "[]" : "\n    [\n" + string.Concat(lines) + "    ]";
        return "// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n\n// <auto-generated>\n// Written by \"powersharp-bench native-gate\" (T35.17.03, NFR-NFR-281). Do not edit.\n// </auto-generated>\n#nullable enable\n\n"
            + "using System.Collections.Generic;\nusing PowerSharp.Rendering.Native.Gate;\n\nnamespace PowerSharp.Rendering.Native;\n\n"
            + "/// <summary>The platforms on which the native core is on by default, by the gate of docs/perf/native-gate.md.</summary>\ninternal static class NativeDefaults\n{\n"
            + "    internal static IReadOnlyList<GateEntry> Entries { get; } =" + (enabled.Length == 0 ? " " : string.Empty) + entries + ";\n}\n";
    }

    /// <summary>The RIDs that a source written by <see cref="DefaultsSource"/> enables, with the processor features that each needs.</summary>
    public static IReadOnlyDictionary<string, ulong> EnabledRids(string source)
    {
        return Entry().Matches(source).ToDictionary(
            static match => match.Groups[1].Value,
            static match => ulong.Parse(match.Groups[2].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture),
            StringComparer.Ordinal);
    }

    [GeneratedRegex("^[a-z]+(-[a-z0-9]+)+$")]
    private static partial Regex Rid();

    [GeneratedRegex("new\\(\"([a-z0-9-]+)\", (?:0x)?([0-9a-f]+)\\)")]
    private static partial Regex Entry();
}
