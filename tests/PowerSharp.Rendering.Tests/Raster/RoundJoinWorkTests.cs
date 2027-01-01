// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster;

/// <summary>The work of round joins is bounded: by the points that can differ, by the memory budget and by the token of the caller (FR-DLS-026, FR-RAS-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-026")]
[Requirement("FR-RAS-006")]
public sealed class RoundJoinWorkTests
{
    private const long Megabyte = 1 << 20;

    /// <summary>A check while the points are made finds that they do not fit, and not the next buffer, which is larger by megabytes.</summary>
    [TestMethod]
    public void PointsOfAStroke_CountAgainstTheMemoryBudgetAsTheyAreMade()
    {
        Draw(LongStroke(), 64 * Megabyte);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(static () => Draw(LongStroke(), 8 * Megabyte));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.IsLessThanOrEqualTo(OutlineSink.PointsPerCheck * 8, exception.ObservedValue - exception.ConfiguredValue);
    }

    [TestMethod]
    public void CheckOfAStroke_EndsACancelledRender()
    {
        using var source = new CancellationTokenSource();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), source.Token);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(8, 8);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, simd: RasterSimd.Select(0), cancellation: source.Token);
        context.StrokeCheck(OutlineSink.PointsPerCheck);

        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => context.StrokeCheck(OutlineSink.PointsPerCheck));
    }

    private static DisplayList LongStroke()
    {
        var path = new PathBuilder()
            .MoveTo(Vector2.Zero)
            .CubicTo(new Vector2(60, 5), new Vector2(-20, 70), new Vector2(30, 40))
            .CubicTo(new Vector2(90, 9), new Vector2(-20, 71), new Vector2(31, 39))
            .CubicTo(new Vector2(82, 7), new Vector2(-20, 72), new Vector2(32, 38))
            .Close()
            .ToPath();
        var list = new DisplayListBuilder(new SizeF(100, 100));
        list.PushTransform(Matrix3x2.CreateScale(1e12f));
        list.StrokePath(list.AddPath(path), list.AddStroke(new StrokeStyle(0.05f, StrokeCap.Round, StrokeJoin.Round)), list.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        list.PopTransform();
        return list.Build();
    }

    private static void Draw(DisplayList page, long memory)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = memory }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(100, 100);
        new CommandExecutor().RenderToSurface(page, new RenderContext(pool, target, budget, RasterLimits.Default, simd: RasterSimd.Select(0), cancellation: CancellationToken.None));
    }
}
