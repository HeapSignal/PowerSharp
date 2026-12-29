// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// Makes fonts that a presentation can embed of the font programs of a PDF file (T31.22.05, FR-IMP-203). A program in a PDF file is mostly a subset without character map and name: the character map
/// comes from the text of the glyphs that the pages show, the name from the font descriptor, and the outlines stay as they are.
/// </summary>
/// <remarks>
/// <para>
/// <c>fsType</c> of the <c>OS/2</c> table decides whether a font may be embedded. A program without that table, as bare CFF and Type 1 programs are, says nothing about it and is not embedded. Neither is
/// a subset whose font may be embedded only as a whole.
/// </para>
/// <para>
/// A character keeps the first glyph that shows it. Characters of scripts whose letters change their shape are left out, because one glyph of each cannot show their words.
/// </para>
/// </remarks>
/// <param name="target">The presentation.</param>
internal sealed class FontRebuilder(Presentation target)
{
    private const int StyleCount = 4;
    private const int NameHeaderLength = 6;
    private const int NameRecordLength = 12;
    private const int PostLength = 32;
    private const int EnglishUnitedStates = 0x409;

    private static readonly string[] s_styles = ["Regular", "Bold", "Italic", "Bold Italic"];

    // What a renderer needs. Layout tables may name glyphs that the subset lost, and a signature is of the whole font.
    private static readonly uint[] s_kept =
    [
        SfntTag.Head, SfntTag.Hhea, SfntTag.Hmtx, SfntTag.Maxp, SfntTag.Os2, SfntTag.Glyf, SfntTag.Loca, SfntTag.Cff, SfntTag.Make("cvt "), SfntTag.Make("fpgm"), SfntTag.Make("prep"),
        SfntTag.Make("gasp"), SfntTag.Make("VORG"),
    ];

    // From the first to the last character of the scripts whose letters join, stack or change their order.
    private static readonly (int First, int Last)[] s_shaped =
    [
        (0x0600, 0x0DFF), (0x0F00, 0x109F), (0x1700, 0x18AF), (0x1900, 0x1CFF), (0xA800, 0xAAFF), (0xABC0, 0xABFF), (0xFB50, 0xFDFF), (0xFE70, 0xFEFE), (0x10A00, 0x11FFF),
    ];

    private readonly Dictionary<PdfFont, Source> _byFont = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Source> _byContent = new(StringComparer.Ordinal);
    private readonly List<Source> _sources = [];

    /// <summary>Tells whether the permissions of a program allow it to be embedded.</summary>
    /// <param name="program">The program.</param>
    /// <param name="isSubset">Whether it is a subset of its font.</param>
    /// <returns><see langword="true"/> when it may be embedded.</returns>
    public static bool MayEmbed(EmbeddedProgram program, bool isSubset)
    {
        ArgumentNullException.ThrowIfNull(program);
        return !program.IsBare
            && program.Face.GetTable(new OpenTypeTag(SfntTag.Os2)).Length >= Os2Table.MinimumLength
            && EmbeddingPolicy.Decide(program.Face.EmbeddingPermissions, EmbeddingTarget.Pptx).Action is var action
            && (action == EmbeddingAction.EmbedSubset || (action == EmbeddingAction.EmbedFull && !isSubset));
    }

    /// <summary>Takes in the glyphs of a page and what they mean, before its text is converted.</summary>
    /// <param name="marks">The marks of the page.</param>
    /// <param name="load">Loads the program of a font; <see langword="null"/> for none.</param>
    public void Add(IEnumerable<PageMark> marks, Func<PdfFont, EmbeddedProgram?> load)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(load);
        foreach (PageMark mark in marks)
        {
            if (mark is GroupMark group)
            {
                Add(group.Marks, load);
            }
            else if (mark is TextMark text && text.Font.Substitute is null && GetSource(text.Font, load) is { } source)
            {
                foreach (TextGlyph glyph in text.Glyphs)
                {
                    source.Add(glyph);
                }
            }
        }
    }

    /// <summary>Finds the font that stands for one of the file, with its name and its glyphs.</summary>
    /// <param name="font">The font of the file, whose glyphs were taken in.</param>
    /// <returns>The font, or <see langword="null"/> when it cannot be made or must not be embedded.</returns>
    public SubstituteFont? Find(PdfFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (!_byFont.TryGetValue(font, out Source? source) || Load(source) is not { } face)
        {
            return null;
        }

        source.IsUsed = true;
        return new SubstituteFont(face, source.Typeface!, IsSyntheticBold: false, IsSyntheticItalic: false, IsSameFamily: true);
    }

    /// <summary>Embeds the fonts that <see cref="Find"/> gave, with the characters of all pages.</summary>
    /// <returns>The number of typefaces.</returns>
    public int Embed()
    {
        int count = 0;
        foreach (IGrouping<string, Source> styles in _sources.Where(static source => source.IsUsed).GroupBy(static source => source.Typeface!, StringComparer.OrdinalIgnoreCase))
        {
            var data = new IBlobSource?[StyleCount];
            FontFace? first = null;
            foreach (Source source in styles)
            {
                FontFace face = Load(source)!;
                first ??= face;
                data[source.Style] = target.Blobs.Get(target.Blobs.Add(EotCodec.Encode(face.GetFontProgram().Span, new EotEncodeOptions { IsSubset = source.IsSubset })));
            }

            target.Fonts.SetEmbeddedFont(new EmbeddedFont(Describe(styles.Key, first!), data[0], data[1], data[2], data[3]));
            count++;
        }

        return count;
    }

    /// <summary>Makes a font program with a name and a character map of its own.</summary>
    /// <param name="face">The program of the file. It has <c>head</c>, <c>hhea</c>, <c>hmtx</c>, <c>maxp</c>, <c>OS/2</c> and outlines.</param>
    /// <param name="family">The family name.</param>
    /// <param name="style">The style: 0 regular, 1 bold, 2 italic, 3 bold italic.</param>
    /// <param name="characters">The glyphs of the characters; at least one.</param>
    /// <returns>The program.</returns>
    public static byte[] Build(FontFace face, string family, int style, IReadOnlyDictionary<int, ushort> characters)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentException.ThrowIfNullOrEmpty(family);
        ArgumentNullException.ThrowIfNull(characters);
        SortedDictionary<int, ushort> map = new(characters.ToDictionary());
        Dictionary<uint, byte[]> tables = [];
        foreach (uint tag in s_kept)
        {
            if (face.GetTable(new OpenTypeTag(tag)) is { IsEmpty: false } table)
            {
                tables.Add(tag, table.ToArray());
            }
        }

        AddSpace(face, tables, map);
        SetStyle(tables, style, map);
        tables[SfntTag.Cmap] = WriteCmap(map);
        tables[SfntTag.Name] = WriteNames(face.GetTable(new OpenTypeTag(SfntTag.Name)).Span, family, style);
        tables[SfntTag.Post] = WritePost(face.GetTable(new OpenTypeTag(SfntTag.Post)).Span);
        return FontProgramBuilder.Build(
            tables.ContainsKey(SfntTag.Cff) ? SfntDirectory.OpenTypeCffVersion : SfntDirectory.TrueTypeVersion,
            [.. tables.Select(static table => new KeyValuePair<uint, ReadOnlyMemory<byte>>(table.Key, table.Value))]);
    }

    private static FontFace? Load(Source source)
    {
        if (source.Characters.Count == 0)
        {
            return null;
        }

        if (source.Face is null || source.FaceCharacters != source.Characters.Count)
        {
            byte[] program = Build(source.Program.Face, source.Typeface!, source.Style, source.Characters);
            source.Face = FontFace.Load(program) is [var face, ..] ? face : null;
            source.FaceCharacters = source.Characters.Count;
        }

        return source.Face;
    }

    private Source? GetSource(PdfFont font, Func<PdfFont, EmbeddedProgram?> load)
    {
        if (_byFont.TryGetValue(font, out Source? source))
        {
            return source;
        }

        if (load(font) is not { } program || !MayEmbed(program, font.Names.IsSubset) || !HasTables(program.Face))
        {
            return null;
        }

        // Two fonts of a file can have the same program, and each reader of the file loads its own.
        string family = GlyphBoxes.Clean(font.Descriptor.FontFamily ?? font.Names.Family).Trim();
        family = family.Length == 0 ? "Embedded Font" : family;
        int style = (font.Descriptor.IsBold ? 1 : 0) + (font.Descriptor.IsItalic ? 2 : 0);
        string content = Convert.ToHexString(SHA256.HashData(program.Face.GetFontProgram().Span)) + style.ToString(CultureInfo.InvariantCulture) + family;
        if (!_byContent.TryGetValue(content, out source))
        {
            source = new Source(program, style, font.Names.IsSubset);
            source.Typeface = ChooseName(family, style);
            _byContent.Add(content, source);
            _sources.Add(source);
        }

        _byFont.Add(font, source);
        return source;
    }

    // Every subset is a typeface of its own: an entry of the presentation has one font for each style.
    private string ChooseName(string family, int style)
    {
        string name = family;
        for (int number = 2; IsTaken(name, style); number++)
        {
            name = family + " " + number.ToString(CultureInfo.InvariantCulture);
        }

        return name;
    }

    private bool IsTaken(string name, int style)
    {
        return target.FontsForReading.EmbeddedFonts.Any(font => string.Equals(font.Typeface, name, StringComparison.OrdinalIgnoreCase))
            || _sources.Any(source => source.Style == style && string.Equals(source.Typeface, name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasTables(FontFace face)
    {
        return Has(SfntTag.Head) && Has(SfntTag.Hhea) && Has(SfntTag.Hmtx) && Has(SfntTag.Maxp) && ((Has(SfntTag.Glyf) && Has(SfntTag.Loca)) || Has(SfntTag.Cff));

        bool Has(uint tag)
        {
            return !face.GetTable(new OpenTypeTag(tag)).IsEmpty;
        }
    }

    // Many files move the text on instead of showing a space, and the text of a slide has one. A font without a space gets an empty glyph, which a CFF table does not take as easily.
    private static void AddSpace(FontFace face, Dictionary<uint, byte[]> tables, SortedDictionary<int, ushort> map)
    {
        int glyphs = face.GlyphCount;
        if (map.ContainsKey(' ') || glyphs >= ushort.MaxValue || !tables.TryGetValue(SfntTag.Loca, out byte[]? loca) || tables[SfntTag.Head].Length < HeadTable.Length)
        {
            return;
        }

        bool isLong = BinaryPrimitives.ReadInt16BigEndian(tables[SfntTag.Head].AsSpan(50)) != 0;
        int entry = isLong ? 4 : 2;
        int metrics = BinaryPrimitives.ReadUInt16BigEndian(tables[SfntTag.Hhea].AsSpan(34));
        byte[] old = tables[SfntTag.Hmtx];
        if (loca.Length < (glyphs + 1) * entry || metrics == 0 || old.Length < (4 * metrics) + (2 * (glyphs - metrics)))
        {
            return;
        }

        loca = loca[..((glyphs + 1) * entry)];
        tables[SfntTag.Loca] = [.. loca, .. loca[^entry..]];

        // The glyphs after the last metric share its advance, so the new glyph makes a metric for each of them.
        byte[] all = new byte[4 * (glyphs + 1)];
        for (int glyph = 0; glyph < glyphs; glyph++)
        {
            int metric = Math.Min(glyph, metrics - 1);
            old.AsSpan(4 * metric, 2).CopyTo(all.AsSpan(4 * glyph));
            old.AsSpan(glyph < metrics ? (4 * glyph) + 2 : (4 * metrics) + (2 * (glyph - metrics)), 2).CopyTo(all.AsSpan((4 * glyph) + 2));
        }

        BinaryPrimitives.WriteUInt16BigEndian(all.AsSpan(4 * glyphs), (ushort)(face.UnitsPerEm / 4));
        tables[SfntTag.Hmtx] = all;
        BinaryPrimitives.WriteUInt16BigEndian(tables[SfntTag.Hhea].AsSpan(34), (ushort)(glyphs + 1));
        BinaryPrimitives.WriteUInt16BigEndian(tables[SfntTag.Maxp].AsSpan(4), (ushort)(glyphs + 1));
        map.Add(' ', (ushort)glyphs);
    }

    private static void SetStyle(Dictionary<uint, byte[]> tables, int style, SortedDictionary<int, ushort> map)
    {
        const int MacStyle = 44;
        const int Selection = 62;
        const int FirstCharacter = 64;
        const int StyleBits = 0x61;
        BinaryPrimitives.WriteUInt16BigEndian(tables[SfntTag.Head].AsSpan(MacStyle), (ushort)style);
        Span<byte> os2 = tables[SfntTag.Os2];
        int selection = (style & 1) != 0 ? 0x20 : 0;
        selection |= (style & 2) != 0 ? 0x01 : 0;
        selection = selection == 0 ? 0x40 : selection;
        BinaryPrimitives.WriteUInt16BigEndian(os2[Selection..], (ushort)((BinaryPrimitives.ReadUInt16BigEndian(os2[Selection..]) & ~StyleBits) | selection));
        BinaryPrimitives.WriteUInt16BigEndian(os2[FirstCharacter..], (ushort)Math.Min(map.Keys.First(), ushort.MaxValue));
        BinaryPrimitives.WriteUInt16BigEndian(os2[(FirstCharacter + 2)..], (ushort)Math.Min(map.Keys.Last(), ushort.MaxValue));
    }

    // Format 4 has the characters up to U+FFFF, which is all that old programs read; format 12 has all of them.
    private static byte[] WriteCmap(SortedDictionary<int, ushort> map)
    {
        List<(int First, int Last, int Glyph)> ranges = [];
        foreach ((int character, ushort glyph) in map)
        {
            if (ranges.Count > 0 && ranges[^1] is var last && last.Last == character - 1 && last.Glyph + (character - last.First) == glyph && character != 0x10000)
            {
                ranges[^1] = last with { Last = character };
            }
            else
            {
                ranges.Add((character, character, glyph));
            }
        }

        List<(int First, int Last, int Glyph)> basic = [.. ranges.Where(static range => range.Last < ushort.MaxValue), (ushort.MaxValue, ushort.MaxValue, 0)];
        bool hasMore = ranges.Exists(static range => range.Last >= ushort.MaxValue);
        int format4 = 16 + (8 * basic.Count);
        int start = hasMore ? 20 : 12;
        byte[] table = new byte[start + format4 + (hasMore ? 16 + (12 * ranges.Count) : 0)];
        Span<byte> span = table;
        Put(span, 0, 0, hasMore ? 2 : 1, 3, 1, 0, start);
        if (hasMore)
        {
            Put(span, 12, 3, 10);
            BinaryPrimitives.WriteInt32BigEndian(span[16..], start + format4);
        }

        int count = basic.Count;
        int power = System.Numerics.BitOperations.Log2((uint)count);
        Span<byte> four = span.Slice(start, format4);
        Put(four, 0, 4, format4, 0, 2 * count, 2 << power, power, 2 * (count - (1 << power)));
        for (int i = 0; i < count; i++)
        {
            Put(four, 14 + (2 * i), basic[i].Last);
            Put(four, 16 + (2 * (count + i)), basic[i].First);
            Put(four, 16 + (2 * ((2 * count) + i)), i == count - 1 ? 1 : basic[i].Glyph - basic[i].First);
        }

        if (hasMore)
        {
            Span<byte> twelve = span[(start + format4)..];
            Put(twelve, 0, 12, 0);
            BinaryPrimitives.WriteInt32BigEndian(twelve[4..], twelve.Length);
            BinaryPrimitives.WriteInt32BigEndian(twelve[12..], ranges.Count);
            for (int i = 0; i < ranges.Count; i++)
            {
                BinaryPrimitives.WriteInt32BigEndian(twelve[(16 + (12 * i))..], ranges[i].First);
                BinaryPrimitives.WriteInt32BigEndian(twelve[(20 + (12 * i))..], ranges[i].Last);
                BinaryPrimitives.WriteInt32BigEndian(twelve[(24 + (12 * i))..], ranges[i].Glyph);
            }
        }

        return table;
    }

    // The names of the font, and what the old table says about its owner and its licence.
    private static byte[] WriteNames(ReadOnlySpan<byte> old, string family, int style)
    {
        string full = style == 0 ? family : family + " " + s_styles[style];
        string postScript = string.Concat((family + "-" + s_styles[style]).Where(static c => c is > ' ' and < (char)127 && !"[](){}<>/%".Contains(c, StringComparison.Ordinal)));
        SortedDictionary<int, byte[]> names = ReadLegalNames(old);
        names[NameIds.FamilyName] = Encoding.BigEndianUnicode.GetBytes(family);
        names[NameIds.SubfamilyName] = Encoding.BigEndianUnicode.GetBytes(s_styles[style]);
        names[NameIds.UniqueId] = Encoding.BigEndianUnicode.GetBytes(full);
        names[NameIds.FullName] = Encoding.BigEndianUnicode.GetBytes(full);
        names[NameIds.PostScriptName] = Encoding.BigEndianUnicode.GetBytes(postScript[..Math.Min(postScript.Length, 63)]);
        if (!names.ContainsKey(NameIds.Version))
        {
            names[NameIds.Version] = Encoding.BigEndianUnicode.GetBytes("Version 1.0");
        }

        int start = NameHeaderLength + (NameRecordLength * names.Count);
        byte[] table = new byte[start + names.Values.Sum(static name => name.Length)];
        Put(table, 0, 0, names.Count, start);
        int record = NameHeaderLength;
        int position = start;
        foreach ((int id, byte[] name) in names)
        {
            Put(table, record, 3, 1, EnglishUnitedStates, id, name.Length, position - start);
            name.CopyTo(table, position);
            record += NameRecordLength;
            position += name.Length;
        }

        return table;
    }

    // Copyright, version, trademark, maker, designer, addresses and licence, in English for Windows.
    private static SortedDictionary<int, byte[]> ReadLegalNames(ReadOnlySpan<byte> table)
    {
        SortedDictionary<int, byte[]> names = [];
        if (table.Length < NameHeaderLength)
        {
            return names;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(table[2..]);
        int storage = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        for (int i = 0; i < count && NameHeaderLength + ((i + 1) * NameRecordLength) <= table.Length; i++)
        {
            ReadOnlySpan<byte> record = table.Slice(NameHeaderLength + (i * NameRecordLength), NameRecordLength);
            int id = BinaryPrimitives.ReadUInt16BigEndian(record[6..]);
            int length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            int start = storage + BinaryPrimitives.ReadUInt16BigEndian(record[10..]);
            if (BinaryPrimitives.ReadUInt16BigEndian(record) == 3 && BinaryPrimitives.ReadUInt16BigEndian(record[2..]) is 1 or 10
                && BinaryPrimitives.ReadUInt16BigEndian(record[4..]) == EnglishUnitedStates && id is NameIds.Copyright or NameIds.Version or (>= 7 and <= 14)
                && length > 0 && start + length <= table.Length)
            {
                names[id] = table.Slice(start, length).ToArray();
            }
        }

        return names;
    }

    // Format 3: no names of glyphs. The slant, the underline and the pitch stay.
    private static byte[] WritePost(ReadOnlySpan<byte> old)
    {
        byte[] table = new byte[PostLength];
        if (old.Length >= PostLength)
        {
            old[..16].CopyTo(table);
        }

        BinaryPrimitives.WriteInt32BigEndian(table, 0x0003_0000);
        return table;
    }

    private static TextFont Describe(string typeface, FontFace face)
    {
        // The values of LOGFONT.lfPitchAndFamily: 1 fixed and 2 variable pitch.
        ReadOnlySpan<byte> panose = face.GetTable(new OpenTypeTag(SfntTag.Os2)).Span.Slice(32, 10);
        bool isFixed = BinaryPrimitives.ReadUInt32BigEndian(face.GetTable(new OpenTypeTag(SfntTag.Post)).Span[12..]) != 0;
        return new TextFont(typeface, panose.ContainsAnyExcept((byte)0) ? Convert.ToHexString(panose) : null, (byte)(isFixed ? 1 : 2), 0);
    }

    private static void Put(Span<byte> table, int position, params ReadOnlySpan<int> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table[(position + (2 * i))..], unchecked((ushort)values[i]));
        }
    }

    /// <summary>A program of the file and the characters that its glyphs show.</summary>
    private sealed class Source(EmbeddedProgram program, int style, bool isSubset)
    {
        public EmbeddedProgram Program { get; } = program;

        public int Style { get; } = style;

        public bool IsSubset { get; } = isSubset;

        public string? Typeface { get; set; }

        public SortedDictionary<int, ushort> Characters { get; } = [];

        public FontFace? Face { get; set; }

        public int FaceCharacters { get; set; }

        public bool IsUsed { get; set; }

        public void Add(in TextGlyph glyph)
        {
            // The text of a ligature is several characters, and a character map has one for each glyph.
            if (glyph.GlyphId != 0 && glyph.GlyphId < Program.Face.GlyphCount && glyph.Text != PdfFont.UnknownText
                && Rune.DecodeFromUtf16(glyph.Text, out Rune character, out int length) == System.Buffers.OperationStatus.Done && length == glyph.Text.Length
                && !Rune.IsControl(character) && !Array.Exists(s_shaped, range => character.Value >= range.First && character.Value <= range.Last))
            {
                _ = Characters.TryAdd(character.Value, (ushort)glyph.GlyphId);
            }
        }
    }
}
