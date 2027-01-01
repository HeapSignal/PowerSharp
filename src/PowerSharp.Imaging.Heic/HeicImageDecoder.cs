// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Heic;

/// <summary>Decodes still pictures of HEIC: HEVC items and grids of them.</summary>
/// <remarks>
/// H.265 is covered by patents, and the license of this code grants no right to them (D-212). The assembly is therefore not published. It reaches PowerSharp through
/// <see cref="ICustomImageDecoder"/> alone, as the decoder of any application does.
/// </remarks>
public sealed class HeicImageDecoder : ICustomImageDecoder
{
    private readonly Reader _reader = new();

    /// <inheritdoc/>
    public ImageFormat Format => ImageFormat.Heic;

    /// <inheritdoc/>
    public DecodedImage Decode(ReadOnlySpan<byte> data, ImageDecoderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _reader.Decode(data.ToArray(), context);
    }

    // The samples of the image, which are RGB already.
    private static DecodedImage Store(HeifImage image, ImageDecoderContext context)
    {
        bool alpha = image.Alpha is not null;
        PixelFormat format = image.IsDeep
            ? (alpha ? PixelFormat.Rgba64 : PixelFormat.Rgb48)
            : (alpha ? PixelFormat.Rgba32 : PixelFormat.Rgb24);
        long stride = format.GetRowBytes(image.Width);
        if (stride * image.Height > Array.MaxLength)
        {
            throw new NotSupportedException("The picture has more pixels than one buffer holds.");
        }

        context.CheckSize(image.Width, image.Height, stride * image.Height);
        byte[] pixels = new byte[stride * image.Height];
        int peak = image.IsDeep ? ushort.MaxValue : byte.MaxValue;
        var rows = new HeifRowReader(image, peak);
        for (int y = 0; y < image.IntactRows; y++)
        {
            if (y % 64 == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
            }

            HeifRowReader.Write(rows.Read(y), pixels.AsSpan((int)(y * stride), (int)stride), image.Width, 4, image.IsDeep, alpha, peak);
        }

        return new DecodedImage(image.Width, image.Height, format, pixels)
        {
            CompleteRows = image.IntactRows,
            Orientation = image.Orientation,
            IccProfile = image.IccProfile,
            ColorPrimaries = image.HasProfile ? 2 : image.Color.Primaries,
            TransferCharacteristics = image.HasProfile ? 2 : image.Color.Transfer,
            PeakLuminance = image.PeakLuminance,
            BlackLuminance = image.BlackLuminance,
        };
    }

    private sealed class Reader : HeifPictureReader
    {
        // The bytes of a configuration that do not count as data; parameter sets of still pictures have fewer.
        private const int SharedConfiguration = 4096;

        internal DecodedImage Decode(byte[] data, ImageDecoderContext context)
        {
            return Store(Read(data, data.Length, new ContextHost(context)), context);
        }

        protected override bool IsCoded(uint type)
        {
            return type == IsoBmffReader.Code("hvc1"u8) || type == IsoBmffReader.Code("hev1"u8);
        }

        protected override bool IsKnownProperty(uint type)
        {
            return type == IsoBmffReader.Code("hvcC"u8);
        }

        protected override HeifPicture DecodeCoded(IsoBmffReader reader, IsoBmffItem item, byte[] data, Action<int, int, long> checkSize, HeifHost host)
        {
            if (!item.TryGetProperty(IsoBmffReader.Code("hvcC"u8), out IsoBmffBox configuration))
            {
                host.Fail("The configuration of a picture is missing.");
            }

            // Tiles share their configuration, which is short.
            if (!reader.TryCount(Math.Max(configuration.Length - SharedConfiguration, 0)))
            {
                host.Fail("The data of the picture items do not fit the file.");
            }

            HevcResult result = HevcIntraDecoder.Decode(
                reader.GetContent(configuration),
                data,
                checkSize,
                host.CancellationToken);
            if (result.Status == HevcStatus.Unsupported)
            {
                host.FailUnsupported(result.Message!);
            }

            if (result.Picture is not { } picture)
            {
                host.Fail(result.Message!);
                return null!;
            }

            // Figure E.1: the odd types lie between two columns, the others on the first one, as the samples of 4:2:2 do.
            int location = picture.ChromaShiftY == 0 ? 0 : picture.ChromaLocation;
            return new HeifPicture
            {
                Width = picture.Width,
                Height = picture.Height,
                BitDepth = picture.LumaDepth,
                ChromaBitDepth = picture.ChromaDepth,
                SubsamplingX = picture.ChromaShiftX,
                SubsamplingY = picture.ChromaShiftY,
                ChromaColumn = (location & 1) != 0 ? HeifChromaPlace.Middle : HeifChromaPlace.First,
                ChromaRow = location switch
                {
                    2 or 3 => HeifChromaPlace.First,
                    4 or 5 => HeifChromaPlace.Second,
                    _ => HeifChromaPlace.Middle,
                },
                Planes = picture.Planes,
                Color = new HeifColor(picture.Color.Primaries, picture.Color.Transfer, picture.Color.Matrix, picture.Color.FullRange),
                Damage = result.Message,
                IntactRows = result.IntactRows,
            };
        }
    }

    private sealed class ContextHost(ImageDecoderContext context) : HeifHost
    {
        internal override CancellationToken CancellationToken => context.CancellationToken;

        internal override void CheckSize(long width, long height, long workingBytes)
        {
            context.CheckSize(width, height, workingBytes);
        }

        [DoesNotReturn]
        internal override void Fail(string reason, long? offset = null)
        {
            throw new InvalidDataException(reason);
        }

        [DoesNotReturn]
        internal override void FailUnsupported(string reason)
        {
            throw new NotSupportedException(reason);
        }

        // The picture shows without the feature, and the library has no place for the note.
        internal override void Ignore(string feature)
        {
        }
    }
}
