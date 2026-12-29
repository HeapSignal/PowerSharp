// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Intrinsics;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the raster benchmarks on small sizes, so that they keep working (T25.16.01, T25.16.02, T25.16.07, T25.17.04). With the environment variable <c>POWERSHARP_BENCHMARK</c> set it runs
/// them at the sizes of the budgets and writes each result. Only the ratios are asserted then, because the budgets in milliseconds hold for the reference computers.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-014")]
public sealed class RasterBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    private static bool Full => s_output is not null;

    [TestMethod]
    [Timeout(600_000)]
    public void Renders_AreMeasured()
    {
        IReadOnlyList<BudgetResult> results = Full ? RenderBenchmarks.Measure() : RenderBenchmarks.Measure(1, 8);
        Report(results);
        BudgetResult island = Full ? IslandBenchmarks.Measure() : IslandBenchmarks.Measure(1, 72f);
        Report([island]);

        CollectionAssert.AreEqual((double[])[RenderBenchmarks.HdBudgetMilliseconds, 90.0, 60.0, 30.0], results.Select(static result => result.BudgetMilliseconds).ToArray());
        Assert.AreEqual(30.0, island.BudgetMilliseconds);
        Assert.IsTrue(results.Append(island).All(static result => result.Milliseconds > 0));
    }

    [TestMethod]
    [Timeout(600_000)]
    public void RendersWithTheirFiles_AreMeasured()
    {
        IReadOnlyList<RenderEncodeResult> results = Full ? RenderEncodeBenchmarks.Measure() : RenderEncodeBenchmarks.Measure(1, 240);
        Report(results);

        CollectionAssert.AreEqual((double[])[110.0, 0.0, 45.0], results.Select(static result => result.Total.BudgetMilliseconds).ToArray());
        Assert.IsTrue(results.All(static result => result.FileBytes > 0 && result.EncodeShare is > 0 and <= 1));
        Assert.IsGreaterThan(results[0].FileBytes, results[1].FileBytes, "The fastest compression gives the larger file.");
    }

    [TestMethod]
    [Timeout(600_000)]
    public void TheGlyphCache_IsMeasured()
    {
        GlyphCacheResult result = Full ? GlyphCacheBenchmarks.Measure() : GlyphCacheBenchmarks.Measure(1);
        Report([result]);

        Assert.AreEqual(1.0, result.WarmHitRate, "The second render finds every mask.");
        Assert.IsLessThan(1.0, result.ColdHitRate);
        Assert.IsGreaterThan(0L, result.CacheBytes);
        if (Full)
        {
            Assert.IsGreaterThanOrEqualTo(GlyphCacheBenchmarks.RequiredSaving, result.Saving, result.ToString());
        }
    }

    [TestMethod]
    [Timeout(600_000)]
    public void TheKernels_AreMeasured()
    {
        IReadOnlyList<KernelResult> results = Full ? SimdKernelBenchmarks.Measure() : SimdKernelBenchmarks.Measure(1, 2);
        Report(results);

        Assert.HasCount(SimdKernelBenchmarks.Operations.Count * SimdKernelBenchmarks.Widths().Count, results);
        Assert.AreEqual(Vector256.IsHardwareAccelerated, results.Any(static result => result.Width == 256));
        if (Full)
        {
            Assert.IsEmpty(results.Where(static result => result.Width == 256 && result.Speedup < SimdKernelBenchmarks.RequiredSpeedup));
        }
    }

    [TestMethod]
    public void AnUnknownOperation_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => SimdKernelBenchmarks.Create("none", 0));
    }

    [TestMethod]
    [Timeout(600_000)]
    public void TheTilesOfEffects_AreMeasured()
    {
        EffectTilingResult[] results = Full ? [EffectTilingBenchmarks.Measure(), EffectTilingBenchmarks.Measure(width: 3840)] : [EffectTilingBenchmarks.Measure(1, 240)];
        Report(results);

        Assert.IsTrue(results.All(static result => result.Speedup > 0));
    }

    [TestMethod]
    public void ThePages_HaveWhatTheBudgetsAskFor()
    {
        GlyphRun[] runs = [.. RasterBenchmarkScenes.Text().Resources.GlyphRuns.AsSpan().ToArray().Cast<GlyphRun>()];
        Assert.AreEqual(3_000, runs.Sum(static run => run.GlyphCount));
        Assert.HasCount(4, runs.Select(static run => run.Face.Identity).Distinct());
        Assert.AreEqual(9f, runs.Min(static run => run.EmSize));
        Assert.AreEqual(28f, runs.Max(static run => run.EmSize));

        DisplayList effects = RasterBenchmarkScenes.Effects();
        Assert.AreEqual(10, effects.Commands.ToArray().Count(static command => command.Opcode == Opcode.PushLayer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => RasterBenchmarkScenes.Text(20_000));
    }

    private void Report<T>(IEnumerable<T> results)
    {
        foreach (T result in results)
        {
            string text = result!.ToString()!;
            TestContext.WriteLine(text);
            if (s_output is not null)
            {
                File.AppendAllText(s_output, text + "\n");
            }
        }
    }
}
