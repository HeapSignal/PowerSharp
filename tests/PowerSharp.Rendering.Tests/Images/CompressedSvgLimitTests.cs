// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>Compressed SVG images are read within the limits of their presentation, also outside of an export (FR-IMG-500).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-500")]
public sealed class CompressedSvgLimitTests
{
    private const string Red = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10' fill='#f00'/></svg>";

    [TestMethod]
    [DataRow("fallback")]
    [DataRow("colors")]
    [DataRow("check")]
    [DataRow("shapes")]
    public void Image_HasTheLimitsOfThePresentation(string use)
    {
        using var deck = new CompressionDeck();
        var service = new ImageProcessingService();
        PresentationImage image = deck.Presentation.Images.Add(new MemoryStream(Compress(Red)));
        Assert.AreEqual(0x1F, image.ReadAllBytes().Span[0]);

        Use();
        deck.Presentation.Slides.Limits = new ResourceLimits { MaxTotalUncompressedBytes = Red.Length - 1 };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(Use);

        void Use()
        {
            _ = use switch
            {
                "fallback" => service.RenderSvgFallback(image, 10, 10, default),
                "colors" => service.GetDominantColors(image, 1, default),
                "check" => service.For<IImageProcessingService>(deck.Presentation).ValidateDecodable(image.ReadAllBytes(), default),
                _ => (object?)service.ConvertSvgToShapes(image, deck.Slide.Shapes.Shapes, new Rect2D(default, default, new Length(95_250), new Length(95_250)), RelativeRect.None, false, default),
            };
        }
    }

    /// <summary>The pictures in an image share its limits: the second of two is left out when there is room for one.</summary>
    [TestMethod]
    [DataRow(3, 255)]
    [DataRow(1, 0)]
    public void ImagesInAnImage_ShareTheLimits(int room, int alpha)
    {
        string inner = "data:image/svg+xml;base64," + Convert.ToBase64String(Compress(Red));
        string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='20' height='10'>"
            + Picture(0) + Picture(10) + "</svg>";

        using RasterImage drawn = SvgFallbackRenderer.Draw(
            Encoding.UTF8.GetBytes(svg), 20, 10, null, ImageDecoderSet.Default, new ResourceLimits { MaxTotalUncompressedBytes = (Red.Length * room) + 10 }, default);

        Assert.AreEqual(255, drawn.GetRowSpan(5)[(4 * 5) + 3]);
        Assert.AreEqual(alpha, drawn.GetRowSpan(5)[(4 * 15) + 3]);

        string Picture(int x)
        {
            return $"<image x='{x}' width='10' height='10' href='{inner}#{x}'/>";
        }
    }

    private static byte[] Compress(string svg)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(svg));
        }

        return stream.ToArray();
    }
}
