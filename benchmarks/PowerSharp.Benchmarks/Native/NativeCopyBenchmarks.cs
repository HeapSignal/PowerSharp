// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// The managed memory of a page that the native core draws (T26.18.03, NFR-NAT-006): the core draws into the buffer of the surface, so a page of
/// 8.3 MB allocates less than a kilobyte. <c>ZeroCopyTests</c> checks the limit; the harness reports the bytes and the time.
/// </summary>
/// <remarks>
/// The project copies the library of the computer from <c>native/target/release</c> beside the program when <c>cargo build --release --locked</c> has
/// built it. Without it there is no benchmark here.
/// </remarks>
public static class NativeCopyBenchmarks
{
    private const int Width = 1920;
    private const int Height = 1080;

    /// <summary>Gets the benchmark, or nothing without the library.</summary>
    /// <returns>The benchmarks.</returns>
    public static IReadOnlyList<IBenchmark> Create()
    {
        IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer, MaxThreads: 1));
        return factory.IsAvailable
            ? [Micro.Of("native.page.copy", "raster", () => new NativePage(factory.CreateEngine(RasterBackendOptions.Default), NativePage.Filled(Width, Height), Width, Height), static state => state.Draw(), "NFR-NAT-006")]
            : [];
    }
}
