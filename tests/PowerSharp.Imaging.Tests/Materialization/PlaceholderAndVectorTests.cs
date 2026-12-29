// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization;

/// <summary>T14.15.06: the placeholder of an undecodable image, vector images on explicit request, animation times and orientation.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PlaceholderAndVectorTests
{
    [TestMethod]
    [Requirement("FR-IMG-635")]
    [Requirement("RR-IMG-040")]
    [DataRow(1, 1)]
    [DataRow(16, 16)]
    [DataRow(40, 24)]
    [DataRow(200, 80)]
    public void AnUndecodableImage_IsThePlaceholderOfTheRequestedSize(int width, int height)
    {
        using var store = new BlobStore();
        var sink = new Sink();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Diagnostics = sink });
        var image = ImageResource.CreateRaster(store.Add("no image"u8), Graphics.Images.ImageFormat.Png, new Size2I(2, 2));

        using MaterializedImage result = materializer.Materialize(image, new Size2I(width, height));

        Assert.AreEqual(new Size2I(width, height), result.Size);
        Assert.Contains("PS1406", sink.Codes);
        for (int x = 0; x < width; x++)
        {
            Assert.AreEqual(0xA6, result.Pixels[x * 4], "top border");
            Assert.AreEqual(0xA6, result.Pixels[((height - 1) * result.Stride) + (x * 4)], "bottom border");
        }

        if (width >= 16 && height >= 16)
        {
            Assert.AreEqual(0xF2, result.Pixels[result.Stride + 4], "fill");

            // The icon is a quarter of the shorter side around the centre, so nothing but the fill lies outside that square.
            double half = Math.Min(width, height) / 8.0;
            bool drawn = false;
            for (int y = 1; y < height - 1; y++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    byte value = result.Pixels[(y * result.Stride) + (x * 4)];
                    bool near = Math.Abs(x + 0.5 - (width / 2.0)) <= half + 1 && Math.Abs(y + 0.5 - (height / 2.0)) <= half + 1;
                    Assert.IsTrue(near || value == 0xF2, $"{x},{y}");
                    drawn |= value != 0xF2;
                }
            }

            Assert.IsTrue(drawn);
        }
    }

    /// <summary>The gray of each pixel is the share of its 16 samples that lie in a piece of the icon, each sample tested on its own here.</summary>
    [TestMethod]
    [Requirement("RR-IMG-040")]
    [DataRow(3, 3)]
    [DataRow(16, 16)]
    [DataRow(41, 23)]
    [DataRow(150, 333)]
    public void ThePlaceholder_HasTheIconOfEverySample(int width, int height)
    {
        using var budget = new ResourceBudget(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        double side = Math.Min(width, height) / 4.0;

        using MaterializedImage result = MissingImagePlaceholder.Create(new Size2I(width, height), budget);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int inside = 0;
                for (int i = 0; i < 16; i++)
                {
                    inside += IsInIcon((x + (((i % 4) + 0.5) / 4) - ((width - side) / 2)) / side, (y + (((i / 4) + 0.5) / 4) - ((height - side) / 2)) / side) ? 1 : 0;
                }

                double coverage = x == 0 || y == 0 || x == width - 1 || y == height - 1 ? 1 : inside / 16.0;
                byte gray = (byte)Math.Round(0xF2 + ((0xA6 - 0xF2) * coverage), MidpointRounding.ToEven);
                CollectionAssert.AreEqual(new byte[] { gray, gray, gray, 255 }, result.Pixels.Slice((y * result.Stride) + (x * 4), 4).ToArray(), $"{x},{y}");
            }
        }
    }

    // The even-odd rule, edge by edge.
    private static bool IsInIcon(double x, double y)
    {
        foreach ((int first, int count) in MissingImagePlaceholder.Pieces)
        {
            bool isInside = false;
            for (int i = 0; i < count; i++)
            {
                System.Numerics.Vector2 a = MissingImagePlaceholder.Icon[first + i];
                System.Numerics.Vector2 b = MissingImagePlaceholder.Icon[first + ((i + count - 1) % count)];
                isInside ^= a.Y > y != b.Y > y && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X;
            }

            if (isInside)
            {
                return true;
            }
        }

        return false;
    }

    [TestMethod]
    [Requirement("FR-IMG-636")]
    public void AVectorImage_IsRasterizedOnlyOnRequest()
    {
        using var store = new BlobStore();
        var rasterizer = new Counting();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Rasterizer = rasterizer });
        var recorder = new DisplayListBuilder(new SizeF(10, 10));
        DisplayList content = recorder.Build();
        var vector = ImageResource.CreateVector(store.Add("<svg/>"u8), Graphics.Images.ImageFormat.Svg, new SubListId(0), new SizeF(10, 10));

        _ = Assert.ThrowsExactly<NotSupportedException>(() => materializer.Materialize(vector, new Size2I(4, 4)));
        Assert.AreEqual(0, rasterizer.Calls);

        using MaterializedImage result = materializer.MaterializeVector(content, new Size2I(4, 3));
        Assert.AreEqual(1, rasterizer.Calls);
        Assert.AreEqual(new Size2I(4, 3), result.Size);
    }

    [TestMethod]
    [Requirement("RR-IMG-021")]
    [DataRow(0, 0)]
    [DataRow(99, 0)]
    [DataRow(100, 1)]
    [DataRow(349, 1)]
    [DataRow(350, 2)]
    [DataRow(450, 0)]
    public void FrameAtATime_FollowsTheDelaysAndRepeats(int milliseconds, int expected)
    {
        // Frames of 100, 250 and 100 ms (the zero delay), without end.
        var metadata = new ImageMetadata { FrameDelays = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250), TimeSpan.Zero] };
        Assert.AreEqual(expected, ImageMaterializer.FrameAt(metadata, TimeSpan.FromMilliseconds(milliseconds)));
    }

    [TestMethod]
    [Requirement("RR-IMG-021")]
    public void FrameAtATime_AfterTheLastRepetition_IsTheLastFrame()
    {
        var metadata = new ImageMetadata { FrameDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)], LoopCount = 1 };
        Assert.AreEqual(1, ImageMaterializer.FrameAt(metadata, TimeSpan.FromSeconds(5)));
    }

    private sealed class Sink : IDiagnosticsSink
    {
        public List<string> Codes { get; } = [];

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            Codes.Add(diagnostic.Code.ToString());
            return DiagnosticAction.Continue;
        }
    }

    private sealed class Counting : IDisplayListRasterizer
    {
        public int Calls { get; private set; }

        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            Calls++;
            return RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        }
    }
}
