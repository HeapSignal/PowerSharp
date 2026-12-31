// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// One CODED_IMAGE( ) of ITU-T T.832 clause 8.2: its headers, and the decoding of its tiles into the samples of one plane, or of two
/// when the alpha plane is interleaved.
/// </summary>
internal sealed class JpegXrCodedImage
{
    private const int StartCode = 1;
    private const int MaxTrim = 15;

    private readonly byte[] _data;
    private readonly int _end;
    private readonly int _tilesAt;
    private readonly long[] _offsets;
    private readonly JpegXrPlaneHeader? _alphaPlaneHeader;
    private JpegXrPlane? _plane;

    private JpegXrCodedImage(byte[] data, int end, int tilesAt, long[] offsets, JpegXrHeader header, JpegXrPlaneHeader planeHeader, JpegXrPlaneHeader? alphaPlaneHeader)
    {
        _data = data;
        _end = end;
        _tilesAt = tilesAt;
        _offsets = offsets;
        Header = header;
        PlaneHeader = planeHeader;
        _alphaPlaneHeader = alphaPlaneHeader;
        CompleteRows = (int)Math.Min(header.Height, int.MaxValue);
    }

    internal JpegXrHeader Header { get; }

    internal JpegXrPlaneHeader PlaneHeader { get; }

    internal bool HasAlphaPlane => _alphaPlaneHeader is not null;

    internal JpegXrPlane Plane => _plane ?? throw new InvalidOperationException("The image is not decoded.");

    internal JpegXrPlane? AlphaPlane { get; private set; }

    /// <summary>Gets how many rows from the top have all of their DC coefficients.</summary>
    internal int CompleteRows { get; private set; }

    /// <summary>Gets the offset of the first damage, if any.</summary>
    internal long? DamageOffset { get; private set; }

    internal string DamageReason { get; private set; } = string.Empty;

    /// <summary>The bands that have packets of their own in the frequency order.</summary>
    private int Packets => Header.Frequency ? 4 - PlaneHeader.Bands : 1;

    internal static JpegXrCodedImage Open(byte[] data, int start, int end, bool isAlpha, DecodeRequest request)
    {
        var reader = new JpegXrBitReader(data, start, end);
        var header = JpegXrHeader.Read(reader, request);
        var plane = JpegXrPlaneHeader.Read(reader, header.Depth, isAlpha, request);
        JpegXrPlaneHeader? alpha = header.HasAlphaPlane && !isAlpha ? JpegXrPlaneHeader.Read(reader, header.Depth, alpha: true, request) : null;
        if (!JpegXrOutput.IsConvertible(header.Color, plane))
        {
            request.Fail(ImageFormat.JpegXr, "The colour format of the output does not go with the internal one.", start);
        }

        long tiles = (long)(header.TileColumns.Length - 1) * (header.TileRows.Length - 1);
        long count = tiles * (header.Frequency ? 4 - plane.Bands : 1);
        if ((count > 1 && !header.HasIndex) || count > (long)end - reader.ByteOffset)
        {
            request.Fail(ImageFormat.JpegXr, "The table with the places of the tiles is missing or incomplete.", reader.ByteOffset);
        }

        long[] offsets = new long[count];
        if (header.HasIndex)
        {
            if (reader.Read(16) != StartCode)
            {
                request.Fail(ImageFormat.JpegXr, "The table with the places of the tiles does not start with its code.", reader.ByteOffset);
            }

            foreach (ref long offset in offsets.AsSpan())
            {
                offset = reader.ReadVariableLength();
            }
        }

        // The profile and what may follow it say nothing that the decoder needs.
        long skipped = reader.ReadVariableLength();
        long tilesAt = reader.ByteOffset + skipped;
        if (reader.IsOverrun || skipped > end || tilesAt >= end)
        {
            request.Fail(ImageFormat.JpegXr, "The data ends before the first tile.", end);
        }

        return new JpegXrCodedImage(data, end, (int)tilesAt, offsets, header, plane, alpha);
    }

    /// <summary>The bytes of the arrays that <see cref="Decode"/> makes.</summary>
    internal long MeasureBytes()
    {
        return JpegXrPlane.MeasureBytes(PlaneHeader, Header.MacroblockColumns, Header.MacroblockRows)
            + (_alphaPlaneHeader is null ? 0 : JpegXrPlane.MeasureBytes(_alphaPlaneHeader, Header.MacroblockColumns, Header.MacroblockRows));
    }

    internal void Decode(DecodeRequest request)
    {
        if ((long)Header.MacroblockColumns * Header.MacroblockRows * 256 > Array.MaxLength)
        {
            request.FailUnsupported(ImageFormat.JpegXr, "The image is larger than the decoder supports.");
        }

        var codes = new JpegXrCodes();
        _plane = new JpegXrPlane(PlaneHeader, codes, Header.MacroblockColumns, Header.MacroblockRows);
        AlphaPlane = _alphaPlaneHeader is null ? null : new JpegXrPlane(_alphaPlaneHeader, codes, Header.MacroblockColumns, Header.MacroblockRows);
        int tile = 0;
        for (int row = 0; row + 1 < Header.TileRows.Length; row++)
        {
            for (int column = 0; column + 1 < Header.TileColumns.Length; column++)
            {
                var area = new Tile(Header.TileColumns[column], Header.TileRows[row], Header.TileColumns[column + 1], Header.TileRows[row + 1]);
                DecodeTile(tile * Packets, area, request);
                tile++;
            }
        }

        JpegXrTransform.Reconstruct(_plane, Header, request.CancellationToken);
        if (AlphaPlane is not null)
        {
            JpegXrTransform.Reconstruct(AlphaPlane, Header, request.CancellationToken);
        }
    }

    private void DecodeTile(int packet, Tile area, DecodeRequest request)
    {
        JpegXrPlane plane = Plane;
        ReadOnlySpan<JpegXrPlane> planes = AlphaPlane is { } alpha ? [plane, alpha] : [plane];
        foreach (JpegXrPlane one in planes)
        {
            one.StartTile();
        }

        if (!Header.Frequency)
        {
            DecodeBand(packet, area, Bands.All, planes, request);
            return;
        }

        for (int band = 0; band < Packets; band++)
        {
            // A band refines the bands before it; without one of them the rest of the tile has no meaning.
            if (!DecodeBand(packet + band, area, (Bands)(1 << band), planes, request))
            {
                break;
            }
        }

        // The highpass coefficients are whole only after the flexbits, which come in a packet of their own.
        for (int row = area.Top; row < area.Bottom; row++)
        {
            for (int column = area.Left; column < area.Right; column++)
            {
                foreach (JpegXrPlane one in planes)
                {
                    if (one.Header.HasHighpass)
                    {
                        one.FinishHighpass(Locate(area, column, row));
                    }
                }
            }
        }
    }

    // TILE_SPATIAL( ), TILE_DC( ), TILE_LOWPASS( ), TILE_HIGHPASS( ) and TILE_FLEXBITS( ) of clause 8.7.
    private bool DecodeBand(int packet, Tile area, Bands bands, ReadOnlySpan<JpegXrPlane> planes, DecodeRequest request)
    {
        long start = _tilesAt + Math.Min(_offsets[packet], int.MaxValue);
        if (start >= _end)
        {
            Damage("A tile lies behind the end of the data.", _end, area.Top, bands);
            return false;
        }

        var reader = new JpegXrBitReader(_data, (int)start, _end);
        if (reader.Read(24) != StartCode)
        {
            Damage("A tile does not start with its code.", start, area.Top, bands);
            return false;
        }

        _ = reader.Read(8);
        bool spatial = bands == Bands.All;
        int trim = Header.TrimsFlexbits && (bands & Bands.Flexbits) != 0 ? (int)reader.Read(4) : 0;
        bool corrupt = false;
        foreach (JpegXrPlane plane in planes)
        {
            if ((bands & Bands.Dc) != 0)
            {
                plane.ReadDcHeader(reader);
            }

            if ((bands & Bands.Lowpass) != 0 && plane.Header.HasLowpass)
            {
                plane.ReadLowpassHeader(reader);
            }

            if ((bands & Bands.Highpass) != 0 && plane.Header.HasHighpass)
            {
                plane.ReadHighpassHeader(reader);
            }

            corrupt |= plane.IsCorrupt;
        }

        for (int row = area.Top; row < area.Bottom; row++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            for (int column = area.Left; column < area.Right; column++)
            {
                JpegXrMacroblock at = Locate(area, column, row);
                foreach (JpegXrPlane plane in planes)
                {
                    ReadMacroblock(plane, reader, at, bands, spatial, trim);
                    corrupt |= plane.IsCorrupt;
                }

                if (corrupt || reader.IsOverrun)
                {
                    Damage(corrupt ? "A tile holds a value out of range." : "A tile ends before its last macroblock.", Math.Min(reader.ByteOffset, _end), row, bands);
                    return false;
                }
            }
        }

        return true;
    }

    private static void ReadMacroblock(JpegXrPlane plane, JpegXrBitReader reader, in JpegXrMacroblock at, Bands bands, bool spatial, int trim)
    {
        bool lowpass = (bands & Bands.Lowpass) != 0 && plane.Header.HasLowpass;
        bool highpass = (bands & Bands.Highpass) != 0 && plane.Header.HasHighpass;
        if (lowpass)
        {
            plane.ReadLowpassSet(reader, at);
        }

        if (highpass)
        {
            plane.ReadHighpassSet(reader, at);
        }

        if ((bands & Bands.Dc) != 0)
        {
            plane.ReadDc(reader, at);
        }

        if (lowpass)
        {
            plane.ReadLowpass(reader, at);
        }

        if (highpass)
        {
            plane.ReadHighpass(reader, at, spatial && plane.Header.HasFlexbits, Math.Min(trim, MaxTrim));
            if (spatial)
            {
                plane.FinishHighpass(at);
            }
        }
        else if (bands == Bands.Flexbits && plane.Header.HasFlexbits)
        {
            plane.ReadFlexbits(reader, at, trim);
        }
    }

    private JpegXrMacroblock Locate(Tile area, int column, int row)
    {
        int inTile = column - area.Left;
        bool starts = inTile % 16 == 0;
        return new JpegXrMacroblock(
            column,
            row,
            (row * Header.MacroblockColumns) + column,
            IsLeftEdge: inTile == 0,
            IsTopEdge: row == area.Top,
            StartsTotals: starts,
            Adapts: starts || column == area.Right - 1);
    }

    // Damage of the DC coefficients ends the picture at its row, less what the filters mix into it from below. Damage of the finer
    // bands costs detail only.
    private void Damage(string reason, long offset, int macroblockRow, Bands bands)
    {
        if (DamageOffset is null)
        {
            DamageOffset = offset;
            DamageReason = reason;
        }

        if ((bands & Bands.Dc) != 0)
        {
            int mixed = Header.Overlap switch { 0 => 0, 1 => 2, _ => 10 };
            long complete = ((long)macroblockRow * 16) - mixed - Header.Top;
            CompleteRows = (int)Math.Clamp(complete, 0, CompleteRows);
        }
    }

    [Flags]
    private enum Bands
    {
        Dc = 1,
        Lowpass = 2,
        Highpass = 4,
        Flexbits = 8,
        All = 15,
    }

    private readonly record struct Tile(int Left, int Top, int Right, int Bottom);
}
