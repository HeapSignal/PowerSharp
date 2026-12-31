// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Decodes still pictures of AVIF 1.1: AV1 items and grids of them, with opacity, color information and transformations.</summary>
/// <remarks>Rotation and mirroring become the orientation of the metadata, as for the other formats; a clean aperture is cut out.</remarks>
internal sealed class AvifDecoder : IImageDecoder
{
    private const int MaxGridTiles = 4096;

    public ImageFormat Format => ImageFormat.Avif;

    private static DiagnosticLocation Location => new(PartName: nameof(ImageFormat.Avif));

    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.Avif, out int length);
        try
        {
            return DecodeCore(buffer, length, request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecodeCore(data.ToArray(), data.Length, request);
    }

    private static RasterImage DecodeCore(byte[] data, int length, DecodeRequest request)
    {
        var reader = IsoBmffReader.Read(data, length, out string? error);
        if (reader is null)
        {
            request.Fail(ImageFormat.Avif, error!, length);
        }

        IsoBmffItem primary = reader.Items[reader.PrimaryItem];
        AvifPicture picture = DecodeItem(reader, primary, request);
        AvifPicture? alpha = DecodeAlpha(reader, primary, picture, request);
        RasterImage image = Store(reader, primary, picture, alpha, request);
        try
        {
            ApplyMetadata(image, reader, primary, request);
            return CodecSupport.ApplyPreferredFormat(image, request, ImageFormat.Avif);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static bool IsKnownProperty(uint type)
    {
        return type == IsoBmffReader.Code("ispe"u8) || type == IsoBmffReader.Code("pixi"u8) || type == IsoBmffReader.Code("av1C"u8)
            || type == IsoBmffReader.Code("colr"u8) || type == IsoBmffReader.Code("auxC"u8) || type == IsoBmffReader.Code("irot"u8)
            || type == IsoBmffReader.Code("imir"u8) || type == IsoBmffReader.Code("clap"u8) || type == IsoBmffReader.Code("pasp"u8)
            || type == IsoBmffReader.Code("a1op"u8) || type == IsoBmffReader.Code("lsel"u8) || type == IsoBmffReader.Code("clli"u8) || type == IsoBmffReader.Code("mdcv"u8);
    }

    private static AvifPicture DecodeItem(IsoBmffReader reader, IsoBmffItem item, DecodeRequest request)
    {
        foreach (IsoBmffProperty property in item.Properties)
        {
            if (property.Essential && !IsKnownProperty(property.Box.Type))
            {
                request.FailUnsupported(ImageFormat.Avif, "The picture has an essential property that is not supported.");
            }
        }

        byte[]? data = reader.GetData(item);
        if (data is null)
        {
            request.Fail(ImageFormat.Avif, "The data of a picture are not in the file.");
        }

        if (item.Type == IsoBmffReader.Code("grid"u8))
        {
            return DecodeGrid(reader, item, data, request);
        }

        if (item.Type != IsoBmffReader.Code("av01"u8))
        {
            request.FailUnsupported(ImageFormat.Avif, "The picture is not coded with AV1.");
        }

        // Which operating point and which layer are the picture; 0xFFFF stands for all layers, of which the highest is shown.
        int point = item.TryGetProperty(IsoBmffReader.Code("a1op"u8), out IsoBmffBox pointBox) && pointBox.Length > 0 ? reader.GetContent(pointBox)[0] : 0;
        int layer = item.TryGetProperty(IsoBmffReader.Code("lsel"u8), out IsoBmffBox layerBox) && layerBox.Length > 1
            ? (reader.GetContent(layerBox)[0] << 8) | reader.GetContent(layerBox)[1]
            : ushort.MaxValue;
        return DecodeCoded(data, point, layer == ushort.MaxValue ? -1 : layer, request);
    }

    private static AvifPicture DecodeCoded(byte[] data, int operatingPoint, int layer, DecodeRequest request)
    {
        Av1Result result = Av1IntraDecoder.Decode(
            data,
            operatingPoint,
            layer,
            (width, height, bytes) =>
            {
                DecodeSize size = request.CheckSize(ImageFormat.Avif, width, height, PixelFormat.Rgba64);
                request.CheckMemory(ImageFormat.Avif, bytes + size.Bytes);
            },
            request.CancellationToken);
        if (result.Status == Av1Status.Unsupported)
        {
            request.FailUnsupported(ImageFormat.Avif, result.Message!);
        }

        if (result.Frame is not { } frame)
        {
            request.Fail(ImageFormat.Avif, result.Message!);
            return null!;
        }

        Av1SequenceHeader sequence = frame.Sequence;
        return new AvifPicture
        {
            Width = frame.Header.UpscaledWidth,
            Height = frame.Header.FrameHeight,
            BitDepth = sequence.BitDepth,
            SubsamplingX = sequence.SubsamplingX,
            SubsamplingY = sequence.SubsamplingY,
            Planes = frame.Planes,
            Color = new AvifColor(sequence.ColorPrimaries, sequence.TransferCharacteristics, sequence.MatrixCoefficients, sequence.FullRange),
            Damage = result.Message,
            IntactRows = result.IntactRows,
        };
    }

    // The grid derivation of HEIF, section 6.6.2.3 of ISO/IEC 23008-12: tiles of one size, row by row.
    private static AvifPicture DecodeGrid(IsoBmffReader reader, IsoBmffItem item, byte[] data, DecodeRequest request)
    {
        var fields = new IsoBmffReader.Fields(data);
        _ = fields.Read(1);
        int size = (fields.Read(1) & 1) != 0 ? 4 : 2;
        int rows = (int)fields.Read(1) + 1;
        int columns = (int)fields.Read(1) + 1;
        long width = fields.Read(size);
        long height = fields.Read(size);
        uint[] tiles = item.GetReferences(IsoBmffReader.Code("dimg"u8)).ToArray();
        if (fields.Overrun || width == 0 || height == 0 || tiles.Length != rows * columns || tiles.Length > MaxGridTiles)
        {
            request.Fail(ImageFormat.Avif, "The grid of the picture is not valid.");
        }

        DecodeSize total = request.CheckSize(ImageFormat.Avif, width, height, PixelFormat.Rgba64);
        request.CheckMemory(ImageFormat.Avif, (width * height * 3 * sizeof(ushort)) + total.Bytes);
        AvifPicture? canvas = null;
        AvifPicture? first = null;
        for (int i = 0; i < tiles.Length; i++)
        {
            if (!reader.Items.TryGetValue(tiles[i], out IsoBmffItem? tile) || tile.Type != IsoBmffReader.Code("av01"u8))
            {
                request.Fail(ImageFormat.Avif, "A tile of the picture is missing.");
            }

            AvifPicture picture = DecodeItem(reader, tile, request);
            if (first is null)
            {
                first = picture;
                // A tile outside the picture would only cost time.
                if ((long)picture.Width * columns < width || (long)picture.Height * rows < height
                    || (long)picture.Width * (columns - 1) >= width || (long)picture.Height * (rows - 1) >= height
                    || (columns > 1 && (picture.Width & picture.SubsamplingX) != 0) || (rows > 1 && (picture.Height & picture.SubsamplingY) != 0))
                {
                    request.Fail(ImageFormat.Avif, "The tiles of the picture do not fit it.");
                }

                canvas = CreateCanvas(picture, (int)width, (int)height);
            }
            else if (picture.Width != first.Width || picture.Height != first.Height || picture.BitDepth != first.BitDepth
                || picture.Planes.Length != first.Planes.Length || picture.SubsamplingX != first.SubsamplingX || picture.SubsamplingY != first.SubsamplingY)
            {
                request.Fail(ImageFormat.Avif, "The tiles of the picture differ in size or format.");
            }

            if (picture.Damage is not null)
            {
                canvas!.Damage ??= picture.Damage;
                canvas.IntactRows = Math.Min(canvas.IntactRows, (i / columns * picture.Height) + picture.IntactRows);
            }

            Place(canvas!, picture, i % columns * picture.Width, i / columns * picture.Height);
        }

        return canvas!;
    }

    private static AvifPicture CreateCanvas(AvifPicture tile, int width, int height)
    {
        var planes = new Av1Plane[tile.Planes.Length];
        for (int plane = 0; plane < planes.Length; plane++)
        {
            int planeWidth = plane == 0 ? width : (width + tile.SubsamplingX) >> tile.SubsamplingX;
            int planeHeight = plane == 0 ? height : (height + tile.SubsamplingY) >> tile.SubsamplingY;
            planes[plane] = new Av1Plane(new ushort[(long)planeWidth * planeHeight], planeWidth, planeWidth, planeHeight);
        }

        return new AvifPicture
        {
            Width = width,
            Height = height,
            BitDepth = tile.BitDepth,
            SubsamplingX = tile.SubsamplingX,
            SubsamplingY = tile.SubsamplingY,
            Planes = planes,
            Color = tile.Color,
            IntactRows = height,
        };
    }

    private static void Place(AvifPicture canvas, AvifPicture tile, int x, int y)
    {
        for (int plane = 0; plane < canvas.Planes.Length; plane++)
        {
            Av1Plane source = tile.Planes[plane];
            Av1Plane target = canvas.Planes[plane];
            int left = plane == 0 ? x : x >> canvas.SubsamplingX;
            int top = plane == 0 ? y : y >> canvas.SubsamplingY;
            int width = Math.Min(source.Width, target.Width - left);
            int height = Math.Min(source.Height, target.Height - top);
            for (int row = 0; row < height && width > 0; row++)
            {
                source.GetRow(row)[..width].CopyTo(target.GetRow(top + row)[left..]);
            }
        }
    }

    private static bool IsAlpha(IsoBmffReader reader, IsoBmffItem item)
    {
        if (!item.TryGetProperty(IsoBmffReader.Code("auxC"u8), out IsoBmffBox box) || box.Length < 5)
        {
            return false;
        }

        ReadOnlySpan<byte> type = reader.GetContent(box)[4..];
        int end = type.IndexOf((byte)0);
        type = end < 0 ? type : type[..end];
        return type.SequenceEqual("urn:mpeg:mpegB:cicp:systems:auxiliary:alpha"u8) || type.SequenceEqual("urn:mpeg:hevc:2015:auxid:1"u8);
    }

    private static AvifPicture? DecodeAlpha(IsoBmffReader reader, IsoBmffItem primary, AvifPicture picture, DecodeRequest request)
    {
        foreach (KeyValuePair<uint, IsoBmffItem> pair in reader.Items)
        {
            if (pair.Value.GetReferences(IsoBmffReader.Code("auxl"u8)).Contains(primary.Id) && IsAlpha(reader, pair.Value))
            {
                AvifPicture alpha = DecodeItem(reader, pair.Value, request);
                if (alpha.Width == picture.Width && alpha.Height == picture.Height)
                {
                    return alpha;
                }

                request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location, deduplicationKey: "ignored:alpha");
                return null;
            }
        }

        return null;
    }

    private static AvifColor GetColor(IsoBmffReader reader, IsoBmffItem item, AvifPicture picture, out bool hasProfile)
    {
        AvifColor color = picture.Color;
        hasProfile = false;
        foreach (IsoBmffProperty property in item.Properties)
        {
            ReadOnlySpan<byte> content = reader.GetContent(property.Box);
            if (property.Box.Type != IsoBmffReader.Code("colr"u8) || content.Length < 4)
            {
                continue;
            }

            if (content.StartsWith("nclx"u8) && content.Length >= 11)
            {
                color = new AvifColor((content[4] << 8) | content[5], (content[6] << 8) | content[7], (content[8] << 8) | content[9], (content[10] & 0x80) != 0);
            }
            else if (content.StartsWith("prof"u8) || content.StartsWith("rICC"u8))
            {
                hasProfile = true;
            }
        }

        return color;
    }

    // The same decisions as for a cICP chunk of PNG (FR-IMG-220).
    private static PngColorTransform? CreateTransform(IsoBmffReader reader, IsoBmffItem item, AvifColor color, bool gray, DecodeRequest request)
    {
        // Unspecified primaries and transfer are those of sRGB.
        int code = color.Primaries == 2 ? 1 : color.Primaries;
        int transfer = color.Transfer == 2 ? 13 : color.Transfer;
        if (request.Options.Color == ColorConversion.None)
        {
            return null;
        }

        if (code > byte.MaxValue || !PngTransfer.TryGetPrimaries((byte)code, out PngChromaticities primaries))
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location, deduplicationKey: "ignored:nclx");
            return null;
        }

        double[] matrix = PngTransfer.ToSrgbPrimaries(primaries);
        switch (transfer)
        {
            case 1 or 6 or 13 or 14 or 15:
                return PngTransfer.IsIdentity(matrix) ? null : new PngSdrTransform(linearTransfer: false, matrix, gray);
            case 8:
                return new PngSdrTransform(linearTransfer: true, matrix, gray);
            case 16 or 18:
                bool hlg = transfer == 18;
                double peak = hlg ? 1000.0 : PngTransfer.PqPeak;
                double black = 0.0;
                bool mastered = false;
                if (item.TryGetProperty(IsoBmffReader.Code("mdcv"u8), out IsoBmffBox display) && display.Length >= 24)
                {
                    var fields = new IsoBmffReader.Fields(reader.GetContent(display)[16..]);
                    double most = fields.Read(4) / 10000.0;
                    double least = fields.Read(4) / 10000.0;
                    if (most > least)
                    {
                        mastered = true;
                        peak = most;
                        black = least;
                    }
                }

                if (item.TryGetProperty(IsoBmffReader.Code("clli"u8), out IsoBmffBox light) && light.Length >= 4)
                {
                    double most = new IsoBmffReader.Fields(reader.GetContent(light)).Read(2);
                    if (most > 0)
                    {
                        peak = mastered ? Math.Min(peak, most) : most;
                    }
                }

                peak = Math.Max(peak, black + 1.0);
                return new PngHdrTransform(hlg, matrix, black, peak, request.Options.ToneMapping == HdrToneMapping.Clip, gray);
            default:
                request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location, deduplicationKey: "ignored:nclx");
                return null;
        }
    }

    // The clean aperture as whole pixels.
    private static bool TryGetCrop(IsoBmffReader reader, IsoBmffItem item, AvifPicture picture, out int left, out int top, out int width, out int height)
    {
        left = 0;
        top = 0;
        width = picture.Width;
        height = picture.Height;
        if (!item.TryGetProperty(IsoBmffReader.Code("clap"u8), out IsoBmffBox box))
        {
            return true;
        }

        if (box.Length < 32)
        {
            return false;
        }

        var fields = new IsoBmffReader.Fields(reader.GetContent(box));
        return TryGetSpan(fields.Read(4), fields.Read(4), (int)ReadAt(reader, box, 16), ReadAt(reader, box, 20), picture.Width, out left, out width)
            && TryGetSpan(ReadAt(reader, box, 8), ReadAt(reader, box, 12), (int)ReadAt(reader, box, 24), ReadAt(reader, box, 28), picture.Height, out top, out height);
    }

    private static uint ReadAt(IsoBmffReader reader, IsoBmffBox box, int offset)
    {
        return new IsoBmffReader.Fields(reader.GetContent(box)[offset..]).Read(4);
    }

    private static bool TryGetSpan(uint size, uint sizeDivisor, int offset, uint offsetDivisor, int full, out int start, out int length)
    {
        start = 0;
        length = full;
        if (sizeDivisor == 0 || offsetDivisor == 0 || size % sizeDivisor != 0 || size / sizeDivisor == 0 || size / sizeDivisor > (uint)full)
        {
            return false;
        }

        int whole = (int)(size / sizeDivisor);

        // The offset is that between the two centers.
        Int128 twice = ((Int128)(full - whole) * offsetDivisor) + ((Int128)2 * offset);
        Int128 divisor = (Int128)2 * offsetDivisor;
        if (twice < 0 || twice % divisor != 0 || twice / divisor > full - whole)
        {
            return false;
        }

        start = (int)(twice / divisor);
        length = whole;
        return true;
    }

    private static RasterImage Store(IsoBmffReader reader, IsoBmffItem primary, AvifPicture picture, AvifPicture? alpha, DecodeRequest request)
    {
        AvifColor color = GetColor(reader, primary, picture, out bool hasProfile);
        if (!AvifRowConverter.IsSupported(picture, color))
        {
            request.FailUnsupported(ImageFormat.Avif, "The matrix coefficients of the picture are not supported.");
        }

        if (!TryGetCrop(reader, primary, picture, out int left, out int top, out int width, out int height))
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location, deduplicationKey: "ignored:clap");
            (left, top, width, height) = (0, 0, picture.Width, picture.Height);
        }

        bool deep = picture.BitDepth > 8;
        PngColorTransform? transform = hasProfile ? null : CreateTransform(reader, primary, color, picture.Planes.Length == 1, request);
        PixelFormat format = deep
            ? (alpha is null ? PixelFormat.Rgb48 : PixelFormat.Rgba64)
            : (alpha is null ? PixelFormat.Rgb24 : PixelFormat.Rgba32);
        DecodeSize size = request.CheckSize(ImageFormat.Avif, width, height, format);

        // A color transform works on 16 bits.
        int peak = deep || transform is not null ? ushort.MaxValue : byte.MaxValue;
        var converter = new AvifRowConverter(picture, color, peak);
        AvifRowConverter? opacity = alpha is null ? null : new AvifRowConverter(alpha, alpha.Color, peak);
        bool premultiplied = alpha is not null && primary.GetReferences(IsoBmffReader.Code("prem"u8)).Length > 0;
        ushort[] row = new ushort[picture.Width * 4];
        row.AsSpan().Fill((ushort)peak);
        using var context = new DecodeContext(request, ImageFormat.Avif, size, format);
        int intact = Math.Min(picture.IntactRows, alpha?.IntactRows ?? picture.Height);
        for (int y = 0; y < size.Height; y++)
        {
            int source = top + (y << size.ReductionShift);
            if (source >= intact)
            {
                context.Damaged((picture.Damage ?? alpha?.Damage)!);
                break;
            }

            converter.ReadRow(source, row);
            opacity?.ReadAlpha(source, row);
            if (premultiplied)
            {
                Divide(row, peak);
            }

            transform?.Apply(row);
            Write(row.AsSpan(left * 4, width * 4), context.GetRow(y), size.Width, 4 << size.ReductionShift, deep, alpha is not null, peak);
            context.CompleteRow();
        }

        return context.Finish();
    }

    private static void Divide(Span<ushort> row, int peak)
    {
        for (int x = 0; x < row.Length; x += 4)
        {
            int alpha = row[x + 3];
            for (int i = x; i < x + 3; i++)
            {
                row[i] = alpha == 0 ? (ushort)0 : (ushort)Math.Min((((long)row[i] * peak) + (alpha / 2)) / alpha, peak);
            }
        }
    }

    private static void Write(ReadOnlySpan<ushort> source, Span<byte> target, int width, int step, bool deep, bool alpha, int peak)
    {
        int channels = alpha ? 4 : 3;
        int at = 0;
        for (int x = 0; x < width; x++)
        {
            ReadOnlySpan<ushort> pixel = source.Slice(x * step, 4);
            for (int i = 0; i < channels; i++)
            {
                if (deep)
                {
                    BitConverter.TryWriteBytes(target[at..], pixel[i]);
                    at += 2;
                }
                else
                {
                    target[at++] = peak == byte.MaxValue ? (byte)pixel[i] : (byte)((pixel[i] + 128) / 257);
                }
            }
        }
    }

    private static ExifOrientation GetOrientation(IsoBmffReader reader, IsoBmffItem item)
    {
        // Quarter turns against the clock, then a mirror: 0 swaps top and bottom, 1 left and right.
        int turns = item.TryGetProperty(IsoBmffReader.Code("irot"u8), out IsoBmffBox rotation) && rotation.Length > 0 ? reader.GetContent(rotation)[0] & 3 : 0;
        int mirror = item.TryGetProperty(IsoBmffReader.Code("imir"u8), out IsoBmffBox axis) && axis.Length > 0 ? reader.GetContent(axis)[0] & 1 : -1;
        return (turns, mirror) switch
        {
            (1, -1) => ExifOrientation.Rotate270,
            (2, -1) => ExifOrientation.Rotate180,
            (3, -1) => ExifOrientation.Rotate90,
            (0, 0) or (2, 1) => ExifOrientation.FlipVertical,
            (0, 1) or (2, 0) => ExifOrientation.FlipHorizontal,
            (1, 0) or (3, 1) => ExifOrientation.Transpose,
            (1, 1) or (3, 0) => ExifOrientation.Transverse,
            _ => ExifOrientation.Unspecified,
        };
    }

    private static void ApplyMetadata(RasterImage image, IsoBmffReader reader, IsoBmffItem primary, DecodeRequest request)
    {
        ReadOnlyMemory<byte> profile = default;
        foreach (IsoBmffProperty property in primary.Properties)
        {
            ReadOnlySpan<byte> content = reader.GetContent(property.Box);
            if (property.Box.Type == IsoBmffReader.Code("colr"u8) && (content.StartsWith("prof"u8) || content.StartsWith("rICC"u8)))
            {
                profile = content[4..].ToArray();
                break;
            }
        }

        DecoderColorManagement.Apply(image, profile, IccColorSpace.Rgb, request, Location);
        ExifOrientation orientation = GetOrientation(reader, primary);
        if (orientation != ExifOrientation.Unspecified || !profile.IsEmpty)
        {
            image.SetMetadata(new ImageMetadata { Orientation = orientation, IccProfile = profile });
        }
    }
}
