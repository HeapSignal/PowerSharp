// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.IsoBmff;

/// <summary>A decoder of the library for still pictures in the container of HEIF: it makes the image of what <see cref="HeifPictureReader"/> reads.</summary>
/// <remarks>Rotation and mirroring become the orientation of the metadata, as for the other formats; a clean aperture is cut out.</remarks>
internal abstract class HeifPictureDecoder : HeifPictureReader, IImageDecoder
{
    public abstract ImageFormat Format { get; }

    private DiagnosticLocation Location => new(PartName: Format.ToString());

    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, Format, out int length);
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

    private RasterImage DecodeCore(byte[] data, int length, DecodeRequest request)
    {
        HeifImage read = Read(data, length, new RequestHost(request, Format));
        RasterImage image = Store(read, request);
        try
        {
            DecoderColorManagement.Apply(image, read.IccProfile, IccColorSpace.Rgb, request, Location);
            if (read.Orientation != ExifOrientation.Unspecified || !read.IccProfile.IsEmpty)
            {
                image.SetMetadata(new ImageMetadata { Orientation = read.Orientation, IccProfile = read.IccProfile });
            }

            return CodecSupport.ApplyPreferredFormat(image, request, Format);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private RasterImage Store(HeifImage read, DecodeRequest request)
    {
        PngColorTransform? transform = read.HasProfile
            ? null
            : CodedColor.CreateTransform(read.Color.Primaries, read.Color.Transfer, read.PeakLuminance, read.BlackLuminance, read.Picture.Planes.Length == 1, request, Format);
        bool alpha = read.Alpha is not null;
        PixelFormat format = read.IsDeep
            ? (alpha ? PixelFormat.Rgba64 : PixelFormat.Rgb48)
            : (alpha ? PixelFormat.Rgba32 : PixelFormat.Rgb24);
        DecodeSize size = request.CheckSize(Format, read.Width, read.Height, format);

        // A color transform works on 16 bits.
        int peak = read.IsDeep || transform is not null ? ushort.MaxValue : byte.MaxValue;
        var rows = new HeifRowReader(read, peak);
        using var context = new DecodeContext(request, Format, size, format);
        for (int y = 0; y < size.Height; y++)
        {
            int source = y << size.ReductionShift;
            if (source >= read.IntactRows)
            {
                context.Damaged(read.Damage!);
                break;
            }

            Span<ushort> row = rows.Read(source);
            transform?.Apply(row);
            HeifRowReader.Write(row, context.GetRow(y), size.Width, 4 << size.ReductionShift, read.IsDeep, alpha, peak);
            context.CompleteRow();
        }

        return context.Finish();
    }

    private sealed class RequestHost(DecodeRequest request, ImageFormat format) : HeifHost
    {
        internal override CancellationToken CancellationToken => request.CancellationToken;

        internal override void CheckSize(long width, long height, long workingBytes)
        {
            request.CheckSizeWithBuffers(format, width, height, PixelFormat.Rgba64, workingBytes);
        }

        [DoesNotReturn]
        internal override void Fail(string reason, long? offset = null)
        {
            request.Fail(format, reason, offset);
        }

        [DoesNotReturn]
        internal override void FailUnsupported(string reason)
        {
            request.FailUnsupported(format, reason);
        }

        internal override void Ignore(string feature)
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, new DiagnosticLocation(PartName: format.ToString()), deduplicationKey: "ignored:" + feature);
        }
    }
}
