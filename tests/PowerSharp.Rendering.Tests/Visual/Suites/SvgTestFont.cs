// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Rendering.Tests.Visual.Suites;

/// <summary>
/// Makes a TrueType font of an SVG font (SVG 1.1, chapter 20), so that a test can give the drawings of the W3C suite the letters that its reference pictures have. SVG 2 has no such fonts and
/// the interpreter does not read them. Glyphs of one character, the advance widths and the kerning pairs are taken over.
/// </summary>
internal static partial class SvgTestFont
{
    private const int Em = 1000;

    /// <summary>Reads a font.</summary>
    /// <param name="svg">The SVG file.</param>
    /// <param name="id">The ID of its <c>font</c> element.</param>
    /// <param name="family">The name that the drawing uses for it.</param>
    /// <param name="weight">The weight that the drawing gives it.</param>
    /// <param name="isItalic">Whether the drawing calls it italic or oblique.</param>
    /// <returns>The face, or <see langword="null"/> when the file has no such font.</returns>
    public static FontFace? Read(byte[] svg, string id, string family, int weight, bool isItalic)
    {
        var document = XDocument.Load(new MemoryStream(svg));
        return document.Descendants().FirstOrDefault(element => element.Name.LocalName == "font" && (string?)element.Attribute("id") == id) is { } font ? Read(font, family, weight, isItalic) : null;
    }

    /// <summary>Reads the fonts that a drawing has inside.</summary>
    /// <param name="drawing">The drawing.</param>
    /// <returns>The faces.</returns>
    public static IEnumerable<FontFace> ReadInside(byte[] drawing)
    {
        foreach (XElement font in XDocument.Load(new MemoryStream(drawing)).Descendants().Where(static element => element.Name.LocalName == "font"))
        {
            XElement? face = font.Elements().FirstOrDefault(static element => element.Name.LocalName == "font-face");
            if ((string?)face?.Attribute("font-family") is { Length: > 0 } family)
            {
                yield return Read(font, family, (string?)face.Attribute("font-weight") is "bold" or "700" ? 700 : 400, (string?)face.Attribute("font-style") is "italic" or "oblique");
            }
        }
    }

    private static FontFace Read(XElement font, string family, int weight, bool isItalic)
    {
        XElement? face = font.Elements().FirstOrDefault(static element => element.Name.LocalName == "font-face");
        double scale = Em / Number(face, "units-per-em", Em);
        double advance = Number(font, "horiz-adv-x", Em);
        List<Glyph> glyphs = [];
        Dictionary<string, int> names = new(StringComparer.Ordinal);
        SortedDictionary<int, int> characters = [];
        foreach (XElement element in font.Elements().Where(static element => element.Name.LocalName is "missing-glyph" or "glyph").OrderBy(static element => element.Name.LocalName == "glyph"))
        {
            int index = glyphs.Count;
            if (index == 0 && element.Name.LocalName == "glyph")
            {
                glyphs.Add(new Glyph([], (int)Math.Round(advance * scale)));
                index++;
            }

            glyphs.Add(new Glyph(Outline((string?)element.Attribute("d") ?? string.Empty, scale), (int)Math.Round(Number(element, "horiz-adv-x", advance) * scale)));
            if ((string?)element.Attribute("glyph-name") is { } name)
            {
                _ = names.TryAdd(name, index);
            }

            if ((string?)element.Attribute("unicode") is { Length: > 0 } text && Rune.DecodeFromUtf16(text, out Rune rune, out int length) == System.Buffers.OperationStatus.Done && length == text.Length)
            {
                _ = characters.TryAdd(rune.Value, index);
            }
        }

        SortedDictionary<(int Left, int Right), int> kerning = [];
        foreach (XElement pair in font.Elements().Where(static element => element.Name.LocalName == "hkern"))
        {
            foreach (int left in Glyphs(pair, "1"))
            {
                foreach (int right in Glyphs(pair, "2"))
                {
                    _ = kerning.TryAdd((left, right), (int)Math.Round(-Number(pair, "k", 0) * scale));
                }
            }
        }

        byte[] file = Write(glyphs, characters, kerning, family, weight, isItalic, (int)Math.Round(Number(face, "ascent", 800) * scale), (int)Math.Round(Number(face, "descent", -200) * scale));
        return FontFace.Load(file)[0];

        IEnumerable<int> Glyphs(XElement pair, string side)
        {
            IEnumerable<int> byName = ((string?)pair.Attribute("g" + side) ?? string.Empty).Split(',').Where(names.ContainsKey).Select(name => names[name]);
            IEnumerable<int> byCharacter = ((string?)pair.Attribute("u" + side) ?? string.Empty).Split(',').Where(static text => text.Length == 1)
                .Where(text => characters.ContainsKey(text[0])).Select(text => characters[text[0]]);
            return byName.Concat(byCharacter);
        }
    }

    private static double Number(XElement? element, string attribute, double other)
    {
        return double.TryParse((string?)element?.Attribute(attribute), CultureInfo.InvariantCulture, out double value) ? value : other;
    }

    [GeneratedRegex(@"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex Tokens { get; }

    /// <summary>Reads path data into contours of quadratic curves.</summary>
    private static List<List<GlyphPoint>> Outline(string data, double scale)
    {
        string[] tokens = [.. Tokens.Matches(data).Select(static match => match.Value)];
        List<List<GlyphPoint>> contours = [];
        List<GlyphPoint> contour = [];
        double x = 0, y = 0, startX = 0, startY = 0, controlX = 0, controlY = 0;
        char command = ' ', previous = ' ';
        int i = 0;
        while (i < tokens.Length)
        {
            if (char.IsAsciiLetter(tokens[i][0]))
            {
                command = tokens[i++][0];
            }
            else if (command is 'M' or 'm')
            {
                command = command == 'M' ? 'L' : 'l';
            }

            double left = char.IsLower(command) ? x : 0;
            double bottom = char.IsLower(command) ? y : 0;
            char kind = char.ToUpperInvariant(command);
            switch (kind)
            {
                case 'M':
                    End();
                    (x, y) = (left + Next(), bottom + Next());
                    (startX, startY) = (x, y);
                    On(x, y);
                    break;
                case 'L':
                    (x, y) = (left + Next(), bottom + Next());
                    On(x, y);
                    break;
                case 'H':
                    x = left + Next();
                    On(x, y);
                    break;
                case 'V':
                    y = bottom + Next();
                    On(x, y);
                    break;
                case 'Q':
                    (controlX, controlY) = (left + Next(), bottom + Next());
                    Curve(left, bottom);
                    break;
                case 'T':
                    (controlX, controlY) = previous is 'Q' or 'T' ? ((2 * x) - controlX, (2 * y) - controlY) : (x, y);
                    Curve(left, bottom);
                    break;
                case 'C' or 'S':
                    double firstX = kind == 'C' ? left + Next() : previous is 'C' or 'S' ? (2 * x) - controlX : x;
                    double firstY = kind == 'C' ? bottom + Next() : previous is 'C' or 'S' ? (2 * y) - controlY : y;
                    (controlX, controlY) = (left + Next(), bottom + Next());
                    (double endX, double endY) = (left + Next(), bottom + Next());
                    Cubic((x, y), (firstX, firstY), (controlX, controlY), (endX, endY));
                    (x, y) = (endX, endY);
                    break;
                case 'Z':
                    End();
                    (x, y) = (startX, startY);
                    break;
                default:
                    throw new FormatException($"The path command '{command}' is not known.");
            }

            previous = kind;
        }

        End();
        return contours;

        double Next()
        {
            return double.Parse(tokens[i++], CultureInfo.InvariantCulture);
        }

        void On(double toX, double toY)
        {
            contour.Add(new GlyphPoint((int)Math.Round(toX * scale), (int)Math.Round(toY * scale), true));
        }

        void Off(double toX, double toY)
        {
            contour.Add(new GlyphPoint((int)Math.Round(toX * scale), (int)Math.Round(toY * scale), false));
        }

        void Curve(double left, double bottom)
        {
            Off(controlX, controlY);
            (x, y) = (left + Next(), bottom + Next());
            On(x, y);
        }

        // Four quadratic pieces, which are closer than a unit of the em.
        void Cubic((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
        {
            const int Pieces = 4;
            for (int piece = 0; piece < Pieces; piece++)
            {
                (double fromX, double fromY, double fromDx, double fromDy) = At((double)piece / Pieces);
                (double toX, double toY, double toDx, double toDy) = At((double)(piece + 1) / Pieces);
                const double Length = 1.0 / Pieces / 4;
                Off(((fromX + toX) / 2) + ((fromDx - toDx) * Length), ((fromY + toY) / 2) + ((fromDy - toDy) * Length));
                On(toX, toY);
            }

            (double X, double Y, double Dx, double Dy) At(double t)
            {
                double s = 1 - t;
                return (
                    (s * s * s * a.X) + (3 * s * s * t * b.X) + (3 * s * t * t * c.X) + (t * t * t * d.X),
                    (s * s * s * a.Y) + (3 * s * s * t * b.Y) + (3 * s * t * t * c.Y) + (t * t * t * d.Y),
                    3 * ((s * s * (b.X - a.X)) + (2 * s * t * (c.X - b.X)) + (t * t * (d.X - c.X))),
                    3 * ((s * s * (b.Y - a.Y)) + (2 * s * t * (c.Y - b.Y)) + (t * t * (d.Y - c.Y))));
            }
        }

        void End()
        {
            if (contour.Count > 1 && contour[^1] == contour[0])
            {
                contour.RemoveAt(contour.Count - 1);
            }

            if (contour.Count > 2)
            {
                contours.Add(contour);
            }

            contour = [];
        }
    }

    private static byte[] Write(
        List<Glyph> glyphs, SortedDictionary<int, int> characters, SortedDictionary<(int Left, int Right), int> kerning, string family, int weight, bool isItalic, int ascent, int descent)
    {
        List<byte> outlines = [];
        List<long> offsets = [0];
        List<int> metrics = [];
        foreach (Glyph glyph in glyphs)
        {
            GlyphPoint[] points = [.. glyph.Contours.SelectMany(static contour => contour)];
            int left = points.Length == 0 ? 0 : points.Min(static point => point.X);
            if (points.Length > 0)
            {
                int end = -1;
                outlines.AddRange(U16(glyph.Contours.Count, left, points.Min(static point => point.Y), points.Max(static point => point.X), points.Max(static point => point.Y)));
                outlines.AddRange(U16([.. glyph.Contours.Select(contour => end += contour.Count), 0]));
                outlines.AddRange(points.Select(static point => (byte)(point.IsOnCurve ? 1 : 0)));
                outlines.AddRange(U16([.. points.Select((point, index) => point.X - (index == 0 ? 0 : points[index - 1].X))]));
                outlines.AddRange(U16([.. points.Select((point, index) => point.Y - (index == 0 ? 0 : points[index - 1].Y))]));
                outlines.AddRange(new byte[(4 - (outlines.Count % 4)) % 4]);
            }

            offsets.Add(outlines.Count);
            metrics.AddRange([glyph.Advance, left]);
        }

        // The checks of a reader ask for the size of the largest outline.
        int mostPoints = glyphs.Max(static glyph => glyph.Contours.Sum(static contour => contour.Count));
        int mostContours = glyphs.Max(static glyph => glyph.Contours.Count);
        int widest = glyphs.Max(static glyph => glyph.Advance);
        int style = (weight >= 600 ? 1 : 0) | (isItalic ? 2 : 0);
        int selection = (weight >= 600 ? 0x20 : 0) | (isItalic ? 1 : 0) | (style == 0 ? 0x40 : 0);
        List<(string Tag, byte[] Data)> tables =
        [
            ("head", [.. U16(1, 0), .. U32(0x00010000, 0, 0x5F0F3CF5), .. U16(0, Em), .. U32(0, 0, 0, 0), .. U16(-Em, -Em, 2 * Em, 2 * Em, style, 8, 2, 1, 0)]),
            ("maxp", [.. U32(0x00010000), .. U16(glyphs.Count, mostPoints, mostContours, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0)]),
            ("hhea", [.. U16(1, 0, ascent, descent, 0, widest, 0, 0, widest, 1, 0, 0, 0, 0, 0, 0, 0, glyphs.Count)]),
            ("OS/2", [.. U16(4, 500, weight, 5, 0), .. U16(650, 700, 0, 140, 650, 700, 0, 480, 50, 260, 0), .. new byte[10], .. U32(1, 0, 0, 0), .. "TEST"u8, .. U16(selection, 32, 0xFFFF, ascent, descent, 0, ascent, -descent), .. U32(1, 0), .. U16(500, 700, 0, 32, 2)]),
            ("hmtx", U16([.. metrics])),
            ("cmap", [.. U16(0, 1, 3, 10), .. U32(12), .. U16(12, 0), .. U32(16 + (12 * characters.Count), 0, characters.Count), .. characters.SelectMany(static pair => U32(pair.Key, pair.Key, pair.Value))]),
            ("name", Names(family, style)),
            ("post", U32(0x00030000, 0, 0, 0, 0, 0, 0, 0)),
            ("loca", U32([.. offsets])),
            ("glyf", [.. outlines]),
        ];
        if (kerning.Count > 0)
        {
            int power = System.Numerics.BitOperations.Log2((uint)kerning.Count);
            tables.Add(("kern",
            [
                .. U16(0, 1, 0, 14 + (6 * kerning.Count), 1, kerning.Count, 6 << power, power, (6 * kerning.Count) - (6 << power)),
                .. kerning.SelectMany(static pair => U16(pair.Key.Left, pair.Key.Right, pair.Value)),
            ]));
        }

        return Sfnt([.. tables]);
    }

    private static byte[] Names(string family, int style)
    {
        string styleName = style switch { 0 => "Regular", 1 => "Bold", 2 => "Italic", _ => "Bold Italic" };
        (int Id, string Text)[] names = [(1, family), (2, styleName), (4, family + " " + styleName), (6, family + "-" + styleName.Replace(" ", string.Empty, StringComparison.Ordinal))];
        List<byte> records = [];
        List<byte> texts = [];
        foreach ((int id, string text) in names)
        {
            byte[] value = Encoding.BigEndianUnicode.GetBytes(text);
            records.AddRange(U16(3, 1, 0x409, id, value.Length, texts.Count));
            texts.AddRange(value);
        }

        return [.. U16(0, names.Length, 6 + (12 * names.Length)), .. records, .. texts];
    }

    private readonly record struct GlyphPoint(int X, int Y, bool IsOnCurve);

    private sealed record Glyph(List<List<GlyphPoint>> Contours, int Advance);
}
