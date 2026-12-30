// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>What the step <c>native-render</c> expects of the platform.</summary>
internal enum NativeCoreUse
{
    /// <summary>The app has the library, so the core has to draw.</summary>
    Needed,

    /// <summary>There is no library for the platform, so the managed rasterizer has to draw and say why.</summary>
    Absent,
}

/// <summary>
/// The step <c>native-render</c> (T26.17.05, TR-NAT-008, T02.07.06): the native core draws the last slide of the saved deck, with text, a table and a picture,, and the picture is that of the managed rasterizer within the tolerance
/// of spec 03 section 7. A core that is missing, does not load or cannot draw the slide leaves a diagnostic (PS2601 to PS2605) and fails the step.
/// </summary>
internal static class NativeRenderStep
{
    private const int Width = 960;

    // Spec 03 section 7: at least 99.9 % of the pixels differ by at most 2 in each channel, and none by more than 16.
    private const double LeastShare = 0.999;
    private const int Near = 2;
    private const int Most = 16;

    /// <summary>Creates the step.</summary>
    /// <param name="state">The deck that <see cref="DocumentSteps"/> saved.</param>
    /// <param name="use">What the platform has.</param>
    /// <returns>The step.</returns>
    internal static SmokeStep Create(DocumentState state, NativeCoreUse use)
    {
        return new SmokeStep("native-render", host => Run(state, use, host));
    }

    private static void Run(DocumentState state, NativeCoreUse use, ISmokeHost host)
    {
        NativeCoreStatus core = NativeRenderCore.Status;
        // PS2605 says that the gate has not switched the core on for this platform, which the mode Prefer does not ask for.
        string found = string.Join(" ", core.Diagnostics.Where(static diagnostic => diagnostic.Code.Value != "PS2605").Select(static diagnostic => $"{diagnostic.Code.Value}: {diagnostic.Message}"));
        SmokeFailureException.ThrowUnless(core.Loaded == (use == NativeCoreUse.Needed), core.Loaded ? "The native core is there, and none was expected." : "The native core is not there. " + found);
        SmokeFailureException.ThrowUnless((found.Length == 0) == core.Loaded, core.Loaded ? "The native core reports " + found : "The missing native core is not reported.");

        using Presentation presentation = SmokeFont.Load(host, state.Saved!);
        RasterBackendRegistry backends = RasterBackendRegistry.ManagedOnly.WithNative(NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer)));
        var options = new RasterOptions { Width = Width, Backend = RasterBackendKind.Native, BackendOptions = new RasterBackendOptions { Backends = backends } };
        var fonts = new RenderOptions { Fonts = SmokeFont.Options(host) };
        Slide slide = presentation.Slides[presentation.Slides.Count - 1];
        using RenderedImage image = slide.RenderToImage(options, fonts);
        RasterBackendKind expected = core.Loaded ? RasterBackendKind.Native : RasterBackendKind.Managed;
        SmokeFailureException.ThrowUnless(image.Backend == expected, $"The slide was drawn by {image.Backend} and not by {expected} ({image.BackendFallback?.Value}).");

        using RenderedImage managed = slide.RenderToImage(new RasterOptions { Width = Width, Backend = RasterBackendKind.Managed }, fonts);
        Compare(image.Pixels, managed.Pixels);
        host.WriteLine(core.Loaded ? $"The native core {core.Version} drew the slide." : "The managed rasterizer drew the slide.");
    }

    private static void Compare(RasterImage actual, RasterImage expected)
    {
        SmokeFailureException.ThrowUnless(
            actual.Width == expected.Width && actual.Height == expected.Height && actual.PixelFormat == expected.PixelFormat,
            $"The pictures are {actual.Width} x {actual.Height} {actual.PixelFormat} and {expected.Width} x {expected.Height} {expected.PixelFormat}.");
        int size = actual.PixelFormat.GetBitsPerPixel() / 8;
        int near = 0;
        int largest = 0;
        int ink = 0;
        ReadOnlySpan<byte> background = expected.GetRowSpan(0)[..size];
        for (int row = 0; row < actual.Height; row++)
        {
            ReadOnlySpan<byte> left = actual.GetRowSpan(row);
            ReadOnlySpan<byte> right = expected.GetRowSpan(row);
            for (int column = 0; column < actual.Width; column++)
            {
                int difference = 0;
                for (int channel = column * size; channel < (column + 1) * size; channel++)
                {
                    difference = Math.Max(difference, Math.Abs(left[channel] - right[channel]));
                }

                near += difference <= Near ? 1 : 0;
                largest = Math.Max(largest, difference);
                ink += right.Slice(column * size, size).SequenceEqual(background) ? 0 : 1;
            }
        }

        int pixels = actual.Width * actual.Height;
        SmokeFailureException.ThrowUnless(ink > 0, "The slide is empty, so the pictures show nothing.");
        SmokeFailureException.ThrowUnless(
            near >= pixels * LeastShare && largest <= Most,
            string.Create(CultureInfo.InvariantCulture, $"The pictures of the two rasterizers differ: {(double)near / pixels:P3} of the pixels by at most {Near}, the largest difference is {largest}."));
    }
}
