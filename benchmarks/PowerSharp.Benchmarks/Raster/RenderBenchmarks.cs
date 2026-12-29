// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>Renders of display lists on one thread, without encoding (T25.16.01, NFR-RAS-001 to 004).</summary>
public static class RenderBenchmarks
{
    /// <summary>The budget of the typical slide at 3840 x 2160 (NFR-RAS-002).</summary>
    public const double UltraHdBudgetMilliseconds = 90.0;

    /// <summary>The budget of the slide of effects at 1920 x 1080 (NFR-RAS-003).</summary>
    public const double EffectsBudgetMilliseconds = 60.0;

    /// <summary>The budget of a render for a vision model (NFR-RAS-004).</summary>
    public const double VisionBudgetMilliseconds = 30.0;

    /// <summary>The long edge of a render for a vision model, in pixels.</summary>
    public const int VisionLongEdge = 1_568;

    /// <summary>Gets the budget of the typical slide at 1920 x 1080: 25 ms on x64 and 40 ms on Arm64 (NFR-RAS-001).</summary>
    public static double HdBudgetMilliseconds => RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 25.0 : 40.0;

    /// <summary>Gives the options of a render of a slide.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The options.</returns>
    public static RasterOptions Options(int width)
    {
        return new RasterOptions { Width = width };
    }

    /// <summary>Gives the options of a render for a vision model.</summary>
    /// <param name="longEdge">The long edge in pixels.</param>
    /// <returns>The options: 192 DPI, reduced to the long edge.</returns>
    public static RasterOptions Vision(int longEdge = VisionLongEdge)
    {
        return new RasterOptions { Dpi = 192f, MaxLongEdge = longEdge };
    }

    /// <summary>Renders a page once.</summary>
    /// <param name="backend">The backend.</param>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    public static void Render(ManagedRasterBackend backend, DisplayList page, RasterOptions options)
    {
        ArgumentNullException.ThrowIfNull(backend);
        backend.Render(page, options).Dispose();
    }

    /// <summary>Times the renders.</summary>
    /// <param name="runs">The timed runs of each.</param>
    /// <param name="scale">The divisor of the sizes; 1 for those of the budgets.</param>
    /// <returns>The median of each next to its budget.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int runs = 25, int scale = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        DisplayList typical = RasterBenchmarkScenes.Typical();
        return
        [
            Time("NFR-RAS-001 typical slide at 1920 x 1080", typical, Options(1920 / scale), HdBudgetMilliseconds),
            Time("NFR-RAS-002 typical slide at 3840 x 2160", typical, Options(3840 / scale), UltraHdBudgetMilliseconds),
            Time("NFR-RAS-003 ten shapes with shadow and glow at 1920 x 1080", RasterBenchmarkScenes.Effects(), Options(1920 / scale), EffectsBudgetMilliseconds),
            Time("NFR-RAS-004 vision render of 1568 pixels", typical, Vision(VisionLongEdge / scale), VisionBudgetMilliseconds),
        ];

        BudgetResult Time(string name, DisplayList page, RasterOptions options, double budget)
        {
            ManagedRasterBackend backend = RasterBenchmarkScenes.CreateBackend();
            (double time, long bytes) = RasterTimer.Median(runs, () => Render(backend, page, options));
            return new BudgetResult(name, time, bytes, budget, 0);
        }
    }
}
