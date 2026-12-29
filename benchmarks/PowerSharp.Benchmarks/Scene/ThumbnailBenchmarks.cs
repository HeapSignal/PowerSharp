// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>T24.27.02: <c>RenderThumbnail(256)</c> of the typical slide on the managed backend (NFR-SCN-006), with the pictures of the slide decoded each time.</summary>
internal static class ThumbnailBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Presentation>(
            static () => SceneBuildBenchmarks.Describe(SceneBenchmarkDecks.Typical, "scene.thumbnail256", "render", "NFR-SCN-006"),
            static () => SceneBuildBenchmarks.Load(SceneBenchmarkDecks.Typical),
            static presentation =>
            {
                using RenderedImage thumbnail = presentation.Slides[0].RenderThumbnail(256);
            });
    }
}
