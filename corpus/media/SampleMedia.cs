// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Small sound and film files, written field by field from the public layout of each format. They hold a tone, silence or plain colors.
public static class SampleMedia
{
    const int Rate = 44100;

    static byte[] A(string text) { return Encoding.ASCII.GetBytes(text); }
    static byte[] L(long value, int count) { return Enumerable.Range(0, count).Select(i => (byte)(value >> (8 * i))).ToArray(); }
    static byte[] B(long value, int count) { return L(value, count).Reverse().ToArray(); }
    static byte[] Join(params byte[][] parts) { return parts.SelectMany(p => p).ToArray(); }
    static byte[] Chunk(string name, params byte[][] parts) { byte[] data = Join(parts); return Join(A(name), L(data.Length, 4), data, new byte[data.Length & 1]); }

    static short[] Tone()
    {
        return Enumerable.Range(0, 2 * Rate).Select(i => (short)(6000 * Math.Min(1, Math.Min(i, 2 * Rate - i) / 4410.0) * Math.Sin(2 * Math.PI * 440 * i / Rate))).ToArray();
    }

    public static byte[] Wave()
    {
        byte[] data = Tone().SelectMany(s => Join(L(s, 2), L(s, 2))).ToArray();
        return Chunk("RIFF", A("WAVE"), Chunk("fmt ", L(1, 2), L(2, 2), L(Rate, 4), L(4 * Rate, 4), L(4, 2), L(16, 2)), Chunk("data", data));
    }

    public static byte[] Aiff()
    {
        byte[] data = Tone().SelectMany(s => Join(B(s, 2), B(s, 2))).ToArray();
        byte[] common = Join(B(2, 2), B(2 * Rate, 4), B(16, 2), B(0x400E, 2), B((long)Rate << 48, 8));
        byte[] body = Join(A("AIFFCOMM"), B(common.Length, 4), common, A("SSND"), B(data.Length + 8, 4), new byte[8], data);
        return Join(A("FORM"), B(body.Length, 4), body);
    }

    public static byte[] Midi()
    {
        // Three notes of a quarter at 120 beats a minute.
        byte[] track = Join(new byte[] { 0, 0xC0, 0 }, new[] { 60, 64, 67 }.SelectMany(n => new byte[] { 0, 0x90, (byte)n, 60, 96, 0x80, (byte)n, 0 }).ToArray(), new byte[] { 0, 0xFF, 0x2F, 0 });
        return Join(A("MThd"), B(6, 4), B(0, 2), B(1, 2), B(96, 2), A("MTrk"), B(track.Length, 4), track);
    }

    public static byte[] Avi()
    {
        const int Width = 160, Height = 120, Count = 30;
        int size = Width * Height * 3;
        var frames = new List<byte[]>();
        for (int f = 0; f < Count; f++)
        {
            var frame = new byte[size];
            for (int i = 0; i < size; i += 3) { bool bar = i / 3 % Width / (Width / Count + 1) == f; frame[i] = (byte)(bar ? 40 : 200); frame[i + 1] = (byte)(bar ? 160 : 120); frame[i + 2] = (byte)(bar ? 240 : 40); }
            frames.Add(Chunk("00db", frame));
        }
        byte[] header = Chunk("avih", L(100000, 4), L(size * 10, 4), L(0, 4), L(0x10, 4), L(Count, 4), L(0, 4), L(1, 4), L(size, 4), L(Width, 4), L(Height, 4), new byte[16]);
        byte[] stream = Chunk("strh", A("vids"), A("DIB "), new byte[12], L(1, 4), L(10, 4), L(0, 4), L(Count, 4), L(size, 4), L(-1, 4), L(0, 4), L(0, 2), L(0, 2), L(Width, 2), L(Height, 2));
        byte[] format = Chunk("strf", L(40, 4), L(Width, 4), L(Height, 4), L(1, 2), L(24, 2), L(0, 4), L(size, 4), new byte[16]);
        byte[] index = Chunk("idx1", Enumerable.Range(0, Count).SelectMany(i => Join(A("00db"), L(0x10, 4), L(4 + i * (size + 8L), 4), L(size, 4))).ToArray());
        return Chunk("RIFF", A("AVI "), Chunk("LIST", A("hdrl"), header, Chunk("LIST", A("strl"), stream, format)), Chunk("LIST", A("movi"), Join(frames.ToArray())), index);
    }

    sealed class Bits
    {
        readonly List<byte> bytes = new List<byte>(); int at;
        public void Put(long value, int count) { for (int i = count - 1; i >= 0; i--) { if (at % 8 == 0) { bytes.Add(0); } if ((value >> i & 1) != 0) { bytes[bytes.Count - 1] |= (byte)(0x80 >> at % 8); } at++; } }
        public void Align() { at = bytes.Count * 8; }
        public void Start(int code) { Align(); Put(0x100 | code, 32); }
        public byte[] ToArray() { return bytes.ToArray(); }
    }

    // MPEG-1 video (ISO/IEC 11172-2): 50 intra pictures of one color, 160 by 112 pixels, in a system stream (ISO/IEC 11172-1).
    public static byte[] Mpeg()
    {
        const int Columns = 10, Rows = 7, Count = 50;
        var file = new Bits();
        for (int f = 0; f < Count; f++)
        {
            var v = new Bits();
            v.Start(0xB3); v.Put(Columns * 16, 12); v.Put(Rows * 16, 12); v.Put(1, 4); v.Put(3, 4); v.Put(0x3FFFF, 18); v.Put(1, 1); v.Put(20, 10); v.Put(0, 3);
            v.Start(0xB8); v.Put(0, 5); v.Put(0, 6); v.Put(1, 1); v.Put(f / 25, 6); v.Put(f % 25, 6); v.Put(1, 1); v.Put(0, 1);
            v.Start(0); v.Put(0, 10); v.Put(1, 3); v.Put(0xFFFF, 16); v.Put(0, 1);
            for (int r = 0; r < Rows; r++)
            {
                v.Start(r + 1); v.Put(8, 5); v.Put(0, 1);
                for (int c = 0; c < Columns; c++)
                {
                    v.Put(3, 2); // next macroblock, intra
                    for (int b = 0; b < 4; b++) { v.Put(4, 3); v.Put(2, 2); } // luminance as before, end of block
                    if (c == 0) { v.Put(0x1E, 5); v.Put(20, 5); } else { v.Put(0, 2); } // blue: the first one 20 steps up
                    v.Put(2, 2); v.Put(0, 2); v.Put(2, 2); // red as before
                }
            }
            if (f == Count - 1) { v.Start(0xB7); }
            byte[] video = v.ToArray(); long time = 3600L * f;
            file.Start(0xBA); file.Put(2, 4); Stamp(file, time); file.Put(1, 1); file.Put(3000, 22); file.Put(1, 1);
            if (f == 0) { file.Start(0xBB); file.Put(9, 16); file.Put(1, 1); file.Put(3000, 22); file.Put(1, 1); file.Put(0, 6); file.Put(0, 2); file.Put(0, 2); file.Put(1, 1); file.Put(1, 5); file.Put(0xFF, 8); file.Put(0xE0, 8); file.Put(3, 2); file.Put(1, 1); file.Put(46, 13); }
            file.Start(0xE0); file.Put(video.Length + 5, 16); file.Put(2, 4); Stamp(file, time + 9000); foreach (byte b in video) { file.Put(b, 8); }
        }
        file.Start(0xB9);
        return file.ToArray();
    }

    static void Stamp(Bits bits, long time) { bits.Put(time >> 30, 3); bits.Put(1, 1); bits.Put(time >> 15 & 0x7FFF, 15); bits.Put(1, 1); bits.Put(time & 0x7FFF, 15); bits.Put(1, 1); }

    // Opus silence (RFC 6716) in Ogg (RFC 3533, RFC 7845): 100 packets of 20 ms.
    public static byte[] Ogg()
    {
        byte[] silence = { 0xFC, 0xFF, 0xFE };
        byte[][] sound = Enumerable.Repeat(silence, 100).ToArray();
        return Join(Page(2, 0, 0, Join(A("OpusHead"), new byte[] { 1, 2 }, L(0, 2), L(48000, 4), L(0, 2), new byte[1])), Page(0, 0, 1, Join(A("OpusTags"), L(10, 4), A("PowerSharp"), L(0, 4))), Page(4, 96000, 2, sound));
    }

    static byte[] Page(int kind, long position, int number, params byte[][] packets)
    {
        byte[] page = Join(A("OggS"), new byte[] { 0, (byte)kind }, L(position, 8), L(1, 4), L(number, 4), new byte[4], new[] { (byte)packets.Length }, packets.Select(p => (byte)p.Length).ToArray(), Join(packets));
        uint crc = 0;
        foreach (byte b in page) { crc ^= (uint)b << 24; for (int i = 0; i < 8; i++) { crc = (crc & 0x80000000) != 0 ? crc << 1 ^ 0x04C11DB7 : crc << 1; } }
        L(crc, 4).CopyTo(page, 22);
        return page;
    }
}
