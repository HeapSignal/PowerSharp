// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Draws each slide with the managed rasterizer and with the native core, and compares the pixels. Pass the path of the library when it is not
// beside the program: dotnet run -c Release -- ../../native/target/release/libpowersharp_render.so
// Standard output is the same on every computer. What depends on the computer, the status of the core and what drew a slide, goes to standard error.
// Without the library the managed rasterizer draws both pictures, so the sample works everywhere.
string? libraryPath = args.Length > 0 ? Path.GetFullPath(args[0]) : null;
using Presentation presentation = BuildDeck();
var native = new NativeBackendOptions(NativeMode.Prefer, libraryPath, MaxThreads: 4, MemoryBudgetBytes: 256L << 20);
IRasterBackendFactory factory = NativeRenderCore.CreateFactory(native);
var withCore = new RasterOptions
{
    Width = 1280,
    Backend = RasterBackendKind.Auto,
    BackendOptions = RasterBackendOptions.Default with { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) },
};
var managedOnly = new RasterOptions { Width = 1280, Backend = RasterBackendKind.Managed };

// The first question loads the library, so the factory is asked before the status: it knows the path.
string answer = factory.IsAvailable ? "The core is there." : "No core: " + factory.UnavailableReason;
Console.Error.WriteLine(answer);
NativeCoreStatus status = NativeRenderCore.Status;
Console.Error.WriteLine($"Loaded {status.Loaded}, version {status.Version}, ABI {status.AbiMajor}.{status.AbiMinor}, on by default {status.EnabledByGate}");
foreach (Diagnostic diagnostic in status.Diagnostics)
{
    Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
}

bool same = true;
int number = 0;
foreach (Slide slide in presentation.Slides)
{
    number++;
    using RenderedImage expected = slide.RenderToImage(managedOnly);
    using RenderedImage actual = slide.RenderToImage(withCore);
    Console.Error.WriteLine($"Slide {number} was drawn by {actual.Backend}. {actual.BackendFallback}");
    bool isWithin = IsWithinTolerance(expected, actual);
    same &= isWithin;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"slide {number}: {actual.Width} x {actual.Height}, {(isWithin ? "the same picture from both" : "DIFFERENT PICTURES")}"));
}

return same ? 0 : 1;

// The tolerance of the project: 99.9 percent of the pixels differ by at most 2 of 255 in each channel, and none by more than 16.
static bool IsWithinTolerance(RenderedImage expected, RenderedImage actual)
{
    long above = 0;
    for (int y = 0; y < expected.Height; y++)
    {
        ReadOnlySpan<byte> left = expected.Pixels.GetRowSpan(y);
        ReadOnlySpan<byte> right = actual.Pixels.GetRowSpan(y);
        for (int x = 0; x < expected.Width * 4; x += 4)
        {
            int largest = 0;
            for (int channel = 0; channel < 4; channel++)
            {
                largest = Math.Max(largest, Math.Abs(left[x + channel] - right[x + channel]));
            }

            if (largest > 16)
            {
                return false;
            }

            above += largest > 2 ? 1 : 0;
        }
    }

    return above * 1000 <= (long)expected.Width * expected.Height;
}

// No text, so that the pictures do not depend on the fonts of the computer.
static Presentation BuildDeck()
{
    var presentation = Presentation.Create();
    foreach (PresetShape preset in (PresetShape[])[PresetShape.RoundRectangle, PresetShape.Sun, PresetShape.Cloud])
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var bounds = new Rect2D(Length.FromInches(2), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(preset, bounds);
        shape.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(30), new GradientStop(Ratio.Zero, ColorSpec.FromScheme(ThemeColorName.Accent1)), new GradientStop(Ratio.One, ColorSpec.FromScheme(ThemeColorName.Accent4)));
        shape.Format.Effects = new EffectList(OuterShadow: OuterShadow.Default(ColorSpec.FromScheme(ThemeColorName.Dark1)));
    }

    return presentation;
}
