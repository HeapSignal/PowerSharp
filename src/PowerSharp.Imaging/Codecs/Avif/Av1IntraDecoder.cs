// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>What became of AV1 data.</summary>
internal enum Av1Status
{
    /// <summary>The frame is decoded.</summary>
    Complete,

    /// <summary>The frame is decoded in part; the rest is empty.</summary>
    Damaged,

    /// <summary>The data break the rules of the format.</summary>
    Invalid,

    /// <summary>The data use something that is not decoded.</summary>
    Unsupported,
}

/// <summary>The outcome of <see cref="Av1IntraDecoder.Decode"/>.</summary>
/// <param name="Status">What became of the data.</param>
/// <param name="Frame">The frame, when there is one.</param>
/// <param name="Message">What is wrong, when something is.</param>
/// <param name="IntactRows">The rows of luma samples above the first damage.</param>
internal readonly record struct Av1Result(Av1Status Status, Av1Frame? Frame, string? Message, int IntactRows = 0);

/// <summary>Decodes a picture of AV1 data that needs no other pictures (AV1 specification, sections 5.3 to 5.12 and 7).</summary>
internal static class Av1IntraDecoder
{
    private const int ObuSequenceHeader = 1;
    private const int ObuTemporalDelimiter = 2;
    private const int ObuFrameHeader = 3;
    private const int ObuTileGroup = 4;
    private const int ObuFrame = 6;
    private const int ObuRedundantFrameHeader = 7;

    /// <summary>Decodes the picture that the first temporal unit of the data shows: of several layers the highest one.</summary>
    /// <param name="data">The OBUs.</param>
    /// <param name="operatingPoint">The operating point, which names the layers that count.</param>
    /// <param name="layer">The spatial layer that is wanted, or -1 for the highest one.</param>
    /// <param name="checkLimits">Gets the width, the height and the bytes of the frame before it is made, and throws when they are too many.</param>
    /// <param name="cancellationToken">Stops the decoder.</param>
    /// <returns>The frame or what is wrong.</returns>
    internal static Av1Result Decode(byte[] data, int operatingPoint, int layer, Action<int, int, long> checkLimits, CancellationToken cancellationToken)
    {
        Av1SequenceHeader? sequence = null;
        Coded? coded = null;
        bool open = false;
        int layers = 0;
        int position = 0;
        while (position < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryReadObu(data, ref position, out Obu obu))
            {
                break;
            }

            if (obu.Type == ObuTemporalDelimiter)
            {
                if (coded is not null)
                {
                    break;
                }

                continue;
            }

            ReadOnlySpan<byte> content = data.AsSpan(obu.Start, obu.Length);
            if (obu.Type == ObuSequenceHeader)
            {
                if (coded is null)
                {
                    sequence = Av1SequenceHeader.Read(content, out string? sequenceError);
                    if (sequence is null)
                    {
                        return new(Av1Status.Invalid, null, sequenceError);
                    }

                    if (operatingPoint >= sequence.OperatingPointIdc.Length)
                    {
                        return new(Av1Status.Invalid, null, "The AV1 data do not have the operating point.");
                    }

                    layers = sequence.OperatingPointIdc[operatingPoint];
                }

                continue;
            }

            bool dropped = obu.HasExtension && layers != 0 && (((layers >> obu.TemporalId) & 1) == 0 || ((layers >> (obu.SpatialId + 8)) & 1) == 0);
            if (dropped || (layer >= 0 && obu.SpatialId > layer))
            {
                continue;
            }

            int groupStart = obu.Start;
            if (!open && (obu.Type is ObuFrameHeader or ObuFrame))
            {
                if (sequence is null)
                {
                    return new(Av1Status.Invalid, null, "The AV1 data have no sequence header.");
                }

                var header = Av1FrameHeader.Read(content, sequence, obu.TemporalId, obu.SpatialId, out string? headerError);
                if (header is null)
                {
                    return new(Av1Status.Invalid, null, headerError);
                }

                if (header.IsInter || header.ShowExistingFrame >= 0 || !header.ShowFrame)
                {
                    return new(Av1Status.Unsupported, null, "The picture needs more than one AV1 frame.");
                }

                // A lower layer that needs no other frame is replaced by the next one before it takes memory.
                coded = new Coded(sequence, header, []);
                open = true;
                groupStart += header.ByteLength;
            }

            if (open && coded is not null && (obu.Type is ObuFrame or ObuTileGroup))
            {
                bool complete = ReadTileGroup(data, groupStart, obu.Start + obu.Length, coded.Header, coded.Tiles);
                if (!complete)
                {
                    break;
                }

                open = coded.Tiles.Count < TileCount(coded.Header);
            }
        }

        if (coded is null)
        {
            return new(Av1Status.Invalid, null, "The AV1 data have no picture.");
        }

        checkLimits(coded.Header.UpscaledWidth, coded.Header.FrameHeight, Av1Frame.MeasureBytes(coded.Sequence, coded.Header));
        return Finish(new Av1Frame(coded.Sequence, coded.Header), data, coded.Tiles, cancellationToken);
    }

    private static int TileCount(Av1FrameHeader header)
    {
        return (header.TileColumnStarts.Length - 1) * (header.TileRowStarts.Length - 1);
    }

    private static bool TryReadObu(ReadOnlySpan<byte> data, ref int position, out Obu obu)
    {
        obu = default;
        int first = data[position++];
        int extension = 0;
        if ((first & 0x80) != 0)
        {
            return false;
        }

        if ((first & 4) != 0)
        {
            if (position >= data.Length)
            {
                return false;
            }

            extension = data[position++];
        }

        int length = data.Length - position;
        if ((first & 2) != 0)
        {
            var reader = new Av1BitReader(data[position..]);
            length = reader.ReadLeb128();
            position += reader.BytePosition;
            if (length < 0 || length > data.Length - position)
            {
                return false;
            }
        }

        obu = new Obu((first >> 3) & 15, (first & 4) != 0, extension >> 5, (extension >> 3) & 3, position, length);
        position += length;
        return true;
    }

    // tile_group_obu. False when the group is damaged; the tiles before that stay.
    private static bool ReadTileGroup(byte[] data, int start, int end, Av1FrameHeader header, List<(int Start, int Length)> tiles)
    {
        int count = TileCount(header);
        int first = 0;
        int last = count - 1;
        var reader = new Av1BitReader(data.AsSpan(start, end - start));
        if (count > 1 && reader.ReadFlag())
        {
            first = (int)reader.ReadBits(header.TileBits);
            last = (int)reader.ReadBits(header.TileBits);
        }

        if (reader.Overrun || first != tiles.Count || last < first || last >= count)
        {
            return false;
        }

        start += reader.BytePosition;
        for (int tile = first; tile <= last; tile++)
        {
            long length = end - start;
            if (tile < last)
            {
                if (length < header.TileSizeBytes)
                {
                    return false;
                }

                length = 1;
                for (int i = 0; i < header.TileSizeBytes; i++)
                {
                    length += (long)data[start + i] << (8 * i);
                }

                start += header.TileSizeBytes;
            }

            if (length <= 0 || length > end - start)
            {
                return false;
            }

            tiles.Add((start, (int)length));
            start += (int)length;
        }

        return true;
    }

    private static Av1Result Finish(Av1Frame frame, byte[] data, List<(int Start, int Length)> tiles, CancellationToken cancellationToken)
    {
        int columns = frame.Header.TileColumnStarts.Length - 1;
        int intact = frame.Header.MiRows;
        string? message = null;
        if (tiles.Count < TileCount(frame.Header))
        {
            message = "Tiles of the AV1 picture are missing.";
            intact = frame.Header.TileRowStarts[tiles.Count / columns];
        }

        for (int i = 0; i < tiles.Count; i++)
        {
            var tile = new Av1TileDecoder(frame, i / columns, i % columns, data, tiles[i].Start, tiles[i].Length);
            int end = tile.Decode(cancellationToken, out string? error);
            if (error is not null)
            {
                message ??= error;
                intact = Math.Min(intact, end);
            }
        }

        if (message is not null)
        {
            // The filters need to know every block, so the rows above the damage stay without them.
            return new(Av1Status.Damaged, frame, message, Math.Min(intact * 4, frame.Header.FrameHeight));
        }

        if (!frame.Header.AllowIntraBlockCopy && !frame.Header.CodedLossless)
        {
            Av1LoopFilter.Apply(frame, cancellationToken);
        }

        ApplyLaterFilters(frame, cancellationToken);
        Av1FilmGrain.Apply(frame, cancellationToken);
        return new(Av1Status.Complete, frame, null, frame.Header.FrameHeight);
    }

    private static void ApplyLaterFilters(Av1Frame frame, CancellationToken cancellationToken)
    {
        int planes = frame.Planes.Length;
        bool scaled = frame.Header.FrameWidth != frame.Header.UpscaledWidth;
        var deblocked = new Av1Plane?[planes];
        for (int plane = 0; plane < planes; plane++)
        {
            if (frame.Restoration[plane] is not null)
            {
                Av1Plane source = frame.Planes[plane];
                deblocked[plane] = scaled ? Av1Restoration.Upscale(frame, source, plane) : source.CopyTo(source.Width);
            }
        }

        Av1Cdef.Apply(frame, cancellationToken);
        for (int plane = 0; plane < planes; plane++)
        {
            if (scaled)
            {
                frame.Planes[plane] = Av1Restoration.Upscale(frame, frame.Planes[plane], plane);
            }

            if (deblocked[plane] is { } before)
            {
                Av1Restoration.Apply(frame, plane, before, cancellationToken);
            }
        }
    }

    private readonly record struct Obu(int Type, bool HasExtension, int TemporalId, int SpatialId, int Start, int Length);

    private sealed record Coded(Av1SequenceHeader Sequence, Av1FrameHeader Header, List<(int Start, int Length)> Tiles);
}
