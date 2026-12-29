// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Performance;

/// <summary>The memory of a render of the typical slide at 1920 x 1080 (T25.16.04, NFR-RAS-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-RAS-006")]
public sealed class RasterMemoryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DoNotParallelize] // The arrays of a render come from a store that all operations of the process share.
    [Timeout(TestTimeouts.Slow)] // About thirty renders at 1920 x 1080.
    public void TheTypicalSlide_StaysWithinTheBudgets()
    {
        RasterMemoryResult result = RasterMemoryBenchmarks.Measure();
        TestContext.WriteLine(result.ToString());

        // The surface alone is what every render needs, so that a smaller number would mean that the budget was not used.
        Assert.IsGreaterThan(1920L * 1080 * 4, result.PeakPooledBytes);
        Assert.IsLessThanOrEqualTo(RasterMemoryBenchmarks.PeakBudgetBytes(1920, 1080), result.PeakPooledBytes, result.ToString());
        Assert.IsLessThan(RasterMemoryBenchmarks.AllocationBudgetBytes, result.AllocatedBytes, result.ToString());
        Assert.IsTrue(result.WithinBudget);
    }

    [TestMethod]
    public void TheBudget_IsThreeSurfacesAnd16Mebibytes()
    {
        Assert.AreEqual((3L * 8_294_400) + 16_777_216, RasterMemoryBenchmarks.PeakBudgetBytes(1920, 1080));
    }

    [TestMethod]
    public void ARenderThatDoesNotFit_IsSeen()
    {
        DisplayList page = RasterBenchmarkScenes.Typical();
        RasterOptions options = RenderBenchmarks.Options(480);

        Assert.IsFalse(RasterMemoryBenchmarks.FitsIn(page, options, 480 * 270 * 4 / 2));
        Assert.IsTrue(RasterMemoryBenchmarks.FitsIn(page, options, RasterMemoryBenchmarks.PeakBudgetBytes(480, 270)));
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheAllocations_AreListedByType()
    {
        IReadOnlyList<string> types = RasterMemoryBenchmarks.AllocatedTypes(static () => GC.KeepAlive(new long[4_000]));

        Assert.IsTrue(types.Any(static type => type.StartsWith("System.Int64[]", StringComparison.Ordinal)), string.Join(", ", types));
    }
}
