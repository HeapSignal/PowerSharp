// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization;

/// <summary>When the pictures of a page are decoded at the same time, and what is left of it afterwards. What pages look like is in PicturesAtOnceTests of the native backend.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageReadAheadTests
{
    private const int Side = 200;

    private static readonly Size2I s_target = new(100, 100);

    [TestMethod]
    public void TwoPictures_AreDecodedAtTheSameTime()
    {
        using var store = new BlobStore();
        using var both = new Barrier(2);
        // Each picture opens only when the other one does too. A single thread would wait here until the time is over.
        ImageResource[] images = [.. Enumerable.Range(0, 2).Select(i =>
        {
            byte[] file = Png(i);
            return Resource(store.AddRange(BlobId.Compute(file), () => both.SignalAndWait(TimeSpan.FromSeconds(60)) ? new MemoryStream(file) : throw new TimeoutException(), 0, file.Length));
        })];
        using var cache = new MaterializationCache(new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }), 1 << 24);
        using var ahead = ImageReadAhead.Start(cache, Requests(images), 2, CancellationToken.None);
        Assert.IsNotNull(ahead);

        foreach (ImageResource image in images)
        {
            using MaterializedImage pixels = ahead.Materialize(image, s_target);

            // The cache asks for 128 pixels, and half of the picture has fewer.
            Assert.AreEqual(new Size2I(Side, Side), pixels.Size);
        }

        Assert.AreEqual(2, cache.MissCount);
        Assert.AreEqual(0, cache.HitCount);
    }

    [TestMethod]
    public void PicturesThatNobodyAsksFor_LeaveNothing()
    {
        using var store = new BlobStore();
        ImageResource[] images = [.. Enumerable.Range(0, 5).Select(i => Resource(store.Add(Png(i))))];
        using var cache = new MaterializationCache(new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }), 1 << 24);
        var ahead = ImageReadAhead.Start(cache, Requests(images[..4]), 4, CancellationToken.None);
        Assert.IsNotNull(ahead);
        using (ahead.Materialize(images[4], s_target))
        using (ahead.Materialize(images[1], new Size2I(30, 30)))
        {
            // Neither the picture nor the size was announced.
            Assert.AreEqual(2, cache.MissCount);
        }

        ahead.Dispose();
        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(2, cache.MissCount);
    }

    [TestMethod]
    public void NothingToGain_StartsNothing()
    {
        using var store = new BlobStore();
        ImageResource first = Resource(store.Add(Png(0)));
        ImageResource second = Resource(store.Add(Png(1)));
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store });
        using var cache = new MaterializationCache(materializer, 1 << 24);

        void AssertNone(IImageMaterializer? source, int threads, params ImageResource[] images)
        {
            using var ahead = ImageReadAhead.Start(source, Requests(images), threads, CancellationToken.None);
            Assert.IsNull(ahead);
        }

        AssertNone(cache, 1, first, second);
        AssertNone(cache, 4, first);
        AssertNone(cache, 4, first, first);
        AssertNone(null, 4, first, second);
        AssertNone(materializer, 4, first, second);

        // Pictures of a few pixels, and one that would take more memory than waiting pictures may.
        AssertNone(cache, 4, first, Resource(second.Source, 100, 100));
        AssertNone(cache, 4, first, Resource(second.Source, 8192, 4096));

        // The budget of the caller is charged in the order of the requests, and its paints belong to the page.
        using var budget = new ResourceBudget(ResourceLimits.Server, new(new Primitives.Diagnostics.CollectingDiagnosticsSink()), CancellationToken.None);
        using var budgeted = new MaterializationCache(new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Budget = budget }), 1 << 24);
        AssertNone(budgeted, 4, first, second);
        using var painted = new MaterializationCache(new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, OverlayPaint = static (_, _) => null }), 1 << 24);
        AssertNone(painted, 4, first, second);

        using (cache.Materialize(first, s_target))
        {
            AssertNone(cache, 4, first, second);
        }
    }

    private static IReadOnlyList<(ImageResource Image, Size2I Target)> Requests(ImageResource[] images)
    {
        return [.. images.Select(static image => (image, s_target))];
    }

    private static ImageResource Resource(BlobId id, int width = Side, int height = Side)
    {
        return ImageResource.CreateRaster(id, Graphics.Images.ImageFormat.Png, new Size2I(width, height));
    }

    private static byte[] Png(int index)
    {
        using var image = RasterImage.Create(Side, Side, PixelFormat.Rgb24);
        for (int y = 0; y < Side; y++)
        {
            image.GetRowSpan(y).Fill((byte)(y + (index * 20)));
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }
}
