// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>Decodes still pictures of HEIC: HEVC items and grids of them.</summary>
internal sealed class HeicDecoder : HeifPictureDecoder
{
    /// <summary>The bytes of a configuration that do not count as data; parameter sets of still pictures have fewer.</summary>
    private const int SharedConfiguration = 4096;

    public override ImageFormat Format => ImageFormat.Heic;

    protected override bool IsCoded(uint type)
    {
        return type == IsoBmffReader.Code("hvc1"u8) || type == IsoBmffReader.Code("hev1"u8);
    }

    protected override bool IsKnownProperty(uint type)
    {
        return type == IsoBmffReader.Code("hvcC"u8);
    }

    protected override HeifPicture DecodeCoded(IsoBmffReader reader, IsoBmffItem item, byte[] data, Action<int, int, long> checkSize, DecodeRequest request)
    {
        if (!item.TryGetProperty(IsoBmffReader.Code("hvcC"u8), out IsoBmffBox configuration))
        {
            request.Fail(ImageFormat.Heic, "The configuration of a picture is missing.");
        }

        // Tiles share their configuration, which is short.
        if (!reader.TryCount(Math.Max(configuration.Length - SharedConfiguration, 0)))
        {
            request.Fail(ImageFormat.Heic, "The data of the picture items do not fit the file.");
        }

        HevcResult result = HevcIntraDecoder.Decode(
            reader.GetContent(configuration),
            data,
            checkSize,
            request.CancellationToken);
        if (result.Status == HevcStatus.Unsupported)
        {
            request.FailUnsupported(ImageFormat.Heic, result.Message!);
        }

        if (result.Picture is not { } picture)
        {
            request.Fail(ImageFormat.Heic, result.Message!);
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
