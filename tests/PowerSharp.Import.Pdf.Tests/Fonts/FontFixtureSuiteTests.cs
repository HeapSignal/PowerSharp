// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Type1;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>A page with one font of each kind and each way from its codes to characters, against the text that the page shows (T31.29.05). Where a font has a program, its glyphs must have outlines.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-005")]
public sealed class FontFixtureSuiteTests
{
    private const string Flex = "0 500 hsbw 100 0 rmoveto 1 callsubr 50 0 rmoveto 2 callsubr -35 0 rmoveto 2 callsubr 10 -10 rmoveto 2 callsubr 25 0 rmoveto 2 callsubr"
        + " 25 0 rmoveto 2 callsubr 10 10 rmoveto 2 callsubr 15 0 rmoveto 2 callsubr 50 200 0 0 callsubr 0 300 rlineto -100 hlineto closepath endchar";

    private const string Descendant = "/DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Test /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 6 0 R /DW 500 >>]";

    // The font is object 5, its descriptor object 6 and its program object 7. Object 8 is for a CMap and object 9 for the one that it uses.
    private static readonly Dictionary<string, Fixture> s_fixtures = new(StringComparer.Ordinal)
    {
        ["Type 1, binary"] = Type1(Type1Form.Raw),
        ["Type 1, PFA"] = Type1(Type1Form.Pfa),
        ["Type 1, PFB"] = Type1(Type1Form.Pfb),
        ["Type 1, encoding of the program"] = new(
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /FontDescriptor 6 0 R >>",
            "/Flags 4 /FontFile 7 0 R",
            new Type1FontWriter { Encoding = "/Encoding 256 array 0 1 255 {1 index exch /.notdef put} for dup 1 /A put dup 2 /germandbls put readonly def", Glyphs = Glyphs("A", "germandbls") }.Write(),
            "0102",
            "A\u00DF"),
        ["CFF, bare"] = new(
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /Encoding << /Differences [1 /A /fi /uni0416 /u1F600] >> /FontDescriptor 6 0 R >>",
            "/Flags 4 /FontFile3 7 0 R",
            Cff("A", "fi", "uni0416", "u1F600"),
            "01020304",
            "A\uFB01\u0416\U0001F600"),
        ["CFF, CID-keyed"] = new(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /ToUnicode 8 0 R /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Test"
                + " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 6 0 R /DW 500 >>] >>",
            "/Flags 4 /FontFile3 7 0 R",
            new CidCffFontWriter(5, 9, 300).Write(),
            "00050009012C",
            "\u4E2D\u6587!",
            "1 begincodespacerange <0000> <FFFF> endcodespacerange 3 beginbfchar <0005> <4E2D> <0009> <6587> <012C> <0021> endbfchar"),
        ["CFF, CID-keyed with a collection"] = new(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Test"
                + " /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >> /FontDescriptor 6 0 R /DW 500 >>] >>",
            "/Flags 4 /FontFile3 7 0 R",
            new CidCffFontWriter(34, 35, 843).Write(),
            "00220023034B",
            "AB\u3042"),
        ["TrueType, nonsymbolic"] = new(
            "<< /Type /Font /Subtype /TrueType /BaseFont /Test /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>",
            "/Flags 32 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, ('A', 1), (0x20AC, 2), (0xE9, 3)).Write(),
            "4180E9",
            "A\u20AC\u00E9"),
        ["TrueType, nonsymbolic with differences"] = new(
            "<< /Type /Font /Subtype /TrueType /BaseFont /Test /Encoding << /BaseEncoding /MacRomanEncoding /Differences [65 /Omega] >> /FontDescriptor 6 0 R >>",
            "/Flags 32 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, (0x3A9, 1), (0x2126, 1), (0xE9, 3)).Write(),
            "418E",
            "\u2126\u00E9"),
        ["TrueType, symbolic with a (3, 0) map"] = new(
            "<< /Type /Font /Subtype /TrueType /BaseFont /Test /ToUnicode 8 0 R /FontDescriptor 6 0 R >>",
            "/Flags 4 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 0, (0xF041, 1), (0xF042, 2)).Write(),
            "4142",
            "\u2713\u2717",
            "1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfrange <41> <42> [<2713> <2717>] endbfrange"),
        ["TrueType, symbolic with names"] = new(
            "<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor 6 0 R >>",
            "/Flags 4 /FontFile2 7 0 R",
            new TrueTypeFontWriter { GlyphNames = [".notdef", "x", "f_l", "alpha"], GlyphCount = 4 }.Map(1, 0, (1, 1), (2, 2), (3, 3)).Write(),
            "010203",
            "xfl\u03B1"),
        ["TrueType, composite"] = new(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H " + Descendant + " >>",
            "/Flags 4 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, ('A', 2), (0x416, 3)).Write(),
            "00020003",
            "A\u0416"),
        ["Type 3"] = new(
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /one 7 0 R /heart 7 0 R >> /Encoding << /Differences [1 /one /heart] >> /FirstChar 1 /Widths [8 8] /Resources << >> >>",
            null,
            "8 0 d0 0 0 5 5 re f"u8.ToArray(),
            "0102",
            "1\u2665"),
        ["Embedded CMap that uses another"] = new(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding 8 0 R " + Descendant + " >>",
            "/Flags 4 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, ('A', 1), ('B', 2), ('C', 3)).Write(),
            "41814342",
            "ABC",
            "1 begincidchar <8143> 2 endcidchar 1 begincidchar <42> 3 endcidchar",
            "2 begincodespacerange <00> <80> <8140> <8FFF> endcodespacerange 1 begincidchar <41> 1 endcidchar"),
        ["Embedded CMap that uses one of Adobe"] = new(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding 8 0 R " + Descendant + " >>",
            "/Flags 4 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, ('A', 1), ('B', 2)).Write(),
            "00010005",
            "AB",
            "/Identity-H usecmap 1 begincidchar <0005> 2 endcidchar"),
        ["ToUnicode that uses another"] = Mapped("/Base usecmap 1 beginbfchar <42> <0079> endbfchar", "4142", "xy", "1 beginbfchar <41> <0078> endbfchar"),
        ["ToUnicode with several characters"] = Mapped("2 beginbfchar <41> <006600660069> <42> <D83DDE00> endbfchar", "4142", "ffi\U0001F600"),
        ["ToUnicode with ranges"] = Mapped("2 beginbfrange <41> <42> <0061> <43> <43> [<0301>] endbfrange", "414243", "ab\u0301"),
        ["ToUnicode without a meaning"] = Mapped("3 beginbfchar <41> <0000> <42> <FFFD> <43> <D83D> endbfchar", "414243", "ABC"),
        ["ToUnicode with codes that are too long"] = Mapped("1 beginbfchar <0041> <0062> endbfchar", "41", "b"),
        ["Names of glyphs"] = new(
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /Encoding << /Differences [1 /eacute /uni00410042 /u1F600 /f_f_i /A.sc /afii10017] >> /FontDescriptor 6 0 R >>",
            "/Flags 4 /FontFile 7 0 R",
            new Type1FontWriter { Glyphs = Glyphs("eacute", "uni00410042", "u1F600", "f_f_i", "A.sc", "afii10017") }.Write(),
            "010203040506",
            "\u00E9AB\U0001F600ffiA\u0410"),
    };

    public static IEnumerable<object[]> Names => s_fixtures.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Page_HasTheText(string name)
    {
        Fixture fixture = s_fixtures[name];
        using var run = new PdfContentRun(
            $"BT /F1 10 Tf 10 50 Td <{fixture.Codes}> Tj ET",
            "/Font << /F1 5 0 R >>",
            null,
            (fixture.Font, null),
            (fixture.Descriptor is null ? "null" : "<< /Type /FontDescriptor /FontName /Test " + fixture.Descriptor + " >>", null),
            ("<< >>", fixture.Program),
            (fixture.OtherCMap is null ? "<< >>" : "<< /Type /CMap /CMapName /Test /UseCMap 9 0 R >>", Encoding.ASCII.GetBytes(fixture.CMap ?? string.Empty)),
            ("<< /Type /CMap /CMapName /Base >>", Encoding.ASCII.GetBytes(fixture.OtherCMap ?? string.Empty)));

        TextMark[] marks = [.. run.Page.Marks.OfType<TextMark>()];

        Assert.AreEqual(fixture.Text, string.Concat(marks.SelectMany(static mark => mark.Glyphs).Select(static glyph => glyph.Text)));
        Assert.AreEqual(0, run.Document.Count("PS3108") + run.Document.Count("PS3109") + run.Document.Count("PS3104"));
        if (fixture.Descriptor is null)
        {
            return;
        }

        foreach (TextMark mark in marks)
        {
            Assert.IsNull(mark.Font.Substitute);
            foreach (TextGlyph glyph in mark.Glyphs)
            {
                Assert.IsFalse(mark.Font.Face.GetOutline(glyph.GlyphId).IsEmpty, glyph.Text);
            }
        }
    }

    // A is a plain glyph, Aacute an accent on it (seac), S has a flex.
    private static Fixture Type1(Type1Form form)
    {
        var font = new Type1FontWriter
        {
            Glyphs = new()
            {
                [".notdef"] = "0 250 hsbw endchar",
                ["A"] = "0 600 hsbw 100 hlineto 100 vlineto closepath endchar",
                ["acute"] = "0 300 hsbw 10 hlineto 10 vlineto closepath endchar",
                ["Aacute"] = "0 600 hsbw 0 100 200 65 194 seac",
                ["S"] = Flex,
            },
        };
        return new Fixture(
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /Encoding << /Differences [193 /Aacute] >> /FontDescriptor 6 0 R >>", "/Flags 32 /FontFile 7 0 R", font.Write(form), "41C153", "A\u00C1S");
    }

    private static Dictionary<string, string> Glyphs(params string[] names)
    {
        return names.ToDictionary(static name => name, static _ => "0 600 hsbw 100 hlineto 100 vlineto closepath endchar").Prepend(new KeyValuePair<string, string>(".notdef", "0 250 hsbw endchar")).ToDictionary();
    }

    private static byte[] Cff(params string[] names)
    {
        LimitGuard guard = new PdfOpenContext().Guard;
        return Type1Converter.ToCff(Type1Parser.Parse(new Type1FontWriter { Glyphs = Glyphs(names) }.Write(), guard)!, guard);
    }

    private static Fixture Mapped(string toUnicode, string codes, string text, string? other = null)
    {
        return new Fixture(
            "<< /Type /Font /Subtype /TrueType /BaseFont /Test /Encoding /WinAnsiEncoding /ToUnicode 8 0 R /FontDescriptor 6 0 R >>",
            "/Flags 32 /FontFile2 7 0 R",
            new TrueTypeFontWriter().Map(3, 1, ('A', 1), ('B', 2), ('C', 3)).Write(),
            codes,
            text,
            toUnicode,
            other);
    }

    private sealed record Fixture(string Font, string? Descriptor, byte[] Program, string Codes, string Text, string? CMap = null, string? OtherCMap = null);
}
