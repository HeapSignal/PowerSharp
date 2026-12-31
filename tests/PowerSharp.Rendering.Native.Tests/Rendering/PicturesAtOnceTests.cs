// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>The pictures of a page are decoded at the same time, and nobody can tell from what comes out: both backends, with one thread and with several.</summary>
[TestClass]
[DoNotParallelize] // Resource: the process-wide ForceSequential AppContext switch.
[TestCategory(TestCategories.Unit)]
public sealed class PicturesAtOnceTests
{
    private const int Side = 160;
    private const int Pictures = 6;

    [TestMethod]
    [DataRow(RasterBackendKind.Managed)]
    [DataRow(RasterBackendKind.Native)]
    [Timeout(TestTimeouts.Slow)] // 21 pages with six pictures each: 1.5 s on a fast computer, more than 10 s on a slow runner.
    public void Threads_ChangeNothing(RasterBackendKind backend)
    {
        Outcome one = Draw(backend, threads: 1, damaged: false);
        Assert.IsTrue(one.Pixels.AsSpan().ContainsAnyExcept((byte)0));
        Assert.IsEmpty(one.Diagnostics);
        for (int run = 0; run < 20; run++)
        {
            AssertSame(one, Draw(backend, 2 + (run % 7), damaged: false));
        }
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Managed)]
    [DataRow(RasterBackendKind.Native)]
    public void DamagedPictures_AreReportedInTheSameOrder(RasterBackendKind backend)
    {
        Outcome one = Draw(backend, threads: 1, damaged: true);
        Assert.IsGreaterThan(1, one.Diagnostics.Length, "A cut picture and one that is none have to be reported.");
        for (int run = 0; run < 20; run++)
        {
            AssertSame(one, Draw(backend, 2 + (run % 7), damaged: true));
        }
    }

    [TestMethod]
    public void BothBackends_DrawTheSame()
    {
        Outcome managed = Draw(RasterBackendKind.Managed, threads: 4, damaged: false);
        CollectionAssert.AreEqual(managed.Pixels, Draw(RasterBackendKind.Native, threads: 4, damaged: false).Pixels);
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Managed)]
    [DataRow(RasterBackendKind.Native)]
    public void ACancelledPage_ThrowsAndLeavesNoWork(RasterBackendKind backend)
    {
        if (backend == RasterBackendKind.Native)
        {
            // Without the library the test has no result; inside of the assertion that would be a wrong exception.
            _ = NativeBuild.ApiOrInconclusive();
        }

        for (int run = 0; run < 20; run++)
        {
            using var source = new CancellationTokenSource();
            // The sink hears of the damaged second picture while helpers are at the others.
            var sink = new CallbackSink(source.Cancel);
            Assert.ThrowsExactly<OperationCanceledException>(() => Draw(backend, threads: 4, damaged: true, sink, cancellation: source.Token));
        }
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Managed)]
    [DataRow(RasterBackendKind.Native)]
    public void ForcedSequential_DrawsTheSame(RasterBackendKind backend)
    {
        Outcome one = Draw(backend, threads: 1, damaged: false);
        AppContext.SetSwitch("PowerSharp.Threading.ForceSequential", true);
        try
        {
            AssertSame(one, Draw(backend, threads: 4, damaged: false));
        }
        finally
        {
            AppContext.SetSwitch("PowerSharp.Threading.ForceSequential", false);
        }
    }

    // The buffers that the materializer hands out are charged to its budget by the thread of the page, one request after the other.
    [TestMethod]
    public void AMaterializerWithABudget_IsNotReadAhead()
    {
        Outcome one = Draw(RasterBackendKind.Managed, threads: 1, damaged: false, ownBudget: true);
        AssertSame(one, Draw(RasterBackendKind.Managed, threads: 4, damaged: false, ownBudget: true));
    }

    private static void AssertSame(Outcome expected, Outcome actual)
    {
        CollectionAssert.AreEqual(expected.Pixels, actual.Pixels);
        CollectionAssert.AreEqual(expected.Diagnostics, actual.Diagnostics);
        Assert.AreEqual(expected.Hits, actual.Hits);
        Assert.AreEqual(expected.Misses, actual.Misses);
        Assert.AreEqual(expected.ResidentBytes, actual.ResidentBytes);
    }

    private static Outcome Draw(RasterBackendKind backend, int threads, bool damaged, IDiagnosticsSink? sink = null, bool ownBudget = false, CancellationToken cancellation = default)
    {
        using var store = new BlobStore();
        var collected = new CollectingDiagnosticsSink();
        IDiagnosticsSink all = sink ?? collected;
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(all), CancellationToken.None);
        using var cache = new MaterializationCache(
            new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Diagnostics = all, PlaceholderForUndecodable = false, Budget = ownBudget ? budget : null }),
            64 * 1024 * 1024);
        DisplayList page = Page(store, damaged);
        var options = new RasterBackendOptions { ImageMaterializer = cache, Diagnostics = all };
        using IRasterEngine engine = backend == RasterBackendKind.Managed
            ? new ManagedRasterEngine(options)
            : new NativeRasterBackend(new NativeRasterResources(NativeBuild.ApiOrInconclusive()), options, new NativeBackendOptions(NativeMode.Prefer));
        using IRasterSurface surface = engine.RentSurface(Side * 3, Side * 2, budget);
        engine.Draw(page, surface, new RasterDrawParameters { Budget = budget, PictureThreads = threads }, cancellation);
        byte[] pixels = new byte[Side * 3 * Side * 2 * 4];
        for (int y = 0; y < Side * 2; y++)
        {
            surface.GetRow(y)[..(Side * 3 * 4)].CopyTo(pixels.AsSpan(y * Side * 3 * 4));
        }

        return new Outcome(pixels, [.. collected.Diagnostics.Select(static diagnostic => $"{diagnostic.Code} {diagnostic.Message} {diagnostic.Location}")], cache.HitCount, cache.MissCount, cache.ResidentBytes);
    }

    // Six pictures in two rows, the last three in a sub-list that is turned, and the first drawn once more.
    private static DisplayList Page(BlobStore store, bool damaged)
    {
        var builder = new DisplayListBuilder(new SizeF(Side * 3, Side * 2));
        ImageId[] images = [.. Enumerable.Range(0, Pictures).Select(i => builder.AddImage(Picture(store, i, damaged)))];
        for (int i = 0; i < 3; i++)
        {
            builder.DrawImage(images[i], Place(i, 0), new RectangleF(0, 0, 1, 1));
        }

        DisplayListBuilder inner = builder.BeginSubList();
        for (int i = 3; i < Pictures; i++)
        {
            ImageId image = inner.AddImage(Picture(store, i, damaged));
            inner.PushTransform(Matrix3x2.CreateTranslation(0, Side));
            inner.DrawImage(image, Place(i - 3, 0), new RectangleF(0, 0, 1, 1));
            inner.PopTransform();
        }

        SubListId list = inner.EndSubList();
        builder.DrawList(list);
        builder.DrawImage(images[0], Place(1, 0) * Matrix3x2.CreateScale(0.5f), new RectangleF(0, 0, 1, 1));
        return builder.Build();
    }

    private static Matrix3x2 Place(int column, int row)
    {
        return new Matrix3x2(Side - 10, 0, 0, Side - 10, (column * Side) + 5, (row * Side) + 5);
    }

    private static ImageResource Picture(BlobStore store, int index, bool damaged)
    {
        const int Width = 400;
        const int Height = 300;
        using var image = RasterImage.Create(Width, Height, PixelFormat.Rgb24);
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                (row[x * 3], row[(x * 3) + 1], row[(x * 3) + 2]) = ((byte)((x * (index + 1)) + y), (byte)((y * 3) + (index * 40)), (byte)((x ^ y) + index));
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new JpegEncoderOptions(Quality: 85));
        byte[] file = stream.ToArray();
        if (damaged && index is (1 or 4))
        {
            // Cut: the rest is gray, and the decoder says so.
            file = file[..(file.Length / 2)];
        }
        else if (damaged && index == 2)
        {
            file = [.. "no picture at all"u8];
        }

        return ImageResource.CreateRaster(store.Add(file), ImageFormat.Jpeg, new Size2I(Width, Height));
    }

    private sealed record Outcome(byte[] Pixels, string[] Diagnostics, long Hits, long Misses, long ResidentBytes);

    private sealed class CallbackSink(Action report) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            report();
            return DiagnosticAction.Continue;
        }
    }
}
