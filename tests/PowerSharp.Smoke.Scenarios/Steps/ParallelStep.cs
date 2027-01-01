// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Export.Pdf;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// Step <c>parallel</c> (T35.08.02, NFR-NFR-124): what runs on several threads elsewhere gives the bytes of every other runtime where there is only one thread, as in a browser. The deck has no
/// text, because a browser has no fonts, and nothing is compressed. The TIFF file itself is not compared: it names the version of the library, which is another one in each build on GitHub.
/// </summary>
internal static class ParallelStep
{
    private const int Degree = 4;
    private const int Slides = 6;
    private const string ExpectedPixels = "8743A8225726C6B80019B645CC10958AC58A28A26645DFC905E182F24949AD4A";
    private const string ExpectedPdf = "7D367AF5F2FFAB914E528CAFF2AEF352EDA4F8D1DFCE435307DE0E91F421A27A";

    internal static SmokeStep Create()
    {
        return new SmokeStep("parallel", static _ =>
        {
            using Presentation deck = CreateDeck();
            var render = new RenderOptions { MaxDegreeOfParallelism = Degree };
            Check("pages", HashOfPixels(deck, render), ExpectedPixels);
            Check("PDF file", HashOfPdf(deck, render), ExpectedPdf);
        });
    }

    private static void Check(string what, string actual, string expected)
    {
        SmokeFailureException.ThrowUnless(actual == expected, $"The hash of the {what} is {actual}, expected {expected}.");
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < Slides; i++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[^1]);
            for (int j = 0; j <= i; j++)
            {
                _ = slide.Shapes.Shapes.AddGeometry(
                    (PresetShape)(((i * 7) + j) % 20),
                    new Rect2D(Length.FromPoints(40 + (90 * j)), Length.FromPoints(60 + (40 * i)), Length.FromPoints(80), Length.FromPoints(60)));
            }
        }

        return deck;
    }

    private static string HashOfPixels(Presentation deck, RenderOptions render)
    {
        using var file = new MemoryStream();
        deck.SaveAsTiff(file, new TiffExportOptions { Compression = TiffOutputCompression.None, Raster = new RasterOptions { Format = RasterFormat.Tiff, Dpi = 48f }, Render = render });
        byte[] data = file.ToArray();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int i = 0; i < Slides; i++)
        {
            using var page = RasterImage.Decode(data, new DecodeOptions { FrameIndex = i, PreferredFormat = PixelFormat.Rgba32 });
            for (int y = 0; y < page.Height; y++)
            {
                hash.AppendData(page.GetRowSpan(y)[..(4 * page.Width)]);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string HashOfPdf(Presentation deck, RenderOptions render)
    {
        // Without the version of the library and the date of the presentation, which are not the same tomorrow.
        var date = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var metadata = new PdfMetadataOptions { Creator = "smoke", Producer = "smoke", Created = date, Modified = date, DocumentId = Guid.Empty };
        using var pdf = new MemoryStream();
        _ = deck.SaveAsPdf(pdf, new PdfExportOptions { Rendering = render, Metadata = metadata, Compression = new PdfCompressionOptions { ContentStreams = PdfStreamCompression.None, ObjectStreams = false } });
        return Convert.ToHexString(SHA256.HashData(pdf.ToArray()));
    }
}
