// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Raster;
using PageRenderBenchmarks = PowerSharp.Benchmarks.Raster.RenderBenchmarks;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// The managed rasterizer on display lists, without the construction of the scene (T25.16.01, T25.16.02, T25.16.04, T25.16.07, T25.17.04, TR-RAS-014), so that the nightly run compares it with the
/// night before. The ratios and the budgets are also checked by <c>tests/PowerSharp.Rendering.Tests/Benchmarks</c>. A kernel case is 1,000 rows of 1,920 pixels.
/// </summary>
internal static class RasterBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Render("raster.typical.1080p", RasterBenchmarkScenes.Typical, PageRenderBenchmarks.Options(1920), "NFR-RAS-001", "NFR-RAS-006");
        yield return Render("raster.typical.4k", RasterBenchmarkScenes.Typical, PageRenderBenchmarks.Options(3840), "NFR-RAS-002");
        yield return Render("raster.effects.1080p", RasterBenchmarkScenes.Effects, PageRenderBenchmarks.Options(1920), "NFR-RAS-003");
        yield return Render("raster.vision.1568", RasterBenchmarkScenes.Typical, PageRenderBenchmarks.Vision(), "NFR-RAS-004");
        yield return Micro.Of(
            "raster.island.300dpi",
            "raster",
            static () => new Island(),
            static state => IslandBenchmarks.Render(state.Backend, state.Request),
            "NFR-RAS-008");

        yield return Encode("raster.encode.png.optimal.1080p", RenderEncodeBenchmarks.Png(CompressionLevel.Optimal), "NFR-RAS-005");
        yield return Encode("raster.encode.png.fastest.1080p", RenderEncodeBenchmarks.Png(CompressionLevel.Fastest));
        yield return Encode("raster.encode.jpeg.90.1080p", RenderEncodeBenchmarks.Jpeg(), "NFR-RAS-005");

        yield return new Case<Page>(
            static () => Micro.Describe("raster.text.cold.1080p", "raster", "NFR-RAS-011"),
            static () => new Page(RasterBenchmarkScenes.Text(), PageRenderBenchmarks.Options(1920)),
            static page => page.Render(),
            before: static page => page.Backend = RasterBenchmarkScenes.CreateBackend());
        yield return Render("raster.text.warm.1080p", static () => RasterBenchmarkScenes.Text(), PageRenderBenchmarks.Options(1920), "NFR-RAS-011");

        foreach (string operation in SimdKernelBenchmarks.Operations)
        {
            string name = operation.Replace(' ', '-');
            foreach (int width in (int[])[0, .. SimdKernelBenchmarks.Widths()])
            {
                yield return Micro.Of($"raster.kernel.{name}.{width}.x1000", "raster", () => SimdKernelBenchmarks.Create(operation, width), static run => run(Micro.Batch), "NFR-RAS-009");
            }
        }

        foreach (bool tiled in (bool[])[true, false])
        {
            yield return Micro.Of(
                "raster.effects.1080p." + (tiled ? "tiles" : "whole"),
                "raster",
                static () => new Page(RasterBenchmarkScenes.Effects(), PageRenderBenchmarks.Options(1920)),
                page => EffectTilingBenchmarks.Render(page.List, 1920, tiled));
        }
    }

    private static Case<Page> Render(string id, Func<DisplayList> page, RasterOptions options, params string[] budgets)
    {
        return new Case<Page>(
            () => Micro.Describe(id, "raster", budgets),
            () =>
            {
                var state = new Page(page(), options);
                state.Render();
                return state;
            },
            static state => state.Render())
        {
            Figures = budgets.Contains("NFR-RAS-006", StringComparer.Ordinal) ? static _ => Memory() : null,
        };
    }

    private static Case<Page> Encode(string id, RasterOptions options, params string[] budgets)
    {
        return new Case<Page>(
            () => Micro.Describe(id, "raster", budgets),
            () => new Page(RasterBenchmarkScenes.Typical(), options),
            static state => RenderEncodeBenchmarks.Render(state.Backend, state.List, state.Options, state.Output));
    }

    private static Dictionary<string, double> Memory()
    {
        RasterMemoryResult result = RasterMemoryBenchmarks.Measure();
        return new Dictionary<string, double>(StringComparer.Ordinal) { ["peakPooledBytes"] = result.PeakPooledBytes, ["managedBytes"] = result.AllocatedBytes };
    }

    private sealed class Page(DisplayList list, RasterOptions options)
    {
        public DisplayList List => list;

        public RasterOptions Options => options;

        public ManagedRasterBackend Backend { get; set; } = RasterBenchmarkScenes.CreateBackend();

        public MemoryStream Output { get; } = new();

        public void Render()
        {
            PageRenderBenchmarks.Render(Backend, list, options);
        }
    }

    private sealed class Island
    {
        public ManagedRasterBackend Backend { get; } = RasterBenchmarkScenes.CreateBackend();

        public PowerSharp.Graphics.Backends.IslandRequest Request { get; } = IslandBenchmarks.CreateRequest();
    }
}
