// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Benchmarks.Import;

/// <summary>PDF files for the benchmarks, written here: Letter pages with a standard font. They are the same on each computer.</summary>
internal static class PdfBenchmarkFiles
{
    public const int GlyphsPerPage = 3_000;
    public const int PathsPerPage = 200;

    private const int LettersPerLine = 75;
    private const int ImageSide = 128;

    /// <summary>A file whose pages have 3,000 glyphs, 200 paths and the two images of the file (NFR-IMP-001).</summary>
    public static byte[] Create(int pages)
    {
        var file = new Writer();
        int first = 7;
        file.Add($"<< /Type /Catalog /Pages 2 0 R >>");
        file.Add($"<< /Type /Pages /MediaBox [0 0 612 792] /Count {pages} /Kids [{string.Join(' ', Enumerable.Range(0, pages).Select(page => string.Create(CultureInfo.InvariantCulture, $"{first + (2 * page)} 0 R")))}] >>");
        file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        file.Add(ImageEntries, Pixels(1));
        file.Add(ImageEntries, Pixels(2));
        for (int page = 0; page < pages; page++)
        {
            int content = first + (2 * page) + 1;
            file.Add($"<< /Type /Page /Parent 2 0 R /Contents {content} 0 R /Resources << /Font << /F1 3 0 R /F2 4 0 R >> /XObject << /I1 5 0 R /I2 6 0 R >> >> >>");
            file.Add(string.Empty, Encoding.ASCII.GetBytes(Content(page)));
        }

        return file.ToArray();
    }

    private static string ImageEntries => $"/Type /XObject /Subtype /Image /Width {ImageSide} /Height {ImageSide} /ColorSpace /DeviceRGB /BitsPerComponent 8";

    // A title, paragraphs of five lines, a bar chart of rectangles and polylines, and the images.
    private static string Content(int page)
    {
        var text = new StringBuilder();
        int glyphs = 0;
        uint random = (uint)page + 1;
        double y = 740;
        for (int line = 0; glyphs < GlyphsPerPage; line++)
        {
            var letters = new StringBuilder();
            while (letters.Length < LettersPerLine && glyphs + letters.Length < GlyphsPerPage)
            {
                random = (random * 1_103_515_245) + 12_345;
                _ = letters.Append((random >> 16) % 6 == 0 && letters.Length > 0 && letters[^1] != ' ' ? ' ' : (char)('a' + ((random >> 20) % 26)));
            }

            glyphs += letters.Length;
            y -= line % 5 == 0 ? 18 : 11;
            _ = text.Append(CultureInfo.InvariantCulture, $"BT /{(line % 5 == 0 ? "F2" : "F1")} 9 Tf 54 {y:0.##} Td ({letters}) Tj ET\n");
        }

        for (int path = 0; path < PathsPerPage; path++)
        {
            int x = 54 + (path % 50 * 10);
            int bottom = 40 + (path / 50 * 40);
            random = (random * 1_103_515_245) + 12_345;
            int height = 5 + (int)((random >> 16) % 30);
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"{path % 7 / 7.0:0.##} {path % 5 / 5.0:0.##} {path % 3 / 3.0:0.##} {(path % 2 == 0 ? "rg" : "RG")} {x} {bottom} m {x + 7} {bottom} l {x + 7} {bottom + height} l {x + 3} {bottom + height + 2} {x + 2} {bottom + height} {x} {bottom + height} c {(path % 2 == 0 ? "f" : "s")}\n");
        }

        return text.Append("q 60 0 0 60 400 210 cm /I1 Do Q q 60 0 0 60 480 210 cm /I2 Do Q\n").ToString();
    }

    private static byte[] Pixels(uint seed)
    {
        byte[] pixels = new byte[ImageSide * ImageSide * 3];
        for (int i = 0; i < pixels.Length; i++)
        {
            seed = (seed * 1_103_515_245) + 12_345;
            pixels[i] = (byte)((i / 192) + (seed >> 29));
        }

        return pixels;
    }

    private sealed class Writer
    {
        private readonly List<byte> _file = [];
        private readonly List<long> _positions = [];

        public Writer()
        {
            Write("%PDF-2.0\n");
        }

        public void Add(string text)
        {
            _positions.Add(_file.Count);
            Write(string.Create(CultureInfo.InvariantCulture, $"{_positions.Count} 0 obj {text} endobj\n"));
        }

        public void Add(string entries, byte[] data)
        {
            _positions.Add(_file.Count);
            Write(string.Create(CultureInfo.InvariantCulture, $"{_positions.Count} 0 obj << {entries} /Length {data.Length} >> stream\n"));
            _file.AddRange(data);
            Write("\nendstream endobj\n");
        }

        public byte[] ToArray()
        {
            long table = _file.Count;
            Write(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {_positions.Count + 1}\n0000000000 65535 f \n"));
            foreach (long position in _positions)
            {
                Write(string.Create(CultureInfo.InvariantCulture, $"{position:0000000000} 00000 n \n"));
            }

            Write(string.Create(CultureInfo.InvariantCulture, $"trailer << /Size {_positions.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n"));
            return [.. _file];
        }

        private void Write(string text)
        {
            _file.AddRange(Encoding.ASCII.GetBytes(text));
        }
    }
}
