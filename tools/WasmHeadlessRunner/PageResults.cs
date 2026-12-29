// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// What the page of tests/PowerSharp.Rendering.Wasm.Tests writes, and what is made of it, in a file of its own so that the tests compile it in (T25.11.03, T25.11.04).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Bench;

namespace PowerSharp.Tools.WasmHeadlessRunner;

/// <summary>Reads the lines of the page: <c>HASH &lt;dpi&gt;/&lt;name&gt; &lt;SHA-256&gt;</c>, <c>TIME &lt;ms&gt;</c> and <c>KERNELS &lt;description&gt;</c>.</summary>
internal static class PageResults
{
    /// <summary>The name of the measurement in the trend store.</summary>
    public const string TrendId = "raster.wasm.typical1080p";

    /// <summary>The time that a render should not take longer than (NFR-RAS-010).</summary>
    public const double BudgetMilliseconds = 400;

    /// <summary>Reads files with hashes: JSON objects with <c>surfaces</c>, an object from <c>&lt;dpi&gt;/&lt;name&gt;</c> to a SHA-256.</summary>
    /// <exception cref="InvalidDataException">A file has another form, or two files have the same surface.</exception>
    public static IReadOnlyDictionary<string, string> ReadHashes(IEnumerable<string> files)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in files)
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(file));
                foreach (JsonProperty surface in document.RootElement.GetProperty("surfaces").EnumerateObject())
                {
                    if (!hashes.TryAdd(surface.Name, surface.Value.GetString()!))
                    {
                        throw new InvalidDataException($"{file}: '{surface.Name}' is there twice");
                    }
                }
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new InvalidDataException($"{file} has no hashes: {error.Message}", error);
            }
        }

        return hashes;
    }

    /// <summary>The surfaces that the page has drawn.</summary>
    public static IReadOnlyDictionary<string, string> Hashes(IEnumerable<string> lines)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string[] words in lines.Select(static line => line.Split(' ')).Where(static words => words is ["HASH", _, _]))
        {
            hashes[words[1]] = words[2];
        }

        return hashes;
    }

    /// <summary>Compares the surfaces of the page with the expected ones. Both must have the same names.</summary>
    /// <returns>A message for each difference, in the order of the names.</returns>
    public static List<string> Compare(IReadOnlyDictionary<string, string> actual, IReadOnlyDictionary<string, string> expected)
    {
        List<string> failures = expected.Count == 0 ? ["there are no hashes to compare with"] : [];
        foreach (string name in actual.Keys.Union(expected.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!actual.TryGetValue(name, out string? hash))
            {
                failures.Add($"{name}: the page did not draw it");
            }
            else if (!expected.TryGetValue(name, out string? other))
            {
                failures.Add($"{name}: there is no expected hash, the page has {hash}");
            }
            else if (hash != other)
            {
                failures.Add($"{name}: expected {other}, the page has {hash}");
            }
        }

        return failures;
    }

    /// <summary>The times of the measured renders in milliseconds.</summary>
    /// <exception cref="InvalidDataException">The page measured nothing.</exception>
    public static IReadOnlyList<double> Times(IEnumerable<string> lines)
    {
        double[] times =
        [
            .. lines.Select(static line => line.Split(' ')).Where(static words => words is ["TIME", _])
                .Select(static words => double.Parse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture)),
        ];
        return times.Length > 0 ? times : throw new InvalidDataException("the page wrote no times");
    }

    /// <summary>The kernels that the backend used in the page.</summary>
    public static string Kernels(IEnumerable<string> lines)
    {
        return lines.FirstOrDefault(static line => line.StartsWith("KERNELS ", StringComparison.Ordinal))?["KERNELS ".Length..] ?? "unknown";
    }

    /// <summary>The record of a run for the trend store. Memory is not measured.</summary>
    /// <param name="times">The times of the renders.</param>
    /// <param name="computer">The computer that the browser ran on, and the commit.</param>
    /// <param name="timestamp">The time of the run.</param>
    public static BenchmarkResult Trend(IReadOnlyList<double> times, EnvironmentProbeResult computer, DateTimeOffset timestamp)
    {
        double[] sorted = [.. times.Order()];
        int middle = sorted.Length / 2;
        double median = sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;

        // The nearest rank: the smallest time that 95 of 100 renders do not exceed.
        double p95 = sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1];
        EnvironmentInfo environment = computer.Environment with { Rid = "browser-wasm", ServerGc = false, TieredPgo = false, NativeAot = false, NativeCoreAvailable = false };
        return new BenchmarkResult(
            TrendId, ["NFR-RAS-010"], "raster", "none", "none", string.Empty, environment, median, p95, sorted[0], sorted.Length, 0, 0, 0, 0, 0, 0, "managed", computer.CommitSha, timestamp)
        {
            SampleMs = times,
            WarmupIterations = 3,
            WarmupEnd = "max-iterations",
        };
    }

    /// <summary>One paragraph of Markdown, with a warning when the median is above the budget.</summary>
    public static string Describe(BenchmarkResult result, string kernels)
    {
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"`{result.Id}`: median {result.MedianMs:F0} ms, fastest {result.MinMs:F0} ms, 95th percentile {result.P95Ms:F0} ms of {result.Iterations} renders, kernels: {kernels}.");
        return result.MedianMs > BudgetMilliseconds
            ? text + string.Create(CultureInfo.InvariantCulture, $" **WARNING: the median is above the budget of {BudgetMilliseconds:F0} ms (NFR-RAS-010).**")
            : text;
    }
}
