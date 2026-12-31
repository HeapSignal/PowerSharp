// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// A lossless JPEG XR encoder (ITU-T T.832) for the original of an image layer, which PowerPoint takes in no other format (spec 14 section 4). It writes the simplest form: eight bits for each
/// colour, YUV 4:4:4 without subsampling, the quantization parameter 1, one tile, no overlap filter, the spatial order, and the alpha channel as an image of its own when a pixel is not
/// opaque. Images with 16 bits a channel are reduced to eight.
/// </summary>
internal static class JpegXrEncoder
{
    private const int Bgr24 = 0x0C;
    private const int Bgra32 = 0x0F;
    private const int TypeByte = 1;
    private const int TypeLong = 4;
    private const int TypeUndefined = 7;
    private const int TypeFloat = 11;

    /// <summary>Writes an image.</summary>
    /// <param name="image">The image; with a palette it is not accepted, as for the other encoders.</param>
    /// <param name="output">Takes the file.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    internal static void Encode(RasterImage image, Stream output, CancellationToken cancellationToken)
    {
        CodecSupport.RequireEncodable(image, "JPEG XR");
        bool hasAlpha = CodecSupport.HasTransparency(image, cancellationToken);
        ReadOnlySpan<byte> color = EncodeImage(image, isAlpha: false, cancellationToken);
        ReadOnlySpan<byte> alpha = hasAlpha ? EncodeImage(image, isAlpha: true, cancellationToken) : default;
        ReadOnlySpan<byte> profile = image.Profile is { ColorSpace: IccColorSpace.Rgb } attached ? attached.Data.Span : default;

        // The directory of table A.4: the entries by rising tag, then the values that are longer than four bytes, then the images.
        int count = (profile.IsEmpty ? 0 : 1) + 7 + (hasAlpha ? 2 : 0);
        int identifierAt = 8 + 2 + (count * 12) + 4;
        int profileAt = identifierAt + 16;
        int colorAt = profileAt + profile.Length + (profile.Length & 1);
        byte[] head = new byte[colorAt];
        ReadOnlySpan<byte> start = [(byte)'I', (byte)'I', 0xBC, 1, 8, 0, 0, 0, (byte)count, 0];
        start.CopyTo(head);
        int at = start.Length;
        if (!profile.IsEmpty)
        {
            Entry(0x8773, TypeUndefined, profile.Length, profileAt);
            profile.CopyTo(head.AsSpan(profileAt));
        }

        Entry(0xBC01, TypeByte, 16, identifierAt);
        Entry(0xBC80, TypeLong, 1, image.Width);
        Entry(0xBC81, TypeLong, 1, image.Height);
        Entry(0xBC82, TypeFloat, 1, BitConverter.SingleToInt32Bits((float)image.DpiX));
        Entry(0xBC83, TypeFloat, 1, BitConverter.SingleToInt32Bits((float)image.DpiY));
        Entry(0xBCC0, TypeLong, 1, colorAt);
        Entry(0xBCC1, TypeLong, 1, color.Length);
        if (hasAlpha)
        {
            Entry(0xBCC2, TypeLong, 1, checked(colorAt + color.Length));
            Entry(0xBCC3, TypeLong, 1, alpha.Length);
        }

        ReadOnlySpan<byte> identifier = [0x24, 0xC3, 0xDD, 0x6F, 0x03, 0x4E, 0xFE, 0x4B, 0xB1, 0x85, 0x3D, 0x77, 0x76, 0x8D, 0xC9, (byte)(hasAlpha ? Bgra32 : Bgr24)];
        identifier.CopyTo(head.AsSpan(identifierAt));
        output.Write(head);
        output.Write(color);
        output.Write(alpha);

        void Entry(int tag, int type, int number, int value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(at), (ushort)tag);
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(at + 2), (ushort)type);
            BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(at + 4), number);
            BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(at + 8), value);
            at += 12;
        }
    }

    // CODED_IMAGE( ) with one tile and its packet.
    private static ReadOnlySpan<byte> EncodeImage(RasterImage image, bool isAlpha, CancellationToken cancellationToken)
    {
        var writer = new JpegXrBitWriter();
        WriteHeader(writer, image, isAlpha);
        int columns = (int)(((long)image.Width + 15) / 16);
        var plane = new JpegXrPlaneEncoder(writer, isAlpha ? 1 : 3, columns);
        int stride = columns * 16 * 4;
        byte[] rows = ArrayPool<byte>.Shared.Rent(checked(stride * 16));
        try
        {
            for (int top = 0; top < image.Height; top += 16)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LoadRows(image, top, rows, stride);
                for (int column = 0; column < columns; column++)
                {
                    LoadMacroblock(rows.AsSpan(column * 16 * 4), stride, isAlpha, plane.Samples);
                    plane.EncodeMacroblock(column, top == 0);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rows);
        }

        writer.Align();
        return writer.Bytes;
    }

    private static void WriteHeader(JpegXrBitWriter writer, RasterImage image, bool isAlpha)
    {
        const uint OutputRgb = 7;
        foreach (byte letter in "WMPHOTO\0"u8)
        {
            writer.Write(letter, 8);
        }

        // Version 1.1 without tiles; the spatial order, no orientation, no index table, no overlap; long sizes, long words, no window and no trimmed flexbits.
        writer.Write(0x11, 8);
        writer.Write(0, 8);
        writer.Write(0b0100_0000, 8);
        writer.Write(isAlpha ? 0u : OutputRgb, 4);
        writer.Write(1, 4);
        writer.Write((uint)image.Width - 1, 32);
        writer.Write((uint)image.Height - 1, 32);

        // The plane header: the colour format, not scaled, all bands; the quantization parameter 1 for all of them.
        writer.Write(isAlpha ? 0u : 3u, 3);
        writer.Write(0, 5);
        if (!isAlpha)
        {
            writer.Write(0, 8);
        }

        for (int band = 0; band < 3; band++)
        {
            writer.Write(1, band == 0 ? 1 : 2);
            writer.Write(0, isAlpha ? 0 : 2);
            writer.Write(1, 8);
        }

        writer.Align();

        // SUBSEQUENT_BYTES with the main profile at level 255, then the start code of the one tile packet, its number and its type.
        writer.Write(4, 16);
        writer.Write(111, 8);
        writer.Write(255, 8);
        writer.Write(1, 16);
        writer.Write(1, 24);
        writer.Write(0, 8);
    }

    // Sixteen rows as RGBA; the last pixel and the last row fill the macroblocks.
    private static void LoadRows(RasterImage image, int top, byte[] rows, int stride)
    {
        for (int y = 0; y < 16; y++)
        {
            Span<byte> row = rows.AsSpan(y * stride, stride);
            if (top + y >= image.Height)
            {
                rows.AsSpan((y - 1) * stride, stride).CopyTo(row);
                continue;
            }

            PixelConverter.ConvertRow(image.GetRowSpan(top + y), image.PixelFormat, row, PixelFormat.Rgba32, image.Width);
            for (int x = image.Width * 4; x < stride; x++)
            {
                row[x] = row[x - 4];
            }
        }
    }

    // Table 182 undone: V = B - R, U = -T and Y = G + floor(T / 2) with T = R - G + ceil(V / 2).
    private static void LoadMacroblock(ReadOnlySpan<byte> rows, int stride, bool isAlpha, int[] samples)
    {
        const int Middle = 128;
        for (int y = 0; y < 16; y++)
        {
            ReadOnlySpan<byte> row = rows.Slice(y * stride, 64);
            for (int x = 0; x < 16; x++)
            {
                int place = (y * 16) + x;
                if (isAlpha)
                {
                    samples[place] = row[(x * 4) + 3] - Middle;
                    continue;
                }

                int red = row[x * 4];
                int green = row[(x * 4) + 1];
                int v = row[(x * 4) + 2] - red;
                int t = red - green + ((v + 1) >> 1);
                samples[place] = green + (t >> 1) - Middle;
                samples[256 + place] = -t;
                samples[512 + place] = v;
            }
        }
    }
}
