// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>A raster island of 2 x 2 inches, as a vector export asks for one where its format has no blurred shadow (T25.16.01, NFR-RAS-008).</summary>
public static class IslandBenchmarks
{
    /// <summary>The budget in milliseconds.</summary>
    public const double BudgetMilliseconds = 30.0;

    /// <summary>The resolution of the budget.</summary>
    public const float Dpi = 300f;

    /// <summary>Creates the request: most of a shape with its shadow and glow.</summary>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The request.</returns>
    public static IslandRequest CreateRequest(float dpi = Dpi)
    {
        return IslandRequest.ForPage(RasterBenchmarkScenes.Effects(), new RectangleF(20f, 30f, 144f, 144f), dpi);
    }

    /// <summary>Renders the island once.</summary>
    /// <param name="backend">The backend.</param>
    /// <param name="request">The request.</param>
    public static void Render(ManagedRasterBackend backend, IslandRequest request)
    {
        ArgumentNullException.ThrowIfNull(backend);
        backend.Render(request, CancellationToken.None).Dispose();
    }

    /// <summary>Times the island.</summary>
    /// <param name="runs">The timed runs.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The median next to the budget.</returns>
    public static BudgetResult Measure(int runs = 25, float dpi = Dpi)
    {
        ManagedRasterBackend backend = RasterBenchmarkScenes.CreateBackend();
        IslandRequest request = CreateRequest(dpi);
        (double time, long bytes) = RasterTimer.Median(runs, () => Render(backend, request));
        return new BudgetResult("NFR-RAS-008 island of 2 x 2 inches at 300 DPI", time, bytes, BudgetMilliseconds, 0);
    }
}
