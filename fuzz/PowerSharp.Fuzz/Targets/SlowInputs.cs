// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Imaging;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Inputs of the imaging targets that run for a while, for the check of the cancellation (T14.27.04, FR-IMG-704). A campaign keeps short inputs, which end before they can be
/// cancelled.
/// </summary>
internal static class SlowInputs
{
    /// <summary>Gets the slow inputs of a target; none for the targets whose inputs are all quick.</summary>
    /// <param name="target">The name of the target.</param>
    /// <returns>The inputs.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Of(string target)
    {
        return target switch
        {
            "image-png" => [Encode(new PngEncoderOptions()), Encode(new PngEncoderOptions(PngColorMode.Auto, 16))],
            "image-jpeg" => [Encode(new JpegEncoderOptions(95)), Encode(new JpegEncoderOptions(95, ChromaSubsampling.Yuv444, true))],
            "image-gif" => [Encode(new GifEncoderOptions())],
            "image-bmp" => [Encode(new BmpEncoderOptions())],
            "image-tiff" => [Encode(new TiffEncoderOptions()), Encode(new TiffEncoderOptions(TiffCompression.Deflate))],
            "image-webp" => [Encode(new WebPEncoderOptions())],
            "image-jpegxr" => [JpegXr()],
            "image-avif" => [AvifSeeds.Slow()],
            "image-heic" => [HeicSeeds.Slow()],
            "image-decode" => [Encode(new PngEncoderOptions()), Encode(new WebPEncoderOptions())],
            "metafile" or "metafile-emf" => [MetafileTarget.CreateEmf([.. Enumerable.Repeat(MetafileTarget.CreateDrawing(), 2000).SelectMany(static records => records)])],
            "metafile-emfplus" => [MetafileTarget.CreateEmf([.. Enumerable.Repeat(MetafileTarget.CreatePlus(), 2000).SelectMany(static records => records)])],
            "svg" => [Svg()],
            _ => [],
        };
    }

    // Noise does not compress, so that every decoder has something to do for each pixel.
    private static ReadOnlyMemory<byte> Encode(EncoderOptions options)
    {
        using var image = RasterImage.Create(3000, 2000, PixelFormat.Rgba32);
        var random = new Random(1);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y)[..(image.Width * 4)];
            random.NextBytes(row);
            for (int x = 3; x < row.Length; x += 4)
            {
                row[x] = 255;
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    // There is no encoder. Nearly every sequence of bits is a coefficient, so the gray seed becomes a large picture with noise for its data.
    private static ReadOnlyMemory<byte> JpegXr()
    {
        byte[] seed = RasterCodecTarget.JpegXr().Seeds[2].ToArray();
        int size = seed.AsSpan().IndexOf("WMPHOTO"u8) + 12;
        BinaryPrimitives.WriteUInt16BigEndian(seed.AsSpan(size), 4095);
        BinaryPrimitives.WriteUInt16BigEndian(seed.AsSpan(size + 2), 4095);

        // The entry with the number of bytes of the image: 0 stands for the rest of the file.
        BinaryPrimitives.WriteInt32LittleEndian(seed.AsSpan(seed.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xC1, 0xBC]) + 8), 0);
        byte[] noise = new byte[32 << 20];
        new Random(1).NextBytes(noise);
        return (byte[])[.. seed, .. noise];
    }

    private static ReadOnlyMemory<byte> Svg()
    {
        var text = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='500' height='500'>");
        for (int i = 0; i < 20_000; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"<path transform='rotate({i % 360})' style='fill:rgb({i % 255},0,0)' d='M{i % 500} 1C2 3 4 5 6 7A8 9 10 0 1 11 {i % 77}z'/>");
        }

        return Encoding.UTF8.GetBytes(text.Append("</svg>").ToString());
    }
}
