// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// One raster format each (spec 14 TR-IMG-017, T14.27.01): PNG, JPEG, GIF, BMP, TIFF, ICO, WebP, JPEG XR, AVIF and HEIC decoding, with seeds and a dictionary of the
/// format and the structure-aware image mutator (chunks, markers, blocks, directories). The run is that of <see cref="ImageDecodeTarget"/>, so the
/// limits are those of the <c>Untrusted</c> preset.
/// </summary>
internal sealed class RasterCodecTarget : IFuzzTarget
{
    // Files of the encoder of the tests (JpegXrTestEncoder): colours with an alpha plane, four tiles of 4:2:0 in frequency order, and 16-bit gray with trimmed bits.
    private const string AlphaJpegXr =
        "SUm8AQgAAAAFAAG8AQAQAAAASgAAAIC8BAABAAAAFAAAAIG8BAABAAAAEAAAAMC8BAABAAAAWgAAAMG8BAABAAAAwQMAAAAAAAAkw91vA07+S7GFPXd2jckPV01QSE9UTwARAcFxABMAD2AAgCgCgC"
        + "AAgKAoCAAEb/8AAQAAAQCMzJEv4EwhABoZDjyTlyMoSU5Q/q4S8BgcQC2AAGfxu4SABAMRDIUQvADBC4yjIP0ZR6jEPZfnEiONyNHoPHggwZeewfNjxqfjKB88EY3o09Hj2TzwRB2nTY4dIfDLy5v8"
        + "Zfkn7iowQtB89lHdj8Mveb/GKOEYfGIIokZB8TI2JGcVOjRImd+GU3OF/DKNk4I7NGcVDcGiRMC88GcqajhOjYcDbfHU0DiDcQXRliPRFnkvNz8jxF+RWPmN8QbiC7joR4jEuebnRHgiy3dhgQ7IzT"
        + "vYYEO0y1jjwkYoij40fEQSVHTd7RmIgpgRyZiz04EcmUurFGjRiEaS80xB1GUtz1cCOHD1Gj/jc48Y08vQzUQgjXYJkGu42iORgbzjcQ+Ice8vcdRHImX7hsNojkVvcMDP4Zv8IYCO8yiUxx8SI4xR"
        + "8aJHhRMbTFtFxmz90wM6ZhNMBHDTKWcmOOoimJwFiDqLjLivseIYsLvx3AcEiEFCAPrBhAPHDrpsqiIMY0jsOnIdKYI8EcaSLKi4nyNIvCmIgxu019iLDF/xsC2RFykR4I045IL3YR4iywQQMrM0Jw"
        + "gcsRmZTQhTJGajOLChEh2biEWP+YmCNBtghA018ZuCCBdyM2dO5E0/GeETBtNy+j1GaESJNjHfrI5cDCEQhiKHQkhYoggYxgyAMQlKBAEGylCzCGAx6cqTCAyFGF/K9ZsaGoM+zPtfG+TEusFILHo4"
        + "+oJv5R1YX0lZ1JG+0oxs81TzHhwgEyzX5PCd4LptwbBm/RxwCb6ePQZYGf0er0wOxA9HHGALNr8QdNV7fT3d8F2iV5aV2mmk6rvoLA8nA4gA/wMIAJNigalCHPigb1XWmTgYGAZa7dRzD6k2LAy6FT"
        + "NxYsTvXAqN54RCFgjeGMOBbxR/HQE9XiQy9gKMbDo8KfFNnVYIFGxR5aAL1josMgkSNGiRqr5Fk4GlC2/v0ZcgS3IuBUcWGdFgZZgX8P3QU8p4l5QLU+LA2aiVpVTTILRT3GqzwiQ1B8Zsekym6Niw"
        + "fGxXqNiQ2fqrIrY7Qui4p06iAlKqTDu8JlrFoyChokaJGqgMSSkMWFgRGAUFDMFgAQ/cAN3AwCSEwa8UZaKbJI+knMLZ1ErQySXfCADH15Mm14bEn7pJTCy5JG0piyH0ZCCNIejNQxjenhQE4LzKvx"
        + "PIK+UnmRrK79DFIgIsh1c1DoxDwxlU1GsfPIO8SdVzVifkzQLdPw==";

    private const string TiledJpegXr =
        "SUm8AQgAAAAFAAG8AQAQAAAASgAAAIC8BAABAAAAIAAAAIG8BAABAAAAIAAAAMC8BAABAAAAWgAAAMG8BAABAAAArwMAAAAAAAAkw91vA07+S7GFPXd2jckNV01QSE9UTwARxsBxAB8AHwAQAQEBIA"
        + "CAKAKAIAAB+wAAAAD7AAAACPsAAAAk+wAAAMX7AAAAyfsAAADR+wAAAO77AAABj/sAAAGT+wAAAZv7AAABt/sAAAJg+wAAAmT7AAACbfsAAAKK+wAAAzcABG//AAEAAAEAsunU+AAAAQD5xiQZB49H"
        + "jo+bk09/75mRqJo4617PHvAAAAEA8AMELjKMg/RlHqMQ9l+cSI43I0eg8eCDBl57B82PGp+MoHzwRjejT0ePZPPBEHadNjh0h8MvLm/xl+SfuKjBC0Hz2Ud2Pwy95tRgxUHh6yjbIfDKbnC/hlNzhf"
        + "wyjZOCP4ZRsnBH+Mxr95rwNt8dTQOINxBdGXRHEWeS83PojiL8i4EcOGj1P6NzjxjTy9DNaIQRpomQa7jfEcjHvAAAAQAAAAEA/UAccAAAAQD8MokZBYtGQ9FG6uXSopNBpYpBBNbiFX+AAAABANiR"
        + "FNzT0cevPBGHXRx0ePDkGUbgZ78Mv57MeJBFuaOg8OXIMYXGURRcSMQyRcbfe5DKKxUYM6LaOpOT0/GY0reFfjKfLL8ZT5ZeQZf5zX8ZX2owQ9Bcd9omU+GXvKa+jBD0EQ9g4SVtLHzG+OPiRpPYar"
        + "cdCPEYkp5udEeCPDduw43EvgBlFh0otKbu3cdRHhE/fgg8KEcSRo2w3gAAAAEAAAABAOOyLQ4AAAEA/DKNEQeLRkPRxNguchWvDOxPY2vzC0tAAAABAKDCAFR7RxsbV4ZeU5mVGDKj1o7xvnhm7tNz"
        + "H8ZTStNE/GUHOP4zf9v5r+MvZLZmijAij6dG01fjL/ll8gxR8ZhnEYXFDIJHpK8SGbSkbBUfwz288v4ZTdwI+aDPYVo4SVG8nEgzGxVo9CYXAh0Mzt5hgQ6GVWOPCRFHxijREHxQk76b2kSZhTAz8Z"
        + "rnhDAR1MonmOPiRHHxijR4UJEm6YtovDN/sAAAAQAAAAEAzWgaJoAAAAEA+cYg0RBY9HjYuTnM0YaVfyI5ZA+vrFjIAAAAAQD8Mv97Mfhl59mPIMo3Az38ZfkuZr8MvPs1UYI/F4dGipryDKNwdr0Y"
        + "M6Xm6TgXwzG5LTXz4ZRs3lr54M0E9HaJOOemeKG6PE4OPxmNfvPfDBDheDrBomU2eJDNJ6NFFTTgBghojCIMw/R4RSY/DAjiM3H8cDH/hm4UMUaNMSIxLzHGGSjFFxGFxw8PFnHAziMwNMOZEZMaxx"
        + "1EUxOCYoy0Rhii4ocOHimaAAABAA==";

    private const string GrayJpegXr =
        "SUm8AQgAAAAFAAG8AQAQAAAASgAAAIC8BAABAAAAEAAAAIG8BAABAAAAEAAAAMC8BAABAAAAWgAAAMG8BAABAAAA7wAAAAAAAAAkw91vA07+S7GFPXd2jckLV01QSE9UTwARANACAA8ADwAAgKAoCA"
        + "AEb/8AAQAAAQAYQ1QeFvsML5FAMJ8AhSy8IsAAAAIAA8LfaYXyMAYT4hClnwt9phfIwBhPiEKWfC32mF8jAGE+IQpZ8LfaYXyMZhPjCFLPhb7TC+RjMJ8YQpZ8LfaYXyMRhPjCFLPhb7TC+RiMJ8YQ"
        + "pZ8LfaYXyMmE+MIUs+FvtML5GTCfGEKWfC32mF8jTCfGEKWfC32mF8jTCfGEKWfC32jC+RjCfGEKWfC32jC+RjCfGEKWfC32jC+RhhPiEKWfC32jC+RhhPiEKWfC32jC+RhhPiEKWYA=";

    private readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> _seeds;

    private RasterCodecTarget(string name, Func<IReadOnlyList<ReadOnlyMemory<byte>>> seeds, params string[] dictionary)
    {
        Name = name;
        _seeds = new Lazy<IReadOnlyList<ReadOnlyMemory<byte>>>(seeds);
        Dictionary = dictionary;
    }

    public string Name { get; }

    public FuzzInputFormat InputFormat => FuzzInputFormat.Image;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => _seeds.Value;

    public IReadOnlyList<string> Dictionary { get; }

    public bool CheckDeterminism => true;

    public static RasterCodecTarget Png()
    {
        return new(
        "image-png",
        static () => [Encode(new PngEncoderOptions()), Encode(new PngEncoderOptions(PngColorMode.Auto, 16))],
        "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "pHYs", "tEXt", "zTXt", "iTXt", "eXIf", "acTL", "fcTL", "fdAT", "cICP");
    }

    public static RasterCodecTarget Jpeg()
    {
        return new(
        "image-jpeg",
        static () => [Encode(new JpegEncoderOptions()), Encode(new JpegEncoderOptions(75, ChromaSubsampling.Yuv444, true))],
        "JFIF\0", "Exif\0\0", "Adobe", "ICC_PROFILE\0", "MPF\0", "MM\0*", "II*\0");
    }

    public static RasterCodecTarget Gif()
    {
        return new("image-gif", static () => [Encode(new GifEncoderOptions())], "GIF87a", "GIF89a", "NETSCAPE2.0", "!\u00f9\u0004", "!\u00fe", ";");
    }

    public static RasterCodecTarget Bmp()
    {
        return new(
        "image-bmp",
        static () => [Encode(new BmpEncoderOptions()), Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp4)), Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp32))],
        "BM", "(\0\0\0", "l\0\0\0", "|\0\0\0", "BGRs", "Win ", "LINK", "MBED");
    }

    public static RasterCodecTarget Tiff()
    {
        return new(
        "image-tiff",
        static () =>
        [
            Encode(new TiffEncoderOptions()), Encode(new TiffEncoderOptions(TiffCompression.PackBits)), Encode(new TiffEncoderOptions(TiffCompression.Deflate)),
            Encode(new TiffEncoderOptions(TiffCompression.None)),
        ],
        "II*\0", "MM\0*", "II+\0", "MM\0+", "\u0000\u0001\u0003\0", "\u0001\u0001\u0004\0", "\u0011\u0001\u0004\0", "J\u0001\u0004\0", "=\u0001\u0003\0");
    }

    public static RasterCodecTarget Ico()
    {
        return new(
        "image-ico",
        static () => [Icon(Encode(new PngEncoderOptions())), Icon(Dib(Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp32))))],
        "\0\0\u0001\0", "PNG", "(\0\0\0", "IHDR", "IDAT");
    }

    public static RasterCodecTarget WebP()
    {
        return new(
        "image-webp",
        static () => [Encode(new WebPEncoderOptions()), .. ImageDecodeTarget.OtherWebPSeeds()],
        "RIFF", "WEBP", "VP8 ", "VP8L", "VP8X", "ALPH", "ANIM", "ANMF", "ICCP", "EXIF", "XMP ");
    }

    public static RasterCodecTarget JpegXr()
    {
        return new(
        "image-jpegxr",
        static () => [Convert.FromBase64String(AlphaJpegXr), Convert.FromBase64String(TiledJpegXr), Convert.FromBase64String(GrayJpegXr)],
        "II\u00bc\u0001", "WMPHOTO\0", "\u0001\u00bc\u0001\0", "\u0080\u00bc\u0004\0", "\u00c0\u00bc\u0004\0", "\u00c2\u00bc\u0004\0", "$\u00c3\u00ddo\u0003N\u00feK");
    }

    public static RasterCodecTarget Avif()
    {
        return new(
        "image-avif",
        static () => AvifSeeds.All(),
        "ftyp", "avif", "meta", "hdlr", "pitm", "iloc", "iinf", "infe", "av01", "iprp", "ipco", "ipma", "ispe", "pixi", "av1C", "colr", "nclx", "prof", "auxC", "auxl",
        "iref", "dimg", "grid", "idat", "irot", "imir", "clap", "prem", "mdat");
    }

    public static RasterCodecTarget Heic()
    {
        return new(
        "image-heic",
        static () => HeicSeeds.All(),
        "ftyp", "heic", "mif1", "meta", "hdlr", "pitm", "iloc", "iinf", "infe", "hvc1", "iprp", "ipco", "ipma", "ispe", "pixi", "hvcC", "colr", "nclx", "prof", "auxC", "auxl",
        "iref", "dimg", "grid", "idat", "irot", "imir", "clap", "prem", "mdat");
    }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return new ImageDecodeTarget().Run(input, scope);
    }

    private static ReadOnlyMemory<byte> Encode(EncoderOptions options)
    {
        using var image = RasterImage.Create(9, 7, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width * 4; x++)
            {
                row[x] = (byte)((y * 40) + (x * 7));
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    // The bitmap of an icon entry: the DIB without its file header, with twice the height for the mask that follows the pixels.
    private static ReadOnlyMemory<byte> Dib(ReadOnlyMemory<byte> bmp)
    {
        byte[] dib = [.. bmp.Span[14..], .. new byte[4 * 7]];
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), 14);
        return dib;
    }

    private static ReadOnlyMemory<byte> Icon(ReadOnlyMemory<byte> image)
    {
        byte[] icon = [0, 0, 1, 0, 1, 0, 9, 7, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 22, 0, 0, 0, .. image.Span];
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(14), image.Length);
        return icon;
    }
}
