// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// The page of text with an empty and with a warm glyph mask cache of one backend (T25.16.07, NFR-RAS-011). The masks never change the pixels, which the tests of the cache prove, so only
/// the time is compared here.
/// </summary>
public static class GlyphCacheBenchmarks
{
    /// <summary>How much less time the render with the warm cache has to take: 30%.</summary>
    public const double RequiredSaving = 0.30;

    /// <summary>Times the page.</summary>
    /// <param name="runs">The timed runs of each kind.</param>
    /// <param name="glyphs">The glyphs of the page.</param>
    /// <param name="width">The width of the picture.</param>
    /// <returns>The medians, and how many glyphs of the warm render came from the cache.</returns>
    public static GlyphCacheResult Measure(int runs = 25, int glyphs = RasterBenchmarkScenes.TextGlyphs, int width = 1920)
    {
        DisplayList page = RasterBenchmarkScenes.Text(glyphs);
        RasterOptions options = RenderBenchmarks.Options(width);
        ManagedRasterBackend warm = RasterBenchmarkScenes.CreateBackend();
        RenderBenchmarks.Render(warm, page, options);
        double firstRate = HitRate(warm, 0, 0);
        (long hits, long misses) = (warm.GlyphMasks.Hits, warm.GlyphMasks.Misses);
        RenderBenchmarks.Render(warm, page, options);
        double rate = HitRate(warm, hits, misses);

        // A new backend has an empty cache; making one costs microseconds.
        (double first, double again) = RasterTimer.Compare(
            runs,
            () => RenderBenchmarks.Render(RasterBenchmarkScenes.CreateBackend(), page, options),
            () => RenderBenchmarks.Render(warm, page, options));
        return new GlyphCacheResult(first, again, firstRate, rate, warm.GlyphMasks.Bytes);
    }

    private static double HitRate(ManagedRasterBackend backend, long hits, long misses)
    {
        hits = backend.GlyphMasks.Hits - hits;
        misses = backend.GlyphMasks.Misses - misses;
        return hits + misses == 0 ? 0.0 : (double)hits / (hits + misses);
    }
}

/// <summary>The result of <see cref="GlyphCacheBenchmarks.Measure"/>.</summary>
/// <param name="ColdMilliseconds">The median with an empty cache.</param>
/// <param name="WarmMilliseconds">The median with the cache of an earlier render.</param>
/// <param name="ColdHitRate">The part of the glyphs of the first render that it found in the cache, because the page repeats them.</param>
/// <param name="WarmHitRate">That part of the second render.</param>
/// <param name="CacheBytes">The size of the cache afterwards.</param>
public readonly record struct GlyphCacheResult(double ColdMilliseconds, double WarmMilliseconds, double ColdHitRate, double WarmHitRate, long CacheBytes)
{
    /// <summary>Gets the part of the time that the warm cache saves.</summary>
    public double Saving => ColdMilliseconds > 0 ? 1.0 - (WarmMilliseconds / ColdMilliseconds) : 0.0;

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-RAS-011 3000 glyphs: {ColdMilliseconds:0.000} ms with an empty cache (hits {ColdHitRate:P1}), {WarmMilliseconds:0.000} ms with a warm one (hits {WarmHitRate:P1}, {CacheBytes} bytes), {Saving:P1} less");
    }
}
