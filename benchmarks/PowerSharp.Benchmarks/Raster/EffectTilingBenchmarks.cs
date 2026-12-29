// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// The slide of effects with the passes of the effects in tiles of 256 x 256 pixels and in one piece (T25.17.04, FR-RAS-240). The tests of the tiler prove that the bytes are the same, so
/// only the time is compared here.
/// </summary>
public static class EffectTilingBenchmarks
{
    /// <summary>Renders the page once.</summary>
    /// <param name="page">The page of <see cref="RasterBenchmarkScenes.Effects"/>.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="tiled">Whether the passes run in tiles.</param>
    public static void Render(DisplayList page, int width, bool tiled)
    {
        ArgumentNullException.ThrowIfNull(page);
        float scale = width / page.PageSize.Width;
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(width, (int)MathF.Ceiling(page.PageSize.Height * scale));
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, deviceTransform: Matrix3x2.CreateScale(scale)) { EffectTileSize = tiled ? EffectTiler.TileSize : int.MaxValue };
        new CommandExecutor().RenderToSurface(page, context);
    }

    /// <summary>Times the page with and without tiles.</summary>
    /// <param name="runs">The timed runs of each.</param>
    /// <param name="width">The width of the picture.</param>
    /// <returns>The medians.</returns>
    public static EffectTilingResult Measure(int runs = 25, int width = 1920)
    {
        DisplayList page = RasterBenchmarkScenes.Effects();
        (double tiled, double whole) = RasterTimer.Compare(runs, () => Render(page, width, tiled: true), () => Render(page, width, tiled: false));
        return new EffectTilingResult(width, tiled, whole);
    }
}

/// <summary>The result of <see cref="EffectTilingBenchmarks.Measure"/>.</summary>
/// <param name="Width">The width of the picture.</param>
/// <param name="TiledMilliseconds">The median with tiles.</param>
/// <param name="WholeMilliseconds">The median without them.</param>
public readonly record struct EffectTilingResult(int Width, double TiledMilliseconds, double WholeMilliseconds)
{
    /// <summary>Gets the time without tiles divided by that with them; above 1 when the tiles help.</summary>
    public double Speedup => TiledMilliseconds > 0 ? WholeMilliseconds / TiledMilliseconds : 0.0;

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"FR-RAS-240 effects at a width of {Width}: {TiledMilliseconds:0.000} ms in tiles, {WholeMilliseconds:0.000} ms in one piece, {Speedup:0.00} times as fast");
    }
}
