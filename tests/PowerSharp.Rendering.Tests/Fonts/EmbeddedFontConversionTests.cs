// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Embedded fonts in the files of the other formats (FR-LYT-393, FR-ODP-390, FR-ODP-416, FR-PPT-337, FR-PPT-367).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddedFontConversionTests
{
    private const string Family = "Kept Current";
    private const string Unused = "Used By Nobody";

    [TestMethod]
    [Requirement("FR-LYT-393")]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Odp, DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Pptx, DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp, DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pptx, DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Odp, DocumentFormat.Odp)]
    public void EmbeddedFont_IsInTheFileOfTheOtherFormat(DocumentFormat from, DocumentFormat to)
    {
        using FitTestDeck deck = CreateDeck(Family);
        using var source = Presentation.Load(Save(deck.Presentation, from));
        var sink = new RecordingDiagnosticsSink();

        byte[] saved = Save(source, to, sink);

        using var target = Presentation.Load(saved);
        EmbeddedFont font = Assert.ContainsSingle(target.Fonts.EmbeddedFonts);
        Assert.AreEqual((Family, to == DocumentFormat.Odp ? EmbeddedFontFormat.Sfnt : EmbeddedFontFormat.Eot), (font.Typeface, font.Format));
        Assert.IsNotNull(font.Regular);
        byte[]?[]? files = ((IFontEmbedder)RenderingLayoutServices.Default.FontEmbedding!).DecodeToFiles(target, font);
        Assert.AreEqual(Family, FontFace.Load(files![0]!).Single().FamilyName);
        sink.AssertNone("PS2258");
        sink.AssertNone("PS2362");
    }

    [TestMethod]
    [Requirement("FR-ODP-416")]
    [DataRow(OdfExtensions.LibreOffice)]
    [DataRow(OdfExtensions.None)]
    public void StylesOfAFont_AreNamedAsLibreOfficeNamesThem_OrReportedWhenTheyCannotBe(OdfExtensions extensions)
    {
        using FitTestDeck deck = CreateDeck(Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, bold: true), FontEmbeddingScope.AllCharacters);
        Assert.IsNotNull(Assert.ContainsSingle(deck.Presentation.Fonts.EmbeddedFonts).Bold);
        var sink = new RecordingDiagnosticsSink();

        byte[] saved = Save(deck.Presentation, DocumentFormat.Odp, sink, new OdpSaveOptions { EmbedFonts = true, Extensions = extensions });

        using var loaded = Presentation.Load(saved);
        EmbeddedFont font = Assert.ContainsSingle(loaded.Fonts.EmbeddedFonts);
        bool all = extensions == OdfExtensions.LibreOffice;
        Assert.AreEqual((true, all), (font.Regular is not null, font.Bold is not null));
        Assert.AreEqual(all, Read(saved, "content.xml").Contains("loext:font-weight=\"bold\"", StringComparison.Ordinal));
        Assert.HasCount(all ? 0 : 1, sink.With("PS2362"));
    }

    [TestMethod]
    [Requirement("FR-ODP-416")]
    [Requirement("FR-PPT-367")]
    [DataRow(DocumentFormat.Odp, "PS2362")]
    [DataRow(DocumentFormat.Ppt, "PS2258")]
    [DataRow(DocumentFormat.Pptx, "PS2258")]
    public void FontWhosePermissionForbidsIt_IsLeftOutAndReported(DocumentFormat to, string code)
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), Family);
        byte[] file = EmbeddingTestFont.Create(Family, fsType: 2);
        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(Family), EmbeddingTestFont.Store(deck.Presentation, file)));
        var sink = new RecordingDiagnosticsSink();

        using var loaded = Presentation.Load(Save(deck.Presentation, to, sink));

        Assert.IsEmpty(loaded.Fonts.EmbeddedFonts);
        Assert.HasCount(1, sink.With(code));
    }

    [TestMethod]
    [Requirement("FR-PPT-337")]
    public void FontThatNoTextUses_IsInThePptFileWithItsCharacterSetAndPitch()
    {
        using FitTestDeck deck = CreateDeck(Family);
        byte[] file = EmbeddingTestFont.Create(Unused);
        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(Unused, pitchFamily: 0x31, charset: 2), EmbeddingTestFont.Store(deck.Presentation, file)));

        using var loaded = Presentation.Load(Save(deck.Presentation, DocumentFormat.Ppt));

        EmbeddedFont font = loaded.Fonts.EmbeddedFonts.Single(static font => font.Typeface == Unused);
        Assert.AreEqual(((byte?)2, (byte?)0x31), (font.Charset, font.PitchFamily));
        Assert.HasCount(2, loaded.Fonts.EmbeddedFonts);
    }

    private static FitTestDeck CreateDeck(string family)
    {
        var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(family), FontEmbeddingScope.AllCharacters);
        return deck;
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, IDiagnosticsSink? sink = null, OdpSaveOptions? odp = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions
        {
            Layout = RenderingLayoutServices.Default,
            Ppt = new PptSaveOptions { EmbedFonts = true },
            Odp = odp ?? new OdpSaveOptions { EmbedFonts = true },
            Diagnostics = new DiagnosticsOptions { Sink = sink ?? DiagnosticsSinks.Null },
        });
        return stream.ToArray();
    }

    private static string Read(byte[] file, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(zip.GetEntry(part)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
