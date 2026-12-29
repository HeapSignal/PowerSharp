// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Fonts;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>Fonts of a file that become embedded fonts of the presentation (T31.22.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-203")]
public sealed class FontRebuilderTests
{
    private const string Text = "BT /F1 20 Tf 10 50 Td (ABBA) Tj ET";
    private const string Resources = "/Resources << /Font << /F1 3 0 R /F2 6 0 R >> >>";

    // The codes of the file are not those of the text, as in most subsets.
    private const string ToUnicode = "/CIDInit /ProcSet findresource begin begincmap 1 begincodespacerange <00> <FF> endcodespacerange 2 beginbfchar <41> <0058> <42> <0394> endbfchar endcmap end";

    private static TrueTypeFontWriter Program(int embeddingType = 0, bool hasOs2 = true)
    {
        return new TrueTypeFontWriter { EmbeddingType = embeddingType, HasOs2 = hasOs2 }.Map(3, 1, ('A', 1), ('B', 2), ('C', 3));
    }

    private static byte[] File(byte[] program, string name = "ABCDEF+Own", string key = "/FontFile2", string content = Text, string subtype = "TrueType", string entries = "")
    {
        return PdfPagesFile.Create(
            string.Empty,
            [(content, Resources)],
            ($"<< /Type /Font /Subtype /{subtype} /BaseFont /{name} /Encoding /WinAnsiEncoding /FirstChar 65 /Widths [200 300 400] /FontDescriptor 4 0 R {entries} >>", null),
            ($"<< /Type /FontDescriptor /FontName /{name} /Flags 32 {key} 5 0 R >>", null),
            ("<< >>", program),
            ($"<< /Type /Font /Subtype /{subtype} /BaseFont /{name} /Encoding /WinAnsiEncoding /FirstChar 65 /Widths [200 300 400] /FontDescriptor 4 0 R >>", null),
            ("<< >>", System.Text.Encoding.ASCII.GetBytes(ToUnicode)));
    }

    private static PdfReadOptions Options(params byte[][] fonts)
    {
        return new PdfReadOptions
        {
            Mode = PdfImportMode.Editable,
            RebuildFonts = true,
            Fonts = new FontOptions
            {
                Sources = new FontSourceSet { IncludeSystemFonts = false, MemoryFonts = [new TrueTypeFontWriter { Family = "Other" }.Map(3, 1, ('A', 1), ('B', 2)).Write(), .. fonts.Select(static font => (ReadOnlyMemory<byte>)font)] },
                DefaultRegularFont = "Other",
            },
        };
    }

    private static FontFace Load(EmbeddedFont font, Func<EmbeddedFont, Primitives.Blobs.IBlobSource?>? style = null)
    {
        using Stream stream = (style ?? (static f => f.Regular))(font)!.OpenRead();
        using var data = new MemoryStream();
        stream.CopyTo(data);
        return FontFace.Load(EotCodec.Decode(data.ToArray()).FontData).Single();
    }

    private static string[] Typefaces(Presentation presentation)
    {
        return
        [
            .. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Shapes.VectorShape>().Where(static shape => shape.TextBody is not null)
                .SelectMany(static shape => shape.TextBody!.Paragraphs).SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties.Latin?.Typeface ?? "-").Distinct(),
        ];
    }

    [TestMethod]
    public void Import_EmbedsTheFont_WithItsNameItsOutlinesAndTheCharactersOfTheText()
    {
        byte[] program = Program().Write();
        using var presentation = Presentation.Create();

        PdfImportResult result = PdfImporter.ImportPages(presentation, File(program, entries: "/ToUnicode 7 0 R"), Options());

        EmbeddedFont font = presentation.Fonts.EmbeddedFonts.Single();
        Assert.AreEqual("Own", font.Typeface);
        Assert.IsTrue(font.IsSubset);
        Assert.AreSequenceEqual(["Own"], Typefaces(presentation));
        Assert.IsEmpty(result.Report.FontSubstitutions);
        FontFace face = Load(font);
        FontFace original = FontFace.Load(program).Single();
        Assert.AreEqual(("Own", "Regular"), (face.FamilyName, face.SubfamilyName));
        Assert.IsFalse(face.TryGetGlyph('A', out _), "the codes of the file are not characters");
        Assert.IsFalse(face.TryGetGlyph('C', out _), "no page shows it");
        foreach ((int character, ushort glyph) in new[] { ((int)'X', (ushort)1), (0x394, (ushort)2) })
        {
            Assert.IsTrue(face.TryGetGlyph(character, out ushort found));
            Assert.AreEqual(glyph, found);
            Assert.AreEqual(FontTestDocument.Outline(original, glyph), FontTestDocument.Outline(face, found));
            Assert.AreEqual(((IFontFaceRef)original).GetHorizontalAdvance(glyph), ((IFontFaceRef)face).GetHorizontalAdvance(found));
        }

        Assert.IsTrue(face.TryGetGlyph(' ', out ushort space));
        Assert.AreEqual(string.Empty, FontTestDocument.Outline(face, space));
    }

    [TestMethod]
    public void EmbeddedFont_IsInTheSavedFile()
    {
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(presentation, File(Program().Write()), Options());
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        file.Position = 0;

        using var loaded = Presentation.Load(file);

        Assert.AreEqual("Own", Load(loaded.Fonts.EmbeddedFonts.Single()).FamilyName);
    }

    [TestMethod]
    [DataRow(0x0000, true)]
    [DataRow(0x0004, true)]
    [DataRow(0x0008, true)]
    [DataRow(0x0002, false)]
    [DataRow(0x0100, false)]
    [DataRow(0x0200, false)]
    public void FsType_Decides(int type, bool isEmbedded)
    {
        Check(File(Program(type).Write()), isEmbedded);
    }

    [TestMethod]
    public void WholeFont_ThatMustNotBeSubset_IsEmbedded()
    {
        Check(File(Program(0x0100).Write(), name: "Own"), true);
    }

    [TestMethod]
    public void ProgramWithoutOs2_IsNotEmbedded()
    {
        Check(File(Program(hasOs2: false).Write()), false);
    }

    [TestMethod]
    public void Type1Program_HasNoOs2_AndIsNotEmbedded()
    {
        byte[] program = new Type1FontWriter
        {
            Glyphs = new() { [".notdef"] = "0 250 hsbw endchar", ["A"] = "0 600 hsbw 10 hlineto 10 vlineto closepath endchar", ["B"] = "0 600 hsbw 20 hlineto 20 vlineto closepath endchar" },
        }.Write();
        Check(File(program, key: "/FontFile", subtype: "Type1"), false);
    }

    [TestMethod]
    public void FamilyOfTheMachine_IsUsedInstead()
    {
        using var presentation = Presentation.Create();

        _ = PdfImporter.ImportPages(presentation, File(Program().Write()), Options(new TrueTypeFontWriter { Family = "Own" }.Map(3, 1, ('A', 1), ('B', 2)).Write()));

        Assert.IsEmpty(presentation.Fonts.EmbeddedFonts);
        Assert.AreSequenceEqual(["Own"], Typefaces(presentation));
    }

    [TestMethod]
    public void WithoutTheOption_NothingIsEmbedded()
    {
        using var presentation = Presentation.Create();

        PdfImportResult result = PdfImporter.ImportPages(presentation, File(Program().Write()), Options() with { RebuildFonts = false });

        Assert.IsEmpty(presentation.Fonts.EmbeddedFonts);
        Assert.HasCount(1, result.Report.FontSubstitutions);
    }

    [TestMethod]
    public void TwoFontsWithOneProgram_AreOneTypeface()
    {
        using var presentation = Presentation.Create();

        _ = PdfImporter.ImportPages(presentation, File(Program().Write(), content: Text + " BT /F2 20 Tf 10 20 Td (CC) Tj ET"), Options());

        FontFace face = Load(presentation.Fonts.EmbeddedFonts.Single());
        Assert.IsTrue(face.TryGetGlyph('A', out _));
        Assert.IsTrue(face.TryGetGlyph('C', out _));
        Assert.AreSequenceEqual(["Own"], Typefaces(presentation));
    }

    [TestMethod]
    public void SecondImport_GetsANameOfItsOwn()
    {
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(presentation, File(Program().Write()), Options());

        _ = PdfImporter.ImportPages(presentation, File(Program().Write(), content: "BT /F1 20 Tf 10 50 Td (CC) Tj ET"), Options());

        Assert.AreSequenceEqual(["Own", "Own 2"], presentation.Fonts.EmbeddedFonts.Select(static font => font.Typeface));
        Assert.AreSequenceEqual(["Own", "Own 2"], Typefaces(presentation));
        Assert.IsTrue(Load(presentation.Fonts.EmbeddedFonts[1]).TryGetGlyph('C', out _));
    }

    [TestMethod]
    public void BoldItalicFont_IsTheStyleOfItsTypeface()
    {
        using var presentation = Presentation.Create();

        _ = PdfImporter.ImportPages(presentation, File(Program().Write(), name: "ABCDEF+Own-BoldItalic"), Options());

        EmbeddedFont font = presentation.Fonts.EmbeddedFonts.Single();
        Assert.AreEqual((true, true, true), (font.Regular is null, font.Bold is null, font.Italic is null));
        FontFace face = Load(font, static f => f.BoldItalic);
        Assert.AreEqual(("Own", "Bold Italic"), (face.FamilyName, face.SubfamilyName));
    }

    [TestMethod]
    public void Build_MapsRangesAndCharactersAboveTheFirstPlane()
    {
        FontFace original = FontFace.Load(Program().Write()).Single();
        Dictionary<int, ushort> characters = new() { ['A'] = 1, ['B'] = 2, ['C'] = 3, ['D'] = 9, ['F'] = 5, [0xFFFF] = 6, [0x10000] = 7, [0x1F600] = 8 };

        FontFace face = FontFace.Load(FontRebuilder.Build(original, "New Name", 1, characters)).Single();

        foreach ((int character, ushort glyph) in characters)
        {
            Assert.IsTrue(face.TryGetGlyph(character, out ushort found), $"U+{character:X4}");
            Assert.AreEqual(glyph, found);
        }

        Assert.IsFalse(face.TryGetGlyph('E', out _));
        Assert.AreEqual(("New Name", "Bold", "NewName-Bold"), (face.FamilyName, face.SubfamilyName, face.PostScriptName));
    }

    private static void Check(byte[] file, bool isEmbedded)
    {
        using var presentation = Presentation.Create();

        PdfImportResult result = PdfImporter.ImportPages(presentation, file, Options());

        Assert.HasCount(isEmbedded ? 1 : 0, presentation.Fonts.EmbeddedFonts);
        Assert.HasCount(isEmbedded ? 0 : 1, result.Report.FontSubstitutions);
        Assert.AreSequenceEqual([isEmbedded ? "Own" : "Other"], Typefaces(presentation));
    }
}
