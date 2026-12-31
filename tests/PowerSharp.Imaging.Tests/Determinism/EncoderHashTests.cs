// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Determinism;

/// <summary>
/// A fixed set of pictures through every encoder (T14.28.03, NFR-IMG-010, TR-IMG-021). The weekly job <c>determinism</c> runs this test on each Tier 1 RID with <c>POWERSHARP_DETERMINISM_HASHES</c>,
/// and <c>tools/determinism/CompareHashes.cs</c> compares the hashes. PNG and Deflate are among them: they may change with the version of the runtime, which is the same on all legs of a run, so
/// <c>CodecGoldenTests</c> cannot have a committed hash of them, and this comparison is the one that covers them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMG-010")]
[Requirement("TR-IMG-021")]
public sealed class EncoderHashTests
{
    private static readonly (string Name, EncoderOptions Options)[] s_encoders =
    [
        ("png", new PngEncoderOptions()),
        ("png-rgba", new PngEncoderOptions(ColorMode: PngColorMode.Rgba)),
        ("tiff-deflate", new TiffEncoderOptions(TiffCompression.Deflate)),
        ("tiff-lzw", new TiffEncoderOptions(TiffCompression.Lzw)),
        ("tiff-packbits", new TiffEncoderOptions(TiffCompression.PackBits)),
        ("tiff-none", new TiffEncoderOptions(TiffCompression.None)),
        ("bmp-24", new BmpEncoderOptions(BmpBitsPerPixel.Bpp24)),
        ("gif", new GifEncoderOptions()),
        ("jpeg-444", new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv444)),
        ("jpeg-420", new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv420)),
        ("webp", new WebPEncoderOptions()),
    ];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // Every encoder writes four pictures twice.
    public async Task Encoders_WriteTheSameBytesAgain_AndTheirHashesWhenAsked()
    {
        List<string> lines = [];
        foreach ((string picture, Func<int, int, (int R, int G, int B, int A)> pixel) in Pictures())
        {
            foreach ((string encoder, EncoderOptions options) in s_encoders)
            {
                string hash = Hash(pixel, options);
                Assert.AreEqual(hash, Hash(pixel, options), encoder + ", " + picture);
                lines.Add("encoder-" + encoder + "\t" + picture + "\t" + hash);
            }
        }

        Assert.HasCount(4 * s_encoders.Length, lines);
        if (Environment.GetEnvironmentVariable("POWERSHARP_DETERMINISM_HASHES") is { Length: > 0 } file)
        {
            // The conformance tests write the file first; see .github/workflows/weekly.yml.
            await File.AppendAllLinesAsync(file, lines, CancellationToken.None);
        }
    }

    // Whole numbers only, so that the pictures themselves are the same everywhere. The sizes are no multiple of a block.
    private static IEnumerable<(string Name, Func<int, int, (int R, int G, int B, int A)> Pixel)> Pictures()
    {
        yield return ("gradient", static (x, y) => (x & 255, y & 255, (x + y) & 255, 255));
        yield return ("few-colours", static (x, y) => ((x / 16 % 4) * 85, (y / 16 % 4) * 85, 128, 255));
        yield return ("noise", static (x, y) =>
        {
            uint value = unchecked((uint)((x * 73_856_093) ^ (y * 19_349_663)) * 2_654_435_761u);
            return ((int)(value >> 24), (int)(value >> 16) & 255, (int)(value >> 8) & 255, 255);
        }
        );
        yield return ("alpha", static (x, y) => (200, 40, 90, (x * y) & 255));
    }

    private static string Hash(Func<int, int, (int R, int G, int B, int A)> pixel, EncoderOptions options)
    {
        using var image = RasterImage.Create(301, 203, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                (int r, int g, int b, int a) = pixel(x, y);
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, options);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
