// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Imaging.Codecs.Tiff;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// The JPEG XR decoder (ITU-T T.832 (06/2019), ISO/IEC 29199-2; spec 14 FR-IMG-384) for the tag-based files of annex A: all pixel
/// formats of the profiles, all bands, spatial and frequency order, soft and hard tiles, both levels of the overlap filters, and
/// alpha as a plane of the image or as an image of its own. <see cref="DecodeOptions.FrameIndex"/> selects one of several images.
/// </summary>
internal sealed class JpegXrDecoder : IImageDecoder
{
    private const int TagIccProfile = 0x8773;
    private const int TagPixelFormat = 0xBC01;
    private const int TagTransform = 0xBC02;
    private const int TagColorInfo = 0xBC05;
    private const int TagHorizontalResolution = 0xBC82;
    private const int TagVerticalResolution = 0xBC83;
    private const int TagImageOffset = 0xBCC0;
    private const int TagImageBytes = 0xBCC1;
    private const int TagAlphaOffset = 0xBCC2;
    private const int TagAlphaBytes = 0xBCC3;

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.JpegXr;

    private static DiagnosticLocation Location => new(PartName: nameof(ImageFormat.JpegXr));

    // The first fifteen bytes of the identifiers of table A.6; the last byte tells the format.
    private static ReadOnlySpan<byte> PixelFormatPrefix => [0x24, 0xC3, 0xDD, 0x6F, 0x03, 0x4E, 0xFE, 0x4B, 0xB1, 0x85, 0x3D, 0x77, 0x76, 0x8D, 0xC9];

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.JpegXr, out int length);
        try
        {
            return DecodeCore(buffer, length, request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecodeCore(data.ToArray(), data.Length, request);
    }

    private static RasterImage DecodeCore(byte[] data, int length, DecodeRequest request)
    {
        var reader = TiffReader.OpenJpegXr(data.AsSpan(0, length), request, out long first);
        List<Dictionary<int, TiffField>> images = reader.ReadPages(first, request);
        if (images.Count == 0)
        {
            request.Fail(ImageFormat.JpegXr, "The data holds no image.", length);
        }

        Dictionary<int, TiffField> entries = images[CodecSupport.SelectFrame(request, ImageFormat.JpegXr, images.Count)];
        if (!TryLocate(reader, entries, TagImageOffset, TagImageBytes, length, out int start, out int end))
        {
            request.Fail(ImageFormat.JpegXr, "The entry with the place of the image is missing or points behind the data.", length);
        }

        var image = JpegXrCodedImage.Open(data, start, end, isAlpha: false, request);
        JpegXrCodedImage? alphaImage = image.HasAlphaPlane ? null : OpenAlpha(data, length, reader, entries, image, request);
        DecodeSize size = request.CheckSize(
            ImageFormat.JpegXr,
            image.Header.Width,
            image.Header.Height,
            JpegXrOutput.ChooseFormat(image.Header, image.PlaneHeader, image.HasAlphaPlane || alphaImage is not null));
        request.CheckMemory(ImageFormat.JpegXr, image.MeasureBytes() + (alphaImage?.MeasureBytes() ?? 0) + size.Bytes);

        image.Decode(request);
        alphaImage?.Decode(request);
        byte pixelFormat = PixelFormatCode(reader, entries);
        bool premultiplied = pixelFormat is 0x10 or 0x17 or 0x1A || (alphaImage ?? image).Header.Premultiplied;
        var output = new JpegXrOutput(
            image.Header,
            image.Plane,
            alphaImage?.Header ?? (image.HasAlphaPlane ? image.Header : null),
            alphaImage?.Plane ?? image.AlphaPlane,
            ReadColorInfo(reader, entries),
            premultiplied);
        RasterImage result = Write(image, alphaImage, output, size, request);
        try
        {
            if (output.IsPremultiplied)
            {
                CodecSupport.Unpremultiply(result, request);
            }

            Attach(result, reader, entries, output, request);
            return CodecSupport.ApplyPreferredFormat(result, request, ImageFormat.JpegXr);
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private static RasterImage Write(JpegXrCodedImage image, JpegXrCodedImage? alphaImage, JpegXrOutput output, DecodeSize size, DecodeRequest request)
    {
        using var context = new DecodeContext(request, ImageFormat.JpegXr, size, output.Format);
        int rows = Math.Min(image.CompleteRows, alphaImage?.CompleteRows ?? int.MaxValue);
        if (image.DamageOffset is { } offset)
        {
            context.Damaged(image.DamageReason, offset);
        }
        else if (alphaImage?.DamageOffset is { } alphaOffset)
        {
            context.Damaged(alphaImage.DamageReason, alphaOffset);
        }

        for (int y = 0; y < size.Height && ((long)y << size.ReductionShift) < rows; y++)
        {
            output.WriteRow(y << size.ReductionShift, size.ReductionShift, context.GetRow(y));
            context.CompleteRow();
        }

        return context.Finish();
    }

    private static JpegXrCodedImage? OpenAlpha(
        byte[] data,
        int length,
        scoped TiffReader reader,
        Dictionary<int, TiffField> entries,
        JpegXrCodedImage image,
        DecodeRequest request)
    {
        if (!entries.ContainsKey(TagAlphaOffset))
        {
            return null;
        }

        if (TryLocate(reader, entries, TagAlphaOffset, TagAlphaBytes, length, out int start, out int end))
        {
            var alpha = JpegXrCodedImage.Open(data, start, end, isAlpha: true, request);
            if (alpha.Header.Width == image.Header.Width && alpha.Header.Height == image.Header.Height)
            {
                return alpha;
            }
        }

        request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location, deduplicationKey: "alpha");
        return null;
    }

    private static bool TryLocate(scoped TiffReader reader, Dictionary<int, TiffField> entries, int offsetTag, int countTag, int length, out int start, out int end)
    {
        long offset = entries.TryGetValue(offsetTag, out TiffField place) ? reader.Value(place, 0) : 0;
        long count = entries.TryGetValue(countTag, out TiffField size) ? reader.Value(size, 0) : 0;
        start = (int)Math.Min(offset, length);
        end = count == 0 ? length : (int)Math.Min(offset + count, length);
        return offset > 0 && offset < length;
    }

    private static byte PixelFormatCode(scoped TiffReader reader, Dictionary<int, TiffField> entries)
    {
        return entries.TryGetValue(TagPixelFormat, out TiffField field) && reader.Bytes(field) is { Length: 16 } bytes && bytes.StartsWith(PixelFormatPrefix)
            ? bytes[15]
            : (byte)0;
    }

    private static JpegXrColorInfo ReadColorInfo(scoped TiffReader reader, Dictionary<int, TiffField> entries)
    {
        return entries.TryGetValue(TagColorInfo, out TiffField field) && reader.Bytes(field) is { Length: >= 4 } bytes
            ? new JpegXrColorInfo(bytes[2], (bytes[3] & 1) != 0)
            : JpegXrColorInfo.Default;
    }

    private static void Attach(RasterImage image, scoped TiffReader reader, Dictionary<int, TiffField> entries, JpegXrOutput output, DecodeRequest request)
    {
        double x = entries.TryGetValue(TagHorizontalResolution, out TiffField horizontal) ? reader.Number(horizontal, 0) : 0;
        double y = entries.TryGetValue(TagVerticalResolution, out TiffField vertical) ? reader.Number(vertical, 0) : 0;
        image.SetDpi(x > 0 ? x : double.NaN, y > 0 ? y : double.NaN);

        ReadOnlySpan<byte> profile = entries.TryGetValue(TagIccProfile, out TiffField icc) ? reader.Bytes(icc) : default;
        byte[]? attached = null;
        if (profile.Length > request.Limits.MaxIccBytes)
        {
            request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location, deduplicationKey: "icc");
        }
        else if (!profile.IsEmpty)
        {
            attached = profile.ToArray();
            if (!output.IsLinear)
            {
                DecoderColorManagement.Apply(image, attached, output.ColorSpace, request, Location);
            }
        }

        long transform = entries.TryGetValue(TagTransform, out TiffField turned) ? reader.Value(turned, 0) : 0;
        ReadOnlySpan<byte> orientations = [0, 4, 2, 3, 6, 7, 5, 8];
        image.SetMetadata(new ImageMetadata
        {
            Orientation = (ExifOrientation)orientations[transform is >= 0 and < 8 ? (int)transform : 0],
            IccProfile = attached,
        });
    }
}
