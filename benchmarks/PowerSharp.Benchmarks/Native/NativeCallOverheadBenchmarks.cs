// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

namespace PowerSharp.Benchmarks.Native;

/// <summary>T26.15.05: what a call of the core costs besides its drawing: a page of 1920 by 1080 pixels without a command (NFR-NAT-004).</summary>
internal static class NativeCallOverheadBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer));
        if (factory.IsAvailable)
        {
            yield return new Case<NativePage>(
                static () => Micro.Describe("native.call.empty", "raster", "NFR-NAT-004") with { Backend = "native" },
                () => new NativePage(factory.CreateEngine(RasterBackendOptions.Default), NativePage.Empty(1920, 1080), 1920, 1080),
                static page => page.Draw(),
                before: static page => page.Begin());
        }
    }
}
