// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>What became of HEVC data.</summary>
internal enum HevcStatus
{
    /// <summary>The picture is decoded.</summary>
    Complete,

    /// <summary>The picture is decoded in part; the rest is empty.</summary>
    Damaged,

    /// <summary>The data break the rules of the format.</summary>
    Invalid,

    /// <summary>The data use something that is not decoded.</summary>
    Unsupported,
}

/// <summary>A decoded picture.</summary>
/// <param name="Width">The columns of the first plane.</param>
/// <param name="Height">The rows of the first plane.</param>
/// <param name="LumaDepth">The bits of a sample of the first plane.</param>
/// <param name="ChromaDepth">The bits of a sample of the other planes.</param>
/// <param name="ChromaShiftX">The binary logarithm of the luma columns for one chroma column.</param>
/// <param name="ChromaShiftY">The binary logarithm of the luma rows for one chroma row.</param>
/// <param name="ChromaLocation">chroma_sample_loc_type of clause E.3.1: where the chroma samples of 4:2:0 lie.</param>
/// <param name="Planes">The planes: Y, or Y, Cb and Cr.</param>
/// <param name="Color">What the data say about the meaning of the numbers; what the file says goes before it.</param>
internal sealed record HevcPicture(
    int Width,
    int Height,
    int LumaDepth,
    int ChromaDepth,
    int ChromaShiftX,
    int ChromaShiftY,
    int ChromaLocation,
    HeifPlane[] Planes,
    HevcColor Color);

/// <summary>The outcome of <see cref="HevcIntraDecoder.Decode"/>.</summary>
/// <param name="Status">What became of the data.</param>
/// <param name="Picture">The picture, when there is one.</param>
/// <param name="Message">What is wrong, when something is.</param>
/// <param name="IntactRows">The rows of the first plane above the first damage.</param>
internal readonly record struct HevcResult(HevcStatus Status, HevcPicture? Picture, string? Message, int IntactRows = 0);

/// <summary>
/// Decodes a picture of HEVC data that needs no other pictures: the profiles Main, Main 10 and Main Still Picture of ITU-T H.265
/// (01/2026), and the intra tools of the format range extensions up to 12 bits in 4:0:0, 4:2:0, 4:2:2 and 4:4:4.
/// </summary>
internal sealed class HevcIntraDecoder
{
    private const int NalLastSlice = 9;
    private const int NalFirstRandomAccess = 16;
    private const int NalLastRandomAccess = 21;
    private const int NalSequenceParameters = 33;
    private const int NalPictureParameters = 34;
    private const int NalEndOfSequence = 36;
    private const int NalEndOfBitstream = 37;
    private const int ConfigurationHeader = 23;

    private readonly HevcSequenceParameters?[] _sequences = new HevcSequenceParameters?[16];
    private readonly HevcPictureParameters?[] _pictures = new HevcPictureParameters?[64];
    private readonly Action<int, int, long> _checkLimits;
    private readonly CancellationToken _cancellationToken;
    private string? _parameterError;
    private HevcFrame? _frame;
    private HevcSliceDecoder? _slices;
    private HevcSliceHeader? _header;
    private string? _damage;

    private HevcIntraDecoder(Action<int, int, long> checkLimits, CancellationToken cancellationToken)
    {
        _checkLimits = checkLimits;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Decodes the first picture of an item.</summary>
    /// <param name="configuration">The content of the <c>hvcC</c> box (ISO/IEC 14496-15 clause 8.3.2).</param>
    /// <param name="data">The data of the item: NAL units, each behind its length.</param>
    /// <param name="checkLimits">Gets the width, the height and the bytes of the picture before it is made, and throws when they are too many.</param>
    /// <param name="cancellationToken">Stops the decoder.</param>
    /// <returns>The picture or what is wrong.</returns>
    internal static HevcResult Decode(ReadOnlySpan<byte> configuration, ReadOnlySpan<byte> data, Action<int, int, long> checkLimits, CancellationToken cancellationToken)
    {
        var decoder = new HevcIntraDecoder(checkLimits, cancellationToken);
        if (configuration.Length < ConfigurationHeader)
        {
            return new(HevcStatus.Invalid, null, "The configuration of the HEVC data ends early.");
        }

        decoder.ReadConfiguration(configuration);
        return decoder.DecodeUnits(data, (configuration[21] & 3) + 1);
    }

    private void ReadConfiguration(ReadOnlySpan<byte> configuration)
    {
        int arrays = configuration[ConfigurationHeader - 1];
        ReadOnlySpan<byte> rest = configuration[ConfigurationHeader..];
        for (; arrays > 0 && rest.Length >= 3; arrays--)
        {
            int count = (rest[1] << 8) | rest[2];
            rest = rest[3..];
            for (; count > 0; count--)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if (!TryTakeUnit(ref rest, 2, out ReadOnlySpan<byte> unit))
                {
                    return;
                }

                ReadParameters(unit);
            }
        }
    }

    private static bool TryTakeUnit(ref ReadOnlySpan<byte> data, int lengthSize, out ReadOnlySpan<byte> unit)
    {
        unit = default;
        if (data.Length < lengthSize)
        {
            return false;
        }

        uint length = 0;
        for (int i = 0; i < lengthSize; i++)
        {
            length = (length << 8) | data[i];
        }

        data = data[lengthSize..];
        bool complete = length <= data.Length;
        int taken = complete ? (int)length : data.Length;
        unit = data[..taken];
        data = data[taken..];

        // The rest of a unit that is cut off still holds the first rows of a picture.
        return complete || taken > 0;
    }

    private HevcResult DecodeUnits(ReadOnlySpan<byte> data, int lengthSize)
    {
        while (TryTakeUnit(ref data, lengthSize, out ReadOnlySpan<byte> unit))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!TryReadHeader(unit, out int type))
            {
                continue;
            }

            if (type is NalSequenceParameters or NalPictureParameters)
            {
                if (_frame is null)
                {
                    ReadParameters(unit);
                }
            }
            else if (type is <= NalLastSlice or (>= NalFirstRandomAccess and <= NalLastRandomAccess))
            {
                HevcResult? end = DecodeSlice(unit, type, out bool isNextPicture);
                if (end is { } result)
                {
                    return result;
                }

                if (isNextPicture)
                {
                    break;
                }
            }
            else if (type is NalEndOfSequence or NalEndOfBitstream && _frame is not null)
            {
                break;
            }
        }

        return _frame is null ? new(HevcStatus.Invalid, null, _parameterError ?? "The HEVC data have no picture.") : Finish(_frame);
    }

    // The first layer is a picture of its own; the others are left out.
    private static bool TryReadHeader(ReadOnlySpan<byte> unit, out int type)
    {
        type = unit.Length > 2 ? (unit[0] >> 1) & 63 : 0;
        return unit.Length > 2 && (unit[0] & 0x80) == 0 && (((unit[0] & 1) << 5) | (unit[1] >> 3)) == 0;
    }

    private void ReadParameters(ReadOnlySpan<byte> unit)
    {
        if (!TryReadHeader(unit, out int type) || type is not (NalSequenceParameters or NalPictureParameters))
        {
            return;
        }

        byte[] payload = RemovePrevention(unit, out int length);
        string? error;
        if (type == NalSequenceParameters)
        {
            var sequence = HevcSequenceParameters.Read(payload.AsSpan(0, length), out error);
            if (sequence is not null)
            {
                _sequences[sequence.Id] = sequence;
            }
        }
        else
        {
            var picture = HevcPictureParameters.Read(payload.AsSpan(0, length), out error);
            if (picture is not null)
            {
                _pictures[picture.Id] = picture;
            }
        }

        _parameterError ??= error;
    }

    // Clause 7.3.1.1: the payload without the two bytes of the header and without the bytes that keep start codes out.
    private static byte[] RemovePrevention(ReadOnlySpan<byte> unit, out int length)
    {
        ReadOnlySpan<byte> source = unit[2..];
        byte[] payload = new byte[source.Length];
        length = 0;
        while (true)
        {
            int at = source.IndexOf((ReadOnlySpan<byte>)[0, 0, 3]);
            int take = at < 0 ? source.Length : at + 2;
            source[..take].CopyTo(payload.AsSpan(length));
            length += take;
            if (at < 0)
            {
                return payload;
            }

            source = source[(at + 3)..];
        }
    }

    private HevcResult? DecodeSlice(ReadOnlySpan<byte> unit, int type, out bool isNextPicture)
    {
        isNextPicture = false;
        byte[] payload = RemovePrevention(unit, out int length);
        ReadOnlySpan<byte> content = payload.AsSpan(0, length);
        int id = HevcSliceHeader.ReadPictureParameterId(content, type, out bool first);
        if (first && _frame is not null)
        {
            isNextPicture = true;
            return null;
        }

        if (_frame is null)
        {
            HevcResult? failure = StartPicture(id);
            if (failure is not null)
            {
                return failure;
            }
        }

        HevcFrame frame = _frame!;
        if (id != frame.Picture.Id)
        {
            _damage ??= "A slice of the HEVC data names other parameters than the first one.";
            return null;
        }

        var header = HevcSliceHeader.Read(content, type, frame.Sequence, frame.Picture, frame.Layout, _header, out string? error, out bool unsupported);
        if (header is null)
        {
            _damage ??= error;
            return unsupported ? new(HevcStatus.Unsupported, null, error) : null;
        }

        _header = header;
        if (!_slices!.Decode(payload, length, header, _cancellationToken))
        {
            _damage ??= "A slice of the HEVC data is damaged.";
        }

        return null;
    }

    private HevcResult? StartPicture(int id)
    {
        HevcPictureParameters? picture = id is >= 0 and < 64 ? _pictures[id] : null;
        HevcSequenceParameters? sequence = picture is null ? null : _sequences[picture.SequenceId];
        if (picture is null || sequence is null)
        {
            return new(HevcStatus.Invalid, null, _parameterError ?? "The HEVC data do not have the parameters of the picture.");
        }

        if ((sequence.Unsupported ?? picture.Unsupported) is { } unsupported)
        {
            return new(HevcStatus.Unsupported, null, unsupported);
        }

        if (picture.QuantizerDeltaDepth > sequence.Log2CodingTree - sequence.Log2MinCodingBlock
            || picture.ChromaOffsetDepth > sequence.Log2CodingTree - sequence.Log2MinCodingBlock
            || picture.Log2MaxTransformSkip > Math.Max(sequence.Log2MaxTransform, 2)
            || (picture.CrossComponentPrediction && sequence.ChromaFormat != 3))
        {
            return new(HevcStatus.Invalid, null, "The parameters of the HEVC data do not go together.");
        }

        _checkLimits(sequence.CroppedWidth, sequence.CroppedHeight, HevcFrame.MeasureBytes(sequence));
        var layout = HevcLayout.Create(sequence, picture);
        if (layout is null)
        {
            return new(HevcStatus.Invalid, null, "The tiles of the HEVC data do not fit in the picture.");
        }

        _frame = new HevcFrame(sequence, picture, layout);
        _slices = new HevcSliceDecoder(_frame);
        return null;
    }

    private HevcResult Finish(HevcFrame frame)
    {
        HevcSequenceParameters sequence = frame.Sequence;
        if (frame.Slices.Count == 0)
        {
            return new(HevcStatus.Invalid, null, _damage ?? "The HEVC data have no picture.");
        }

        int missing = frame.SliceOf.AsSpan().IndexOf(-1);
        int intact = missing < 0 ? sequence.Height : (missing / frame.Layout.Columns) << sequence.Log2CodingTree;
        if (missing >= 0)
        {
            // The filters would take samples of the missing blocks in.
            intact = Math.Max(intact - 8, 0);
            _damage ??= "The HEVC data do not have all blocks of the picture.";
        }

        HevcDeblockingFilter.Apply(frame, _cancellationToken);
        HevcSaoFilter.Apply(frame, _cancellationToken);
        frame.Crop();
        var picture = new HevcPicture(
            sequence.CroppedWidth,
            sequence.CroppedHeight,
            sequence.LumaDepth,
            sequence.ChromaDepth,
            sequence.ChromaShiftX,
            sequence.ChromaShiftY,
            sequence.ChromaLocation,
            frame.Planes,
            sequence.Color);
        intact = Math.Clamp(intact - sequence.CropTop, 0, sequence.CroppedHeight);
        return _damage is null ? new(HevcStatus.Complete, picture, null, intact) : new(HevcStatus.Damaged, picture, _damage, intact);
    }
}
