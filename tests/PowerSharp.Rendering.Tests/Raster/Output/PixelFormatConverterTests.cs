// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-300")]
[Requirement("FR-RAS-301")]
public sealed class PixelFormatConverterTests
{
    private static byte[] Convert(ArraySurface surface, PixelFormat format, bool opaque)
    {
        using RasterImage image = PixelFormatConverter.Convert(surface, format, opaque, 96, 96, null, CancellationToken.None);
        return OutputPages.Bytes(image);
    }

    [TestMethod]
    public void Rgba32_UnpremultipliesEveryPairWithRounding()
    {
        var surface = new ArraySurface(256, 256);
        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c <= a; c++)
            {
                int o = ((a * 256) + c) * 4;
                (surface.Bytes[o], surface.Bytes[o + 2], surface.Bytes[o + 3]) = ((byte)c, (byte)a, (byte)a);
            }
        }

        byte[] straight = Convert(surface, PixelFormat.Rgba32, opaque: false);

        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c <= a; c++)
            {
                int o = ((a * 256) + c) * 4;
                int expected = a == 0 ? 0 : System.Math.Min(255, ((c * 255) + (a / 2)) / a);
                Assert.AreEqual((expected, 0, a == 0 ? 0 : 255, a), (straight[o], straight[o + 1], straight[o + 2], straight[o + 3]), $"{c} at alpha {a}");
            }
        }
    }

    [TestMethod]
    public void Gray8_OfThePrimariesAndMidGrey()
    {
        // (77 x 255 + 128) >> 8 = 77, (150 x 255 + 128) >> 8 = 149, (29 x 255 + 128) >> 8 = 29.
        var surface = ArraySurface.Of(5, 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 128, 128, 128, 255, 255, 255, 255, 255);
        CollectionAssert.AreEqual(new byte[] { 77, 149, 29, 128, 255 }, Convert(surface, PixelFormat.Gray8, opaque: true));
    }

    [TestMethod]
    public void Rgb24_OfAFlattenedTransparentSurface_IsWhite()
    {
        var surface = new ArraySurface(2, 1);
        Assert.IsTrue(AlphaFlattener.Flatten(surface, new Primitives.Colors.Rgba32(255, 255, 255, 255)));
        Assert.IsFalse(AlphaFlattener.Flatten(surface, new Primitives.Colors.Rgba32(0, 0, 0, 255)), "It is opaque now.");
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255, 255, 255 }, Convert(surface, PixelFormat.Rgb24, opaque: true));
    }

    [TestMethod]
    public void TheResolution_IsKept()
    {
        using RasterImage image = PixelFormatConverter.Convert(new ArraySurface(1, 1), PixelFormat.Rgba32, false, 150, 75, null, CancellationToken.None);
        Assert.AreEqual((150.0, 75.0), (image.DpiX, image.DpiY));
    }

    // Widths with and without a rest after the vectors, rows with full alpha and without, and threads.
    [TestMethod]
    [Requirement("NFR-NAT-005")]
    [DataRow(7, 5, 1)]
    [DataRow(64, 9, 1)]
    [DataRow(1040, 1100, 4)]
    public void Finish_GivesWhatConvertGives(int width, int height, int threads)
    {
        foreach (PixelFormat format in (PixelFormat[])[PixelFormat.Rgba32, PixelFormat.Rgba32Premultiplied, PixelFormat.Rgb24])
        {
            foreach (bool keepsBuffer in (bool[])[false, true])
            {
                ArraySurface surface = Mixed(width, height);
                byte[] expected = Convert(surface, format, opaque: false);
                var giving = new GivingSurface(surface, threads, keepsBuffer);

                using (RasterImage image = PixelFormatConverter.Finish(giving, format, opaque: false, 150, 75, null, CancellationToken.None))
                {
                    CollectionAssert.AreEqual(expected, OutputPages.Bytes(image));
                    Assert.AreEqual((width, height, format, 150.0, 75.0), (image.Width, image.Height, image.PixelFormat, image.DpiX, image.DpiY));
                    Assert.IsFalse(giving.IsReturned);
                }

                Assert.AreEqual(!keepsBuffer && format != PixelFormat.Rgb24, giving.IsReturned, "The image gives the buffer back.");
            }
        }
    }

    [TestMethod]
    public void Finish_WhenTheBudgetRefuses_GivesTheBufferBack()
    {
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = 1000, MaxDuration = null };
        using var budget = new ResourceBudget(limits, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        var surface = new GivingSurface(Mixed(64, 64), 1, keepsBuffer: false);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => PixelFormatConverter.Finish(surface, PixelFormat.Rgba32, opaque: false, 96, 96, budget, CancellationToken.None));
        Assert.IsTrue(surface.IsReturned);
    }

    [TestMethod]
    [Requirement("FR-RAS-283")]
    public void Flatten_FindsOneTranslucentPixelAnywhere()
    {
        const int Width = 37;
        for (int x = 0; x < Width; x++)
        {
            var surface = new ArraySurface(Width, 1);
            surface.Bytes.AsSpan().Fill(255);
            surface.Bytes.AsSpan(x * 4, 4).Fill(100);

            Assert.IsTrue(AlphaFlattener.Flatten(surface, new Primitives.Colors.Rgba32(0, 0, 0, 255)));

            CollectionAssert.AreEqual(new byte[] { 100, 100, 100, 255 }, surface.Bytes.AsSpan(x * 4, 4).ToArray());
            Assert.AreEqual(-1, surface.Bytes.AsSpan((x + 1) * 4).IndexOfAnyExcept((byte)255));
        }
    }

    // Every other row has full alpha.
    private static ArraySurface Mixed(int width, int height)
    {
        var surface = new ArraySurface(width, height);
        for (int i = 0; i < width * height; i++)
        {
            byte alpha = (i / width) % 2 == 0 ? (byte)255 : (byte)(i * 7);
            (surface.Bytes[i * 4], surface.Bytes[(i * 4) + 1], surface.Bytes[(i * 4) + 2], surface.Bytes[(i * 4) + 3]) = ((byte)(i % (alpha + 1)), 0, alpha, alpha);
        }

        return surface;
    }

    private sealed class GivingSurface(ArraySurface pixels, int threads, bool keepsBuffer) : IRasterSurface, IThreadedSurface, IHandoverSurface, IMemoryOwner<byte>
    {
        internal bool IsReturned { get; private set; }

        public int Width => pixels.Width;

        public int Height => pixels.Height;

        public int Threads => threads;

        public Memory<byte> Memory => pixels.Bytes;

        public void AllowThreads(int most)
        {
        }

        public void ForRows(Action<int, int> work, CancellationToken ct)
        {
            _ = Parallel.For(0, threads, new ParallelOptions { CancellationToken = ct }, i => work(Height * i / threads, Height * (i + 1) / threads));
        }

        public Span<byte> GetRow(int y)
        {
            return pixels.GetRow(y);
        }

        public IMemoryOwner<byte>? HandOver(int stride)
        {
            Assert.AreEqual(Width * 4, stride);
            return keepsBuffer ? null : this;
        }

        public void Dispose()
        {
            IsReturned = true;
        }
    }
}
