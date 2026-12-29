// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The program of the page (T25.11.03, T25.11.04). tools/WasmHeadlessRunner gives the arguments in the address of the page and reads the console.
//   hash [--scalar]        draws the typical slide and every conformance scene at 96 DPI: a line "HASH <dpi>/<name> <SHA-256>" for each surface
//   time [--delay <ms>]    draws the typical slide with a width of 1920 pixels: 3 times to warm up, then 20 times with a line "TIME <ms>" for each. The delay is for the check of
//                          the runner's own warning.
// The first line is "KERNELS <description>", and the last one is "DONE". Without that line the run has failed.
// --scalar makes the backend use its scalar kernels in a runtime that has vectors. The build with WasmEnableSIMD=false has none at all.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Raster;

const string Scenes = "/scenes";
const int Dpi = 96;
const int WarmUps = 3;
const int Renders = 20;

bool isScalar = args.Contains("--scalar");
if (isScalar)
{
    // The switch that RasterBackendOptions reads.
    AppContext.SetData("PowerSharp.Rendering.Raster.ForceSimdWidth", 0);
}

Console.WriteLine($"KERNELS {(isScalar ? "scalar, by request" : Vector128.IsHardwareAccelerated ? "vector128" : "scalar, the runtime has no vectors")}");
switch (args)
{
    case ["hash", ..]:
        HashAll();
        break;
    case ["time", ..]:
        Time(args is [_, "--delay", string delay] ? int.Parse(delay, CultureInfo.InvariantCulture) : 0);
        break;
    default:
        Console.WriteLine("The page has to be opened with ?arg=hash or ?arg=time.");
        return 2;
}

Console.WriteLine("DONE");
return 0;

static void HashAll()
{
    // The settings are those of tools/RegenerateRasterGoldens, whose hashes are compared with these.
    var options = new RasterOptions { Dpi = Dpi, Background = RasterBackground.Page, PixelFormat = RasterPixelFormat.Rgba32 };
    using (var blobs = new BlobStore())
    {
        Hash("typical-slide", TypicalSlideScene.Build(), blobs, options);
    }

    WriteScenes();
    foreach (ConformanceSceneInfo info in ConformanceScenes.ReadManifest(Scenes).Where(static info => info.Dpis.Contains(Dpi)))
    {
        ConformanceScene scene = ConformanceScenes.Load(Scenes, info.Name);
        using var blobs = new BlobStore();
        foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = blobs.Add(asset.Span);
        }

        Hash(info.Name, scene.List, blobs, options);
    }
}

static void Hash(string name, DisplayList page, BlobStore blobs, RasterOptions options)
{
    using var pictures = new TypicalSlidePictures(new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, Rasterizer = new ManagedRasterBackend(), PlaceholderForUndecodable = false }));
    var required = new RequiredImages(pictures);

    // Every pixel is opaque on the background of the page, so the picture has the bytes of the premultiplied surface.
    using RenderedImage image = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = required }).Render(page, options);
    required.ThrowIfAnyFailed(name);
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    for (int y = 0; y < image.Height; y++)
    {
        hash.AppendData(image.Pixels.GetRowSpan(y));
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"HASH {Dpi}/{name} {Convert.ToHexStringLower(hash.GetHashAndReset())}"));
}

static void Time(int delay)
{
    DisplayList page = TypicalSlideScene.Build();
    using var blobs = new BlobStore();
    using var pictures = new TypicalSlidePictures(new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, PlaceholderForUndecodable = false }));
    var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = pictures });
    var options = new RasterOptions { Width = 1920 };
    for (int i = 0; i < WarmUps + Renders; i++)
    {
        long start = Stopwatch.GetTimestamp();
        using (backend.Render(page, options))
        {
            Thread.Sleep(delay);
        }

        double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{(i < WarmUps ? "WARM-UP" : "TIME")} {time:F3}"));
    }
}

static void WriteScenes()
{
    Assembly assembly = typeof(ConformanceScenes).Assembly;
    foreach (string name in assembly.GetManifestResourceNames().Where(static name => name.StartsWith("scenes/", StringComparison.Ordinal)))
    {
        string path = "/" + name;
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using Stream resource = assembly.GetManifestResourceStream(name)!;
        using FileStream file = File.Create(path);
        resource.CopyTo(file);
    }
}
