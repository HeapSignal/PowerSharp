// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Decodes still pictures of AVIF 1.1: AV1 items and grids of them.</summary>
internal sealed class AvifDecoder : HeifPictureDecoder
{
    public override ImageFormat Format => ImageFormat.Avif;

    protected override bool IsCoded(uint type)
    {
        return type == IsoBmffReader.Code("av01"u8);
    }

    protected override bool IsKnownProperty(uint type)
    {
        return type == IsoBmffReader.Code("av1C"u8) || type == IsoBmffReader.Code("a1op"u8) || type == IsoBmffReader.Code("lsel"u8);
    }

    protected override HeifPicture DecodeCoded(IsoBmffReader reader, IsoBmffItem item, byte[] data, DecodeRequest request)
    {
        // Which operating point and which layer are the picture; 0xFFFF stands for all layers, of which the highest is shown.
        int point = item.TryGetProperty(IsoBmffReader.Code("a1op"u8), out IsoBmffBox pointBox) && pointBox.Length > 0 ? reader.GetContent(pointBox)[0] : 0;
        int layer = item.TryGetProperty(IsoBmffReader.Code("lsel"u8), out IsoBmffBox layerBox) && layerBox.Length > 1
            ? (reader.GetContent(layerBox)[0] << 8) | reader.GetContent(layerBox)[1]
            : ushort.MaxValue;
        Av1Result result = Av1IntraDecoder.Decode(
            data,
            point,
            layer == ushort.MaxValue ? -1 : layer,
            (width, height, bytes) => CheckLimits(width, height, bytes, request),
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
        return new HeifPicture
        {
            Width = frame.Header.UpscaledWidth,
            Height = frame.Header.FrameHeight,
            BitDepth = sequence.BitDepth,
            ChromaBitDepth = sequence.BitDepth,
            SubsamplingX = sequence.SubsamplingX,
            SubsamplingY = sequence.SubsamplingY,
            Planes = [.. frame.Planes.Select(static plane => new HeifPlane(plane.Samples, plane.Stride, plane.Width, plane.Height))],
            Color = new HeifColor(sequence.ColorPrimaries, sequence.TransferCharacteristics, sequence.MatrixCoefficients, sequence.FullRange),
            Damage = result.Message,
            IntactRows = result.IntactRows,
        };
    }
}
