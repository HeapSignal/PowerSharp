// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Tests.Metafiles;

namespace PowerSharp.Rendering.Tests.Visual.Imaging;

/// <summary>
/// Metafiles that are written record by record from [MS-EMF], [MS-EMFPLUS] and [MS-WMF] (T14.26.02): 200 by 200 units of a hundredth of an inch each. Colors of EMF and WMF are 0xBBGGRR, those
/// of EMF+ 0xAARRGGBB.
/// </summary>
internal static class MetafileFixtures
{
    private const int Size = 200;
    private const int Blue = 0xB8783C;
    private const int Orange = 0x2878D0;
    private const int Green = 0x609040;
    private const int Ink = 0x383030;
    private const uint PlusBlue = 0xFF3C78B8;
    private const uint PlusOrange = 0xFFD07828;
    private const uint PlusGreen = 0xFF409060;
    private const uint Version = 0xDBC01002;
    private const int Color = 0x8000;
    private const int NullBrush = unchecked((int)0x80000005);

    /// <summary>The files by the names of the manifest.</summary>
    public static IReadOnlyDictionary<string, Func<byte[]>> Files { get; } = new SortedDictionary<string, Func<byte[]>>(StringComparer.Ordinal)
    {
        ["emf-shapes.emf"] = Shapes,
        ["emf-polygons.emf"] = Polygons,
        ["emf-pens.emf"] = static () => Pens(New()),
        ["emf-pens-gdi.emf"] = static () => Pens(NewForGdi()),
        ["emf-hatches.emf"] = static () => Hatches(New()),
        ["emf-hatches-gdi.emf"] = static () => Hatches(NewForGdi()),
        ["emf-paths.emf"] = Paths,
        ["emf-transforms.emf"] = Transforms,
        ["emf-bitmaps.emf"] = Bitmaps,
        ["emf-text.emf"] = Text,
        ["emfplus-shapes.emf"] = PlusShapes,
        ["emfplus-brushes.emf"] = PlusBrushes,
        ["emfplus-dual.emf"] = Dual,
        ["emfplus-getdc.emf"] = GetDc,
        ["emfplus-damaged.emf"] = Damaged,
        ["wmf-shapes.wmf"] = OldShapes,
        ["wmf-text.wmf"] = OldText,
    };

    private static EmfBuilder New()
    {
        return new EmfBuilder(Size, Size);
    }

    // A binary raster operation makes PowerPoint draw the whole file as GDI does. Nothing is drawn with it here.
    private static EmfBuilder NewForGdi()
    {
        return New().Record(20, 7).Record(20, 13);
    }

    private static byte[] Shapes()
    {
        EmfBuilder emf = New().Pen(1, 0, 4, Ink).Brush(2, Blue).Rectangle(10, 10, 60, 60);
        _ = emf.Brush(3, Orange).Record(44, 75, 10, 125, 60, 24, 24);
        _ = emf.Brush(4, Green).Record(42, 140, 10, 190, 60);
        _ = emf.Record(47, 10, 75, 60, 125, 60, 100, 35, 75).Record(46, 75, 75, 125, 125, 125, 100, 80, 80).Record(45, 140, 75, 190, 125, 190, 100, 140, 100);
        return emf.NoPen().Select(2).Record(42, 10, 140, 90, 190).Select(1).Select(unchecked((uint)NullBrush)).Record(42, 110, 140, 190, 190).ToArray();
    }

    // A star with both fill rules, a curve, an open line, and two figures in one record.
    private static byte[] Polygons()
    {
        EmfBuilder emf = New().Pen(1, 0, 2, Ink).Brush(2, Orange);
        _ = emf.Record(19, 1).Bounded(86, 5, Star(50, 50)).Record(19, 2).Bounded(86, 5, Star(150, 50));
        _ = emf.Bounded(85, 7, new short[] { 10, 150, 30, 100, 50, 100, 60, 150, 70, 195, 90, 195, 95, 120 });
        _ = emf.Bounded(87, 4, new short[] { 110, 110, 190, 120, 120, 130, 190, 140 });
        return emf.Record(19, 1).Brush(3, Green).Bounded(90, 2, 8, 4, 4, new short[] { 110, 150, 190, 150, 190, 190, 110, 190, 130, 160, 170, 160, 170, 180, 130, 180 }).ToArray();

        static short[] Star(int x, int y)
        {
            int[] corners = [0, 2, 4, 1, 3];
            return [.. corners.SelectMany(i => new[] { (short)(x + Math.Round(42 * Math.Sin(i * 2 * Math.PI / 5))), (short)(y - Math.Round(42 * Math.Cos(i * 2 * Math.PI / 5))) })];
        }
    }

    // Plain pens of three widths, then geometric ones with each cap and join, dashes, and a pen inside of its figure.
    private static byte[] Pens(EmfBuilder emf)
    {
        foreach ((int width, int i) in new[] { (1, 0), (3, 1), (7, 2) })
        {
            _ = emf.Pen(i + 1, 0, width, Ink).Line(10, 12 + (i * 12), 190, 12 + (i * 12));
        }

        (int Cap, int Join)[] ends = [(0x000, 0x0000), (0x100, 0x2000), (0x200, 0x1000)];
        for (int i = 0; i < ends.Length; i++)
        {
            _ = emf.Extended(4 + i, 0x10000 | ends[i].Cap | ends[i].Join, 10, Blue).Bounded(87, 3, new short[] { (short)(15 + (i * 62)), 95, (short)(40 + (i * 62)), 55, (short)(65 + (i * 62)), 95 });
        }

        for (int i = 0; i < 4; i++)
        {
            _ = emf.Extended(7 + i, 0x10000 | 0x200 | (i + 1), 4, Orange).Line(10, 112 + (i * 11), 190, 112 + (i * 11));
        }

        return emf.Pen(11, 6, 8, Green).Select(unchecked((uint)NullBrush)).Rectangle(15, 158, 90, 190).Extended(12, 0x10000 | 0x2000, 8, Green).Rectangle(110, 158, 185, 190).ToArray();
    }

    private static byte[] Hatches(EmfBuilder emf)
    {
        _ = emf.NoPen().Record(25, 0xD0F0FF);
        for (int i = 0; i < 12; i++)
        {
            // The second half has no background: what is below shows between the lines.
            _ = i == 6 ? emf.Record(18, 1).Brush(20, 0xF0E0D0).Rectangle(0, 100, 200, 200) : emf;
            (int x, int y) = (8 + (i % 6 % 3 * 64), 6 + (i / 3 * 48));
            _ = emf.Brush(1 + i, i % 2 == 0 ? Ink : Blue, 2, i % 6).Rectangle(x, y, x + 56, y + 40);
        }

        return emf.ToArray();
    }

    private static byte[] Paths()
    {
        EmfBuilder emf = New().Pen(1, 0, 3, Ink).Brush(2, Blue);
        _ = Triangle(emf.Record(59), 10, 10).Record(60).Bounded(62);
        _ = Triangle(emf.Record(59), 75, 10).Record(60).Bounded(63);
        _ = Triangle(emf.Record(59), 140, 10).Record(60).Bounded(64);
        _ = emf.Record(33).Record(59).Record(42, 30, 90, 170, 190).Record(60).Record(67, 5).Brush(3, Orange).Rectangle(0, 80, 100, 200).Brush(4, Green).Rectangle(100, 80, 200, 200).Record(34, -1);
        return emf.Select(1).Select(unchecked((uint)NullBrush)).Record(42, 30, 90, 170, 190).ToArray();

        static EmfBuilder Triangle(EmfBuilder emf, int x, int y)
        {
            return emf.Record(27, x, y + 50).Record(54, x + 25, y).Record(54, x + 50, y + 50).Record(61);
        }
    }

    private static byte[] Transforms()
    {
        float[] turned = [0.866f, 0.5f, -0.5f, 0.866f, 60f, 5f];
        float[] slanted = [1f, 0f, 0.5f, 1f, 110f, 20f];
        EmfBuilder emf = New().Pen(1, 0, 2, Ink).Brush(2, Blue);
        _ = emf.Record(33).Record(17, 8).Record(36, turned, 2).Rectangle(0, 0, 60, 40).Record(34, -1);
        _ = emf.Record(33).Brush(3, Orange).Record(35, slanted).Rectangle(0, 0, 40, 60).Record(34, -1);

        // The y axis goes up in the lower half, and a unit is two pixels.
        return emf.Record(17, 8).Record(10, 0, 0).Record(9, 100, -50).Record(12, 0, 200).Record(11, 200, 100).Brush(4, Green).Rectangle(5, 5, 45, 25).Record(42, 55, 5, 95, 45).ToArray();
    }

    private static byte[] Bitmaps()
    {
        uint[] colors = [0xFF3C78B8, 0xFFD07828, 0xFF409060, 0xFFFFFFFF, 0xFF303038, 0xFFF0C030, 0xFF80A0C0, 0xFFC03050, 0xFF000000, 0xFF50B0A0, 0xFFE0E0E0, 0xFF9060B0];
        byte[] header = EmfBuilder.Header(4, 3, 32);
        byte[] bits = EmfBuilder.Bytes(EmfBuilder.Pixels(4, colors));
        byte[] twoColors = EmfBuilder.Header(32, 4, 1, 0xFFFFFF, Ink);
        byte[] lines = EmfBuilder.Bytes(unchecked((int)0xAAAAAAAA), 0x55555555, unchecked((int)0xAAAAAAAA), 0x55555555);
        return New().Record(21, 3)
            .StretchDibits([10, 10, 100, 75], [0, 0, 4, 3], header, bits)
            .StretchDibits([120, 10, 70, 75], [1, 0, 2, 2], header, bits)
            .StretchDibits([190, 180, -80, -80], [0, 0, 4, 3], header, bits)
            .StretchDibits([10, 100, 96, 80], [0, 0, 32, 4], twoColors, lines)
            .ToArray();
    }

    private static byte[] Text()
    {
        EmfBuilder emf = New().Record(18, 1).Font(1, -24, "Arial").Record(24, Ink).Spaced(10, 10, "Plain text", 24);
        _ = emf.Font(2, -20, "Arial", weight: 700).Record(24, Blue).Spaced(10, 42, "Bold", 21);
        _ = emf.Font(3, -20, "Arial", underline: 1).Record(24, Orange).Spaced(100, 42, "Below", 20);
        _ = emf.Font(4, -16, "Arial", escapement: 300).Record(24, Green).Spaced(20, 130, "Turned by 30", 16);
        _ = emf.Font(5, -18, "Arial").Record(24, Ink).Record(22, 6).Spaced(100, 140, "centered", 18).Record(22, 2).Spaced(190, 160, "at the right", 18);
        return emf.Record(22, 24).Spaced(10, 195, "base line", 18).ToArray();
    }

    private static byte[] PlusShapes()
    {
        Plus plus = new Plus().Start().Smooth();
        _ = plus.Record(0x400A, Color, PlusBlue, 1, 10f, 10f, 50f, 50f).Record(0x400E, Color, PlusOrange, 75f, 10f, 50f, 50f).Record(0x4010, Color, PlusGreen, 30f, 240f, 140f, 10f, 50f, 50f);
        _ = plus.Pen(1, 0xFF303038, 4).Pen(2, PlusBlue, 6).Pen(3, PlusOrange, 5, dash: 1);
        _ = plus.Record(0x400F, 1, 10f, 75f, 50f, 50f).Record(0x4012, 2, 200f, 250f, 75f, 75f, 50f, 50f).Record(0x400D, 3, 4, 140f, 80f, 190f, 80f, 140f, 120f, 190f, 120f);
        _ = plus.Record(0x4019, 2, 4, 10f, 190f, 60f, 100f, 120f, 230f, 190f, 140f);
        return plus.ToArray();
    }

    private static byte[] PlusBrushes()
    {
        Plus plus = new Plus().Start().Smooth();

        // GDI+ writes the two colors again into the reserved fields, and draws nothing when they are zero.
        _ = plus.Object(0x100, 4, 0, 0, 10f, 10f, 180f, 60f, PlusBlue, 0xFFF0C030u, PlusBlue, 0xFFF0C030u).Record(0x400A, 0, 0, 1, 10f, 10f, 180f, 60f);
        foreach ((int hatch, int i) in new[] { (0, 0), (5, 1), (12, 2), (38, 3) })
        {
            _ = plus.Object(0x101 + i, 1, hatch, 0xFF303038u, 0xFFE4EAF2u).Record(0x400A, 0, 1 + i, 1, 10f + (i * 46), 80f, 42f, 50f);
        }

        // Half clear, one over the other, and turned.
        _ = plus.Record(0x400E, Color, 0x80D07828u, 20f, 140f, 70f, 50f).Record(0x400E, Color, 0x803C78B8u, 60f, 140f, 70f, 50f);
        return plus.Record(0x402F, 0, 20f).Record(0x400A, Color, PlusGreen, 1, 195f, 90f, 40f, 30f).ToArray();
    }

    // The EMF+ records draw circles, the EMF records of the same file squares.
    private static byte[] Dual()
    {
        Plus plus = new Plus(dual: true).Start().Smooth().Record(0x400E, Color, PlusBlue, 20f, 20f, 70f, 70f).Record(0x400E, Color, PlusOrange, 110f, 110f, 70f, 70f).Flush();
        _ = plus.Emf.NoPen().Brush(1, Blue).Rectangle(20, 20, 90, 90).Brush(2, Orange).Rectangle(110, 110, 180, 180);
        return plus.ToArray();
    }

    private static byte[] GetDc()
    {
        Plus plus = new Plus(dual: true).Start().Smooth().Record(0x400E, Color, PlusBlue, 20f, 20f, 70f, 70f).Flush();
        _ = plus.Emf.NoPen().Brush(1, Blue).Rectangle(20, 20, 90, 90);
        _ = plus.Record(0x4004, 0).Flush();
        _ = plus.Emf.Brush(2, Green).Rectangle(110, 20, 180, 90);
        return plus.Record(0x400E, Color, PlusOrange, 60f, 110f, 80f, 70f).ToArray();
    }

    // The path has fewer points than it says, so the EMF records count.
    private static byte[] Damaged()
    {
        Plus plus = new Plus(dual: true).Start().Record(0x400E, Color, PlusBlue, 20f, 20f, 70f, 70f).Object(0x300, 1000, 0, 1f).Flush();
        _ = plus.Emf.NoPen().Brush(1, Green).Rectangle(20, 20, 90, 90).Brush(2, Orange).Record(42, 110, 110, 180, 180);
        return plus.ToArray();
    }

    // Parameters stand in the order bottom, right, top, left.
    private static byte[] OldShapes()
    {
        return new Old().Record(0x02FA, (short)0, (short)4, (short)4, Ink).Record(0x012D, (short)0)
            .Brush(Blue, 1).Record(0x041B, (short)60, (short)60, (short)10, (short)10)
            .Brush(Orange, 2).Record(0x061C, (short)24, (short)24, (short)60, (short)125, (short)10, (short)75)
            .Brush(Green, 3).Record(0x0418, (short)60, (short)190, (short)10, (short)140)
            .Record(0x081A, (short)75, (short)35, (short)100, (short)60, (short)125, (short)60, (short)75, (short)10)
            .Record(0x0817, (short)100, (short)140, (short)100, (short)190, (short)125, (short)190, (short)75, (short)140)
            .Record(0x0324, (short)4, new short[] { 20, 185, 60, 140, 100, 185, 60, 165 })
            .Record(0x0325, (short)3, new short[] { 120, 185, 150, 140, 190, 185 })
            .ToArray();
    }

    private static byte[] OldText()
    {
        return new Old().Record(0x0102, (short)1).Record(0x0209, Ink).Font(-28, 400, 0).Record(0x0A32, (short)10, (short)10, (short)10, (short)0, "Plain text"u8.ToArray())
            .Record(0x0209, Blue).Font(-24, 700, 1).Record(0x0A32, (short)60, (short)10, (short)4, (short)0, "Bold"u8.ToArray())
            .Record(0x0A32, (short)110, (short)10, (short)8, (short)0, "Old file"u8.ToArray()).ToArray();
    }

    // A text with its distances, without which Windows draws none. They are the widths of Arial in thousandths of an em.
    private static EmfBuilder Spaced(this EmfBuilder emf, int x, int y, string text, int size)
    {
        return emf.Text(x, y, text, dx: [.. text.Select(character => (int)Math.Round(size / 1000.0 * character switch
        {
            'l' or 'i' => 222,
            ' ' or 't' or 'f' => 278,
            'r' => 333,
            'x' or 'c' or 's' or 'y' => 500,
            'T' => 611,
            'P' or 'B' => 667,
            'w' => 722,
            _ => 556,
        }))]);
    }

    private static EmfBuilder Line(this EmfBuilder emf, int fromX, int fromY, int toX, int toY)
    {
        return emf.Record(27, fromX, fromY).Record(54, toX, toY);
    }

    // EMR_EXTCREATEPEN with a solid brush, selected.
    private static EmfBuilder Extended(this EmfBuilder emf, int handle, int style, int width, int color)
    {
        return emf.Record(95, handle, 0, 0, 0, 0, style, width, 0, color, 0, 0).Select((uint)handle);
    }

    /// <summary>EMF+ records in comments of an EMF.</summary>
    private sealed class Plus(bool dual = false)
    {
        private readonly List<byte> _bytes = [];

        public EmfBuilder Emf { get; } = New();

        public Plus Start()
        {
            return Record(0x4001, dual ? 1 : 0, Version, 1, 96, 96);
        }

        // Antialiasing on; half a pixel is no offset.
        public Plus Smooth()
        {
            return Record(0x401E, 0x0B);
        }

        public Plus Pen(int index, uint color, float width, int dash = 0)
        {
            return dash == 0 ? Object(0x200 | index, 0, 0, 2, width, Version, 0, color) : Object(0x200 | index, 0, 0x20, 2, width, dash, Version, 0, color);
        }

        public Plus Object(int kindAndIndex, params object[] values)
        {
            return Record(0x4008, kindAndIndex, [Version, .. values]);
        }

        public Plus Record(int type, int flags, params object[] values)
        {
            byte[] data = EmfBuilder.Bytes(values);
            int padded = (data.Length + 3) & ~3;
            _bytes.AddRange(EmfBuilder.Bytes((ushort)type, (ushort)flags, 12 + padded, padded, data, new byte[padded - data.Length]));
            return this;
        }

        public Plus Flush()
        {
            _ = Emf.Comment([.. EmfBuilder.Bytes(0x2B464D45), .. _bytes]);
            _bytes.Clear();
            return this;
        }

        public byte[] ToArray()
        {
            return Record(0x4002, 0).Flush().Emf.ToArray();
        }
    }

    /// <summary>A WMF with a placeable header of 100 units an inch.</summary>
    private sealed class Old
    {
        private readonly List<byte[]> _records = [];

        public Old()
        {
            _ = Record(0x0103, (short)8).Record(0x020B, (short)0, (short)0).Record(0x020C, (short)Size, (short)Size);
        }

        public Old Brush(int color, int slot)
        {
            return Record(0x02FC, (short)0, color, (short)0).Record(0x012D, (short)slot);
        }

        // META_CREATEFONTINDIRECT: height, width, two angles, weight, italic, underline, strikeout, set, precisions, quality, pitch and family, and the name.
        public Old Font(int height, int weight, int slot)
        {
            return Record(0x02FB, (short)height, (short)0, (short)0, (short)0, (short)weight, new byte[8], "Arial\0"u8.ToArray()).Record(0x012D, (short)slot);
        }

        public Old Record(int function, params object[] values)
        {
            byte[] body = EmfBuilder.Bytes(values);
            byte[] record = new byte[(6 + body.Length + 1) & ~1];
            BinaryPrimitives.WriteInt32LittleEndian(record, record.Length / 2);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), (ushort)function);
            body.CopyTo(record, 6);
            _records.Add(record);
            return this;
        }

        public byte[] ToArray()
        {
            _ = Record(0);
            int words = 9 + (_records.Sum(static record => record.Length) / 2);
            byte[] place = EmfBuilder.Bytes(0x9AC6CDD7, (short)0, (short)0, (short)0, (short)Size, (short)Size, (short)100, 0, (short)0);
            ushort sum = 0;
            for (int i = 0; i < 20; i += 2)
            {
                sum ^= BinaryPrimitives.ReadUInt16LittleEndian(place.AsSpan(i));
            }

            BinaryPrimitives.WriteUInt16LittleEndian(place.AsSpan(20), sum);
            return [.. place, .. EmfBuilder.Bytes((short)1, (short)9, (short)0x300, words, (short)8, _records.Max(static record => record.Length) / 2, (short)0), .. _records.SelectMany(static record => record)];
        }
    }
}
