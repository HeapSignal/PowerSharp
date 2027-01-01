// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// Runs a decoder of an application as one of the library (FR-IMG-386): limits before and after it, its exceptions as <see cref="ImageDecodeException"/>, and color, resolution and
/// metadata as for the formats of the library.
/// </summary>
internal sealed class CustomDecoderAdapter(ICustomImageDecoder decoder) : IImageDecoder
{
    public ImageFormat Format { get; } = decoder.Format;

    private DiagnosticLocation Location => new(PartName: Format.ToString());

    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, Format, out int length);
        try
        {
            return Decode(buffer.AsSpan(0, length), request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A picture whose header states too much never reaches the decoder.
        if (ImageSniffer.TryIdentify(data, out ImageInfo? info) && info.PixelWidth > 0 && info.PixelHeight > 0)
        {
            request.CheckSize(Format, info.PixelWidth, info.PixelHeight, PixelFormat.Gray8);
        }

        DecodedImage decoded = Run(data, request);
        RasterImage image = Store(decoded, request);
        try
        {
            ReadOnlyMemory<byte> profile = decoded.IccProfile;
            if (profile.Length > request.Limits.MaxIccBytes)
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location);
                profile = default;
            }

            image.SetDpi(decoded.DpiX, decoded.DpiY);
            IccColorSpace space = decoded.PixelFormat is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16 ? IccColorSpace.Gray : IccColorSpace.Rgb;
            DecoderColorManagement.Apply(image, profile, space, request, Location);
            image.SetMetadata(new ImageMetadata { Orientation = decoded.Orientation, IccProfile = profile.ToArray() });
            return CodecSupport.ApplyPreferredFormat(image, request, Format);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private DecodedImage Run(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        DecodedImage? decoded = null;
        try
        {
            decoded = decoder.Decode(data, new ImageDecoderContext(request, Format));
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ResourceLimitExceededException)
        {
            throw;
        }
        catch (NotSupportedException exception)
        {
            // The file is whole and uses something that the decoder does not know.
            request.FailUnsupported(Format, "The registered decoder does not support the picture: " + exception.Message, innerException: exception);
        }
        catch (Exception exception)
        {
            // Whatever a decoder of another author throws means that this picture cannot be shown, and nothing more.
            request.Fail(Format, "The registered decoder could not read the picture.", innerException: exception);
        }

        request.CancellationToken.ThrowIfCancellationRequested();
        if (decoded is null)
        {
            request.Fail(Format, "The registered decoder returned no picture.");
        }

        return decoded;
    }

    private RasterImage Store(DecodedImage decoded, DecodeRequest request)
    {
        PixelFormat source = decoded.PixelFormat;
        PixelFormat format = source is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied ? PixelFormat.Rgba32 : source;
        DecodeSize size = request.CheckSize(Format, decoded.Width, decoded.Height, format);
        bool gray = source is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16;
        PngColorTransform? transform = decoded.IccProfile.IsEmpty
            ? CodedColor.CreateTransform(decoded.ColorPrimaries, decoded.TransferCharacteristics, decoded.PeakLuminance, decoded.BlackLuminance, gray, request, Format)
            : null;
        int pixelBytes = format.GetBytesPerPixel();
        byte[] converted = format != source || transform is not null ? new byte[format.GetRowBytes(decoded.Width)] : [];
        ushort[] wide = transform is null ? [] : new ushort[decoded.Width * 4];
        using var context = new DecodeContext(request, Format, size, format);
        for (int y = 0; y < size.Height; y++)
        {
            int from = y << size.ReductionShift;
            if (from >= decoded.CompleteRows)
            {
                context.Damaged("The registered decoder read a part of the picture.");
                break;
            }

            ReadOnlySpan<byte> row = decoded.Pixels.Span.Slice((int)((long)from * decoded.Stride), (int)source.GetRowBytes(decoded.Width));
            if (transform is not null)
            {
                Span<byte> samples = MemoryMarshal.AsBytes(wide.AsSpan());
                PixelConverter.ConvertRow(row, source, samples, PixelFormat.Rgba64, decoded.Width);
                transform.Apply(wide);
                PixelConverter.ConvertRow(samples, PixelFormat.Rgba64, converted, format, decoded.Width);
                row = converted;
            }
            else if (format != source)
            {
                PixelConverter.ConvertRow(row, source, converted, format, decoded.Width);
                row = converted;
            }

            Span<byte> target = context.GetRow(y);
            if (size.ReductionShift == 0)
            {
                row.CopyTo(target);
            }
            else
            {
                for (int x = 0; x < size.Width; x++)
                {
                    row.Slice((x << size.ReductionShift) * pixelBytes, pixelBytes).CopyTo(target[(x * pixelBytes)..]);
                }
            }

            context.CompleteRow();
        }

        return context.Finish();
    }
}
