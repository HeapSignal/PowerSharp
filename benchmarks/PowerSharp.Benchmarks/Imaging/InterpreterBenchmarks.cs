// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Svg;

namespace PowerSharp.Benchmarks.Imaging;

/// <summary>Interpreting an enhanced metafile of 100,000 records and an SVG file of 1 MB (T14.28.02, NFR-IMG-006).</summary>
public static class InterpreterBenchmarks
{
    /// <summary>The time that NFR-IMG-006 allows for the metafile, in milliseconds.</summary>
    public const double MetafileMilliseconds = 60;

    /// <summary>The time that NFR-IMG-006 allows for the SVG file, in milliseconds.</summary>
    public const double SvgMilliseconds = 40;

    /// <summary>Makes a metafile like a drawing of a CAD program: pens and brushes that change, lines, rectangles and polylines.</summary>
    /// <param name="records">The records, the header and the end included; at least 10.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateMetafile(int records = 100_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(records, 10);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        // EMR_HEADER ([MS-EMF] 2.3.4.2) of 88 bytes: bounds, frame in 0.01 mm, sizes that are written at the end, and a device of 1000 pixels on 254 mm.
        Write(writer, 1, 0, 0, 999, 999, 0, 0, 25_400, 25_400, 0x464D4520, 0x10000, 0, records, 3, 0, 0, 0, 1000, 1000, 254, 254);
        for (int i = 0; i < records - 2; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            switch (i % 10)
            {
                case 0:
                    // EMR_CREATEPEN: a pen of its own color; the handle is free since the end of the last round.
                    Write(writer, 38, 1, 0, 1 + (i % 3), 0, (i * 7919) & 0xFFFFFF);
                    break;
                case 1:
                    Write(writer, 37, 1);
                    break;
                case 2:
                    Write(writer, 27, x, y);
                    break;
                case 3 or 4 or 5:
                    Write(writer, 54, x + ((i % 10) * 4), y + 30);
                    break;
                case 6:
                    Write(writer, 43, x, y, x + 24, y + 12);
                    break;
                case 7:
                    // EMR_POLYLINE16: bounds, the count and five points of two 16-bit numbers.
                    Write(writer, 87, x, y, x + 40, y + 20, 5, Point(x, y), Point(x + 10, y + 20), Point(x + 20, y), Point(x + 30, y + 20), Point(x + 40, y));
                    break;
                case 8:
                    // The stock pen, so that the own one can be deleted.
                    Write(writer, 37, unchecked((int)0x8000_0007));
                    break;
                default:
                    Write(writer, 40, 1);
                    break;
            }
        }

        Write(writer, 14, 0, 16, 20);
        byte[] data = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(48), data.Length);
        return data;
    }

    /// <summary>Makes a Windows metafile (WMF) with a placeable header: pens that change, lines, rectangles and polylines.</summary>
    /// <param name="length">The least number of bytes.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateWindowsMetafile(int length = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        // META_PLACEABLE ([MS-WMF] 2.3.2.3): bounds of 1000 units at 100 to the inch; the checksum is the XOR of the ten words before it.
        ReadOnlySpan<ushort> placeable = [0xCDD7, 0x9AC6, 0, 0, 0, 1000, 1000, 100, 0, 0];
        ushort checksum = 0;
        foreach (ushort word in placeable)
        {
            writer.Write(word);
            checksum ^= word;
        }

        writer.Write(checksum);

        // META_HEADER: in memory, nine words, version 3; the sizes are written at the end.
        WriteWords(writer, 1, 9, 0x300, 0, 0, 2, 0, 0, 0);
        WriteRecord(writer, 0x020B, 0, 0);
        WriteRecord(writer, 0x020C, 1000, 1000);
        for (int i = 0; stream.Length < length; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            int color = (i * 7919) & 0xFFFFFF;

            // The handle is free since the end of the last round. The stock objects of WMF have no numbers, so the pen stays selected until the next one is.
            WriteRecord(writer, 0x02FA, 0, 1 + (i % 3), 0, color & 0xFFFF, color >> 16);
            WriteRecord(writer, 0x012D, i % 2);
            WriteRecord(writer, 0x0214, y, x);
            WriteRecord(writer, 0x0213, y + 30, x + 12);
            WriteRecord(writer, 0x0213, y + 30, x + 16);
            WriteRecord(writer, 0x041B, y + 12, x + 24, y, x);
            WriteRecord(writer, 0x0325, 5, x, y, x + 10, y + 20, x + 20, y, x + 30, y + 20, x + 40, y);
            if (i > 0)
            {
                WriteRecord(writer, 0x01F0, (i + 1) % 2);
            }
        }

        WriteRecord(writer, 0);
        byte[] data = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22 + 6), (data.Length - 22) / 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22 + 12), 14);
        return data;
    }

    /// <summary>Makes an enhanced metafile whose drawing is in EMF+ records: filled rectangles and ellipses, and polylines with pens that change.</summary>
    /// <param name="length">The least number of bytes.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateMetafilePlus(int length = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        const int Version = unchecked((int)0xDBC01002);
        const int Compressed = 0x4000;
        const int ColorInRecord = 0x8000;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        Write(writer, 1, 0, 0, 999, 999, 0, 0, 25_400, 25_400, 0x464D4520, 0x10000, 0, 0, 1, 0, 0, 0, 1000, 1000, 254, 254);
        int records = 1;

        // [MS-EMFPLUS] 2.3.3.3: the header, then the drawing in comments of up to about 60 KB, as GDI+ writes them.
        using var comment = new MemoryStream();
        using var plus = new BinaryWriter(comment);
        WritePlus(plus, 0x4001, 0, Version, 1, 96, 96);
        for (int i = 0; stream.Length + comment.Length < length; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            int color = unchecked((int)0xFF000000) | ((i * 7919) & 0xFFFFFF);
            WritePlus(plus, 0x4008, 0x0200 | (i % 8), Version, 0, 0, 0, BitConverter.SingleToInt32Bits(1 + (i % 3)), Version, 0, color);
            WritePlus(plus, 0x400D, Compressed | (i % 8), 5, Point(x, y), Point(x + 10, y + 20), Point(x + 20, y), Point(x + 30, y + 20), Point(x + 40, y));
            WritePlus(plus, 0x400A, Compressed | ColorInRecord, color, 1, Point(x, y), Point(24, 12));
            WritePlus(plus, 0x400E, Compressed | ColorInRecord, color, Point(x + 8, y + 8), Point(16, 16));
            if (comment.Length > 60_000)
            {
                Flush();
            }
        }

        WritePlus(plus, 0x4002, 0);
        Flush();
        Write(writer, 14, 0, 16, 20);
        records++;
        byte[] data = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(48), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(52), records);
        return data;

        void Flush()
        {
            // EMR_COMMENT with the signature of EMF+. All its records have whole numbers of four bytes.
            plus.Flush();
            writer.Write(70);
            writer.Write(16 + (int)comment.Length);
            writer.Write(4 + (int)comment.Length);
            writer.Write(0x2B464D45);
            comment.WriteTo(stream);
            comment.SetLength(0);
            records++;
        }
    }

    /// <summary>Makes an SVG file like an exported map: groups, style rules, gradients, paths and simple shapes, without filters and text.</summary>
    /// <param name="length">The least number of bytes.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateSvg(int length = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        var text = new StringBuilder(length + 1024);
        _ = text.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1000\" height=\"1000\" viewBox=\"0 0 1000 1000\"><style>.a{fill:#246;stroke:#fff}.b{fill:none;stroke:#a30;stroke-width:1.5}</style>")
            .Append("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#fff\"/><stop offset=\"1\" stop-color=\"#08c\"/></linearGradient></defs>");
        for (int i = 0; text.Length < length; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            _ = text.Append(CultureInfo.InvariantCulture, $"<g transform=\"translate({x} {y}) scale(.9)\">")
                .Append("<path class=\"a\" d=\"M0 0C4.25 8.5 12.75 8.5 17 0S29.75-8.5 34 0L38.125 12.5 30.0625 24.75H4Q-6 12 0 0Z\"/>")
                .Append("<path class=\"b\" d=\"m2 2 6.5 3.25 4.125-1.5 7 9.75a5 5 0 0 1-5 5l-3.5 2.25-8.75-4z\"/>")
                .Append(CultureInfo.InvariantCulture, $"<rect x=\"3\" y=\"5\" width=\"{10 + (i % 9)}\" height=\"8\" rx=\"2\" fill=\"url(#g)\"/>")
                .Append(CultureInfo.InvariantCulture, $"<circle cx=\"20\" cy=\"14\" r=\"{3 + (i % 5)}\" fill=\"#{(i * 7919) & 0xFFFFFF:x6}\" fill-opacity=\".8\"/></g>");
        }

        return Encoding.UTF8.GetBytes(text.Append("</svg>").ToString());
    }

    /// <summary>Plays a metafile.</summary>
    /// <param name="data">The file.</param>
    /// <returns>The commands of the display list.</returns>
    public static int PlayMetafile(byte[] data)
    {
        return MetafileInterpreter.Interpret(data, new MetafileOptions()).Content.CommandCount;
    }

    /// <summary>Loads an SVG file and draws it into a display list.</summary>
    /// <param name="data">The file.</param>
    /// <returns>The commands of the display list.</returns>
    public static int PlaySvg(byte[] data)
    {
        return SvgDocument.Load(data, new SvgLoadOptions()).Interpret(new SvgInterpretOptions()).Content.CommandCount;
    }

    /// <summary>Times both.</summary>
    /// <param name="runs">The timed runs of each, of which the fastest counts.</param>
    /// <returns>The results.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int runs = 20)
    {
        byte[] metafile = CreateMetafile();
        byte[] svg = CreateSvg();
        (double played, long playedBytes) = BudgetResult.Best(runs, () => metafile, static data => _ = PlayMetafile(data));
        (double drawn, long drawnBytes) = BudgetResult.Best(runs, () => svg, static data => _ = PlaySvg(data));
        return
        [
            new BudgetResult("NFR-IMG-006 EMF of 100,000 records", played, playedBytes, MetafileMilliseconds, 0),
            new BudgetResult("NFR-IMG-006 SVG of 1 MB, load and interpret", drawn, drawnBytes, SvgMilliseconds, 0),
        ];
    }

    private static void WritePlus(BinaryWriter writer, int type, int flags, params ReadOnlySpan<int> values)
    {
        writer.Write((ushort)type);
        writer.Write((ushort)flags);
        writer.Write(12 + (4 * values.Length));
        writer.Write(4 * values.Length);
        foreach (int value in values)
        {
            writer.Write(value);
        }
    }

    // [MS-WMF] 2.3: the size of the whole record in words, the function and the parameters.
    private static void WriteRecord(BinaryWriter writer, int function, params ReadOnlySpan<int> parameters)
    {
        writer.Write(3 + parameters.Length);
        writer.Write((ushort)function);
        WriteWords(writer, parameters);
    }

    private static void WriteWords(BinaryWriter writer, params ReadOnlySpan<int> words)
    {
        foreach (int word in words)
        {
            writer.Write((ushort)word);
        }
    }

    private static int Point(int x, int y)
    {
        return x | (y << 16);
    }

    private static void Write(BinaryWriter writer, int type, params ReadOnlySpan<int> values)
    {
        writer.Write(type);
        writer.Write(8 + (4 * values.Length));
        foreach (int value in values)
        {
            writer.Write(value);
        }
    }
}
