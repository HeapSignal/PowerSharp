// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>Render and encoding of the typical slide together, and the share of the encoding (T25.16.02, NFR-RAS-005).</summary>
public static class RenderEncodeBenchmarks
{
    /// <summary>The budget of a PNG with <see cref="CompressionLevel.Optimal"/>, in milliseconds.</summary>
    public const double PngBudgetMilliseconds = 110.0;

    /// <summary>The budget of a JPEG of quality 90, in milliseconds.</summary>
    public const double JpegBudgetMilliseconds = 45.0;

    /// <summary>Gives the options of a PNG.</summary>
    /// <param name="level">The compression.</param>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The options.</returns>
    public static RasterOptions Png(CompressionLevel level, int width = 1920)
    {
        return new RasterOptions { Width = width, Format = RasterFormat.Png, PngCompression = level };
    }

    /// <summary>Gives the options of a JPEG of quality 90.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The options.</returns>
    public static RasterOptions Jpeg(int width = 1920)
    {
        return new RasterOptions { Width = width, Format = RasterFormat.Jpeg, JpegQuality = 90 };
    }

    /// <summary>Renders a page and writes its file.</summary>
    /// <param name="backend">The backend.</param>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the file, from its start.</param>
    public static void Render(ManagedRasterBackend backend, DisplayList page, RasterOptions options, MemoryStream output)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(output);
        output.SetLength(0);
        using RenderedImage image = backend.Render(page, options);
        image.Save(output);
    }

    /// <summary>Times the files.</summary>
    /// <param name="runs">The timed runs of each.</param>
    /// <param name="width">The width of the picture.</param>
    /// <returns>PNG with the two compressions and JPEG.</returns>
    public static IReadOnlyList<RenderEncodeResult> Measure(int runs = 15, int width = 1920)
    {
        DisplayList page = RasterBenchmarkScenes.Typical();
        return
        [
            Time("NFR-RAS-005 PNG, Optimal", Png(CompressionLevel.Optimal, width), PngBudgetMilliseconds),
            Time("PNG, Fastest", Png(CompressionLevel.Fastest, width), 0),
            Time("NFR-RAS-005 JPEG of quality 90", Jpeg(width), JpegBudgetMilliseconds),
        ];

        RenderEncodeResult Time(string name, RasterOptions options, double budget)
        {
            ManagedRasterBackend backend = RasterBenchmarkScenes.CreateBackend();
            var output = new MemoryStream();
            (double total, long bytes) = RasterTimer.Median(runs, () => Render(backend, page, options, output));
            using RenderedImage image = backend.Render(page, options);
            (double encoding, _) = RasterTimer.Median(runs, () =>
            {
                output.SetLength(0);
                image.Save(output);
            });
            return new RenderEncodeResult(new BudgetResult(name, total, bytes, budget, 0), encoding, output.Length);
        }
    }
}

/// <summary>The time of a render with its file.</summary>
/// <param name="Total">The median of both together, next to the budget.</param>
/// <param name="EncodeMilliseconds">The median of the encoding alone.</param>
/// <param name="FileBytes">The size of the file.</param>
public sealed record RenderEncodeResult(BudgetResult Total, double EncodeMilliseconds, long FileBytes)
{
    /// <summary>Gets the part of the time that the encoding takes, 0 to 1.</summary>
    public double EncodeShare => Total.Milliseconds > 0 ? Math.Min(1.0, EncodeMilliseconds / Total.Milliseconds) : 0.0;

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Total}, encoding {EncodeMilliseconds:0.000} ms ({EncodeShare:P0}), file of {FileBytes} bytes");
    }
}
