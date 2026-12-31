// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>OUTPUT_CLR_FMT of ITU-T T.832 table 22; the first four values are those of INTERNAL_CLR_FMT (table 28) too.</summary>
internal enum JpegXrColor
{
    Luma = 0,
    Yuv420 = 1,
    Yuv422 = 2,
    Yuv444 = 3,
    Cmyk = 4,
    CmykDirect = 5,
    Components = 6,
    Rgb = 7,
    Rgbe = 8,
}

/// <summary>OUTPUT_BITDEPTH of ITU-T T.832 table 23.</summary>
internal enum JpegXrDepth
{
    White1 = 0,
    Unsigned8 = 1,
    Unsigned16 = 2,
    Fixed16 = 3,
    Half = 4,
    Fixed32 = 6,
    Float32 = 7,
    Bits555 = 8,
    Bits10 = 9,
    Bits565 = 10,
    Black1 = 15,
}

/// <summary>The quantization parameters of one band: a set of one value for each component, or several such sets.</summary>
internal sealed class JpegXrQuantizers
{
    internal const int MaxSets = 16;

    private readonly byte[] _values = new byte[MaxSets * JpegXrPlaneHeader.MaxComponents];

    internal int Count { get; private set; } = 1;

    internal byte this[int set, int component] => _values[(set * JpegXrPlaneHeader.MaxComponents) + component];

    /// <summary>DC_QP( ), LP_QP( ) and HP_QP( ) of tables 32, 34 and 35. False when a reserved mode is used.</summary>
    internal bool Read(JpegXrBitReader reader, int sets, int components)
    {
        Count = sets;
        for (int set = 0; set < sets; set++)
        {
            Span<byte> values = _values.AsSpan(set * JpegXrPlaneHeader.MaxComponents, components);
            uint mode = components == 1 ? 0 : reader.Read(2);
            switch (mode)
            {
                case 0:
                    values.Fill((byte)reader.Read(8));
                    break;
                case 1:
                    values[0] = (byte)reader.Read(8);
                    values[1..].Fill((byte)reader.Read(8));
                    break;
                case 2:
                    for (int i = 0; i < values.Length; i++)
                    {
                        values[i] = (byte)reader.Read(8);
                    }

                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    internal void CopyFrom(JpegXrQuantizers other)
    {
        Count = other.Count;
        other._values.CopyTo(_values, 0);
    }
}

/// <summary>IMAGE_PLANE_HEADER( ) of ITU-T T.832 clause 8.4.</summary>
internal sealed class JpegXrPlaneHeader
{
    /// <summary>The components that the model weights of table 116 reach to.</summary>
    internal const int MaxComponents = 16;

    /// <summary>Gets the internal colour format; <see cref="JpegXrColor.Cmyk"/> stands for YUVK.</summary>
    internal JpegXrColor Color { get; private init; }

    internal int Components { get; private init; }

    internal bool Scaled { get; private init; }

    /// <summary>Gets BANDS_PRESENT: 0 all, 1 without flexbits, 2 DC and lowpass, 3 DC only.</summary>
    internal int Bands { get; private init; }

    internal bool HasLowpass => Bands < 3;

    internal bool HasHighpass => Bands < 2;

    internal bool HasFlexbits => Bands == 0;

    internal int CenteringX { get; private init; }

    internal int CenteringY { get; private init; }

    internal int ShiftBits { get; private init; }

    internal int MantissaBits { get; private init; }

    internal int ExponentBias { get; private init; }

    internal JpegXrQuantizers Dc { get; } = new();

    internal JpegXrQuantizers Lowpass { get; } = new();

    internal JpegXrQuantizers Highpass { get; } = new();

    internal bool DcUniform { get; private set; }

    internal bool LowpassUniform { get; private set; }

    internal bool HighpassUniform { get; private set; }

    /// <summary>Gets a value indicating whether U and V have half the columns of Y.</summary>
    internal bool HalfWidthChroma => Color is JpegXrColor.Yuv420 or JpegXrColor.Yuv422;

    internal static JpegXrPlaneHeader Read(JpegXrBitReader reader, JpegXrDepth depth, bool alpha, DecodeRequest request)
    {
        var color = (JpegXrColor)reader.Read(3);
        bool scaled = reader.ReadFlag();
        uint bands = reader.Read(4);
        if (color is JpegXrColor.CmykDirect or > JpegXrColor.Components || bands > 3 || (alpha && color != JpegXrColor.Luma))
        {
            request.Fail(ImageFormat.JpegXr, "The header of an image plane has a reserved value.", reader.ByteOffset);
        }

        int components = 1;
        int centeringX = 0;
        int centeringY = 0;
        switch (color)
        {
            case JpegXrColor.Yuv420:
            case JpegXrColor.Yuv422:
            case JpegXrColor.Yuv444:
                components = 3;
                centeringX = (int)reader.Read(4) & 7;
                centeringY = (int)reader.Read(4) & 7;
                break;
            case JpegXrColor.Cmyk:
                components = 4;
                break;
            case JpegXrColor.Components:
                components = (int)reader.Read(4) + 1;
                uint extension = reader.Read(components == 16 ? 12 : 4);
                components += components == 16 ? (int)extension : 0;
                break;
            default:
                break;
        }

        if (components > MaxComponents)
        {
            request.FailUnsupported(ImageFormat.JpegXr, "Images of more than 16 components are not supported.", reader.ByteOffset);
        }

        int shift = depth is JpegXrDepth.Unsigned16 or JpegXrDepth.Fixed16 or JpegXrDepth.Fixed32 ? (int)reader.Read(8) : 0;
        int mantissa = depth == JpegXrDepth.Float32 ? (int)reader.Read(8) : 0;
        int bias = depth == JpegXrDepth.Float32 ? (sbyte)reader.Read(8) : 0;
        if (shift > 31 || mantissa > 23)
        {
            request.Fail(ImageFormat.JpegXr, "The header of an image plane has a scaling out of range.", reader.ByteOffset);
        }

        var header = new JpegXrPlaneHeader
        {
            Color = color,
            Components = components,
            Scaled = scaled,
            Bands = (int)bands,
            CenteringX = centeringX,
            CenteringY = centeringY,
            ShiftBits = shift,
            MantissaBits = mantissa,
            ExponentBias = bias,
        };
        if (!header.ReadQuantizers(reader))
        {
            request.Fail(ImageFormat.JpegXr, "The header of an image plane has a reserved quantization mode.", reader.ByteOffset);
        }

        reader.Align();
        return header;
    }

    private bool ReadQuantizers(JpegXrBitReader reader)
    {
        DcUniform = reader.ReadFlag();
        if (DcUniform && !Dc.Read(reader, 1, Components))
        {
            return false;
        }

        if (HasLowpass)
        {
            _ = reader.ReadFlag();
            LowpassUniform = reader.ReadFlag();
            if (LowpassUniform && !Lowpass.Read(reader, 1, Components))
            {
                return false;
            }
        }

        if (HasHighpass)
        {
            _ = reader.ReadFlag();
            HighpassUniform = reader.ReadFlag();
            if (HighpassUniform && !Highpass.Read(reader, 1, Components))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>IMAGE_HEADER( ) of ITU-T T.832 clause 8.3.</summary>
internal sealed class JpegXrHeader
{
    private const uint SignatureHigh = 0x574D5048;
    private const uint SignatureLow = 0x4F544F00;

    internal bool HardTiles { get; private init; }

    internal bool Frequency { get; private init; }

    internal bool HasIndex { get; private init; }

    internal int Overlap { get; private init; }

    internal bool TrimsFlexbits { get; private init; }

    /// <summary>Gets a value indicating whether the codestream of a packed format holds red where the standard has red; without the flag red and blue are exchanged.</summary>
    internal bool RedBlueNotSwapped { get; private init; }

    internal bool Premultiplied { get; private init; }

    internal bool HasAlphaPlane { get; private init; }

    internal JpegXrColor Color { get; private init; }

    internal JpegXrDepth Depth { get; private init; }

    internal long Width { get; private init; }

    internal long Height { get; private init; }

    internal int Top { get; private set; }

    internal int Left { get; private set; }

    /// <summary>Gets the width of the coded image in macroblocks.</summary>
    internal int MacroblockColumns { get; private set; }

    /// <summary>Gets the height of the coded image in macroblocks.</summary>
    internal int MacroblockRows { get; private set; }

    /// <summary>Gets the first macroblock column of each tile column, with the end behind the last.</summary>
    internal int[] TileColumns { get; private set; } = [];

    /// <summary>Gets the first macroblock row of each tile row, with the end behind the last.</summary>
    internal int[] TileRows { get; private set; } = [];

    internal static JpegXrHeader Read(JpegXrBitReader reader, DecodeRequest request)
    {
        bool signature = reader.Read(32) == SignatureHigh;
        signature &= reader.Read(32) == SignatureLow;
        if (!signature)
        {
            request.Fail(ImageFormat.JpegXr, "The coded image does not start with its signature.", reader.ByteOffset);
        }

        uint flags = reader.Read(24);
        var color = (JpegXrColor)reader.Read(4);
        var depth = (JpegXrDepth)reader.Read(4);
        bool shortHeader = Bit(flags, 7);
        int dimensionBits = shortHeader ? 16 : 32;
        var header = new JpegXrHeader
        {
            HardTiles = Bit(flags, 19),
            Frequency = Bit(flags, 14),
            HasIndex = Bit(flags, 10),
            Overlap = (int)(flags >> 8) & 3,
            TrimsFlexbits = Bit(flags, 4),
            RedBlueNotSwapped = Bit(flags, 2),
            Premultiplied = Bit(flags, 1),
            HasAlphaPlane = Bit(flags, 0),
            Color = color,
            Depth = depth,
            Width = (long)reader.Read(dimensionBits) + 1,
            Height = (long)reader.Read(dimensionBits) + 1,
        };
        if (color > JpegXrColor.Rgbe || header.Overlap == 3 || !IsCombined(color, depth))
        {
            request.Fail(ImageFormat.JpegXr, "The image header has a reserved value or combination of values.", reader.ByteOffset);
        }

        header.ReadGeometry(reader, tiled: Bit(flags, 15), windowed: Bit(flags, 5), shortHeader ? 8 : 16, request);
        return header;
    }

    private static bool Bit(uint flags, int bit)
    {
        return ((flags >> bit) & 1) != 0;
    }

    // Table 176.
    private static bool IsCombined(JpegXrColor color, JpegXrDepth depth)
    {
        return depth switch
        {
            JpegXrDepth.White1 or JpegXrDepth.Black1 => color == JpegXrColor.Luma,
            JpegXrDepth.Bits555 or JpegXrDepth.Bits565 => color == JpegXrColor.Rgb,
            JpegXrDepth.Unsigned8 => true,
            JpegXrDepth.Bits10 => color is JpegXrColor.Luma or JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444 or JpegXrColor.Rgb,
            JpegXrDepth.Unsigned16 => color != JpegXrColor.Rgbe,
            JpegXrDepth.Fixed16 => color is JpegXrColor.Luma or JpegXrColor.Yuv444 or JpegXrColor.Rgb,
            JpegXrDepth.Fixed32 or JpegXrDepth.Half or JpegXrDepth.Float32 => color is JpegXrColor.Luma or JpegXrColor.Rgb,
            _ => false,
        };
    }

    private static int[]? ReadTiles(JpegXrBitReader reader, int count, int bits, long total)
    {
        int[] starts = new int[count + 1];
        long at = 0;
        for (int i = 1; i < count; i++)
        {
            uint size = reader.Read(bits);
            at += size;
            if (size == 0 || at >= total)
            {
                return null;
            }

            starts[i] = (int)at;
        }

        starts[count] = (int)total;
        return starts;
    }

    private void ReadGeometry(JpegXrBitReader reader, bool tiled, bool windowed, int tileBits, DecodeRequest request)
    {
        int columns = tiled ? (int)reader.Read(12) + 1 : 1;
        int rows = tiled ? (int)reader.Read(12) + 1 : 1;

        // The tile sizes come before the margins that give the size of the whole, so they are read once more afterwards.
        JpegXrBitReader sizes = reader.Fork();
        reader.Skip((columns + rows - 2) * tileBits);
        long width = Width;
        long height = Height;
        if (windowed)
        {
            Top = (int)reader.Read(6);
            Left = (int)reader.Read(6);
            height += Top + reader.Read(6);
            width += Left + reader.Read(6);
        }
        else
        {
            height = (height + 15) & ~15L;
            width = (width + 15) & ~15L;
        }

        if ((width & 15) != 0 || (height & 15) != 0 || reader.IsOverrun)
        {
            request.Fail(ImageFormat.JpegXr, "The margins of the image do not complete its macroblocks.", reader.ByteOffset);
        }

        if (width > int.MaxValue || height > int.MaxValue)
        {
            request.FailUnsupported(ImageFormat.JpegXr, "The image is larger than the decoder supports.", reader.ByteOffset);
        }

        MacroblockColumns = (int)(width / 16);
        MacroblockRows = (int)(height / 16);
        int[]? tileColumns = ReadTiles(sizes, columns, tileBits, MacroblockColumns);
        int[]? tileRows = ReadTiles(sizes, rows, tileBits, MacroblockRows);
        if (tileColumns is null || tileRows is null)
        {
            request.Fail(ImageFormat.JpegXr, "The tiles do not fit in the image.", reader.ByteOffset);
        }

        TileColumns = tileColumns;
        TileRows = tileRows;
    }
}
