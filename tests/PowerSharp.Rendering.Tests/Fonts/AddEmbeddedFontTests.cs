// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Adding fonts to a presentation (T12.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-393")]
public sealed class AddEmbeddedFontTests
{
    private const string Family = "Added";

    [TestMethod]
    public void InstalledTypeface_HasEveryStyleThatExists()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("hello"), Family);
        using FontProvider provider = EmbeddingTestFont.CreateProvider(EmbeddingTestFont.Create(Family), EmbeddingTestFont.Create(Family, bold: true));

        EmbeddedFont font = deck.Presentation.Fonts.AddEmbeddedFont(Family, FontEmbeddingScope.UsedCharacters, provider, null);

        Assert.IsNotNull(font.Regular);
        Assert.IsNotNull(font.Bold);
        Assert.IsNull(font.Italic);
        Assert.IsNull(font.BoldItalic);
        Assert.AreEqual((EmbeddedFontFormat.Eot, true), (font.Format, font.IsSubset));
        Assert.IsTrue(deck.Presentation.Fonts.EmbedTrueTypeFonts);
        Assert.AreEqual(FontEmbeddingScope.UsedCharacters, deck.Presentation.Fonts.EmbedScope);
        Assert.AreSame(font, deck.Presentation.Fonts.EmbeddedFonts.Single());
    }

    [TestMethod]
    [DataRow("sfnt")]
    [DataRow("woff")]
    [DataRow("woff2")]
    public void FontData_IsAddedStyleByStyle(string format)
    {
        using var deck = new FitTestDeck();
        PresentationFonts fonts = deck.Presentation.Fonts;

        _ = fonts.AddEmbeddedFont(Pack(EmbeddingTestFont.Create(Family), format), FontEmbeddingScope.AllCharacters);
        EmbeddedFont both = fonts.AddEmbeddedFont(Pack(EmbeddingTestFont.Create(Family, bold: true), format), FontEmbeddingScope.AllCharacters);

        Assert.HasCount(1, fonts.EmbeddedFonts);
        Assert.IsNotNull(both.Regular);
        Assert.IsNotNull(both.Bold);
        Assert.IsFalse(both.IsSubset);
        Assert.AreEqual(FontEmbeddingScope.AllCharacters, fonts.EmbedScope);
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    [DataRow((ushort)0x0002)]
    [DataRow((ushort)0x0200)]
    public void FontThatForbidsEmbedding_IsRejected(ushort fsType)
    {
        using var deck = new FitTestDeck();
        long version = deck.Presentation.Version;
        var sink = new RecordingDiagnosticsSink();

        FeatureNotSupportedException e = Assert.ThrowsExactly<FeatureNotSupportedException>(() => deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, fsType: fsType), FontEmbeddingScope.AllCharacters, 0, sink));

        Assert.AreEqual("PS1205", e.Code.ToString());
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1205"));
        Assert.IsEmpty(deck.Presentation.Fonts.EmbeddedFonts);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void FontThatForbidsSubsets_IsEmbeddedWhole()
    {
        using var deck = new FitTestDeck();

        Assert.IsFalse(deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, fsType: 0x0108), FontEmbeddingScope.UsedCharacters).IsSubset);
    }

    /// <summary>
    /// A subset has what shaping puts in the place of the characters: the halves of the vowel signs of Tamil (0BCA), Malayalam, Sinhala and Khmer, which stand on both sides of a consonant, those of
    /// SARA AM, and the letter that a mark becomes a part of. Without the halves both were drawn before the consonant.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-394")]
    [DataRow("\u0B95\u0BCA", new[] { 0x20, 0x0B95, 0x0BBE, 0x0BC6, 0x0BCA })]
    [DataRow("\u0D9A\u0DDD", new[] { 0x20, 0x0D9A, 0x0DCA, 0x0DCF, 0x0DD9, 0x0DDA, 0x0DDC, 0x0DDD })]
    [DataRow("\u1780\u17BE", new[] { 0x20, 0x1780, 0x17BE, 0x17C1 })]
    [DataRow("\u0E19\u0E33", new[] { 0x20, 0x0E19, 0x0E32, 0x0E33, 0x0E4D })]
    [DataRow("e\u0301", new[] { 0x20, 0x65, 0xE9, 0x301 })]
    [DataRow("(a", new[] { 0x20, 0x28, 0x29, 0x61 })]
    public void Subset_HasTheCharactersOfShaping(string text, int[] expected)
    {
        var used = new Dictionary<string, SortedSet<int>> { [Family] = [.. text.EnumerateRunes().Select(static rune => rune.Value)] };

        CollectionAssert.AreEqual(expected, EmbeddedFontEncoder.GetCharacters(used, Family).ToArray());
    }

    /// <summary>A subset has no color tables, so a font with colors stays whole.</summary>
    [TestMethod]
    [Requirement("FR-LYT-394")]
    [TestCategory(TestCategories.Integration)]
    [DataRow("bungee-color-regular.ttf")]
    [DataRow("noto-handwriting-sbix.ttf")]
    public void ColorFont_IsEmbeddedWhole(string file)
    {
        byte[] font = Corpus.Default.Get("public-web/" + file).ReadAllBytes();
        using var deck = new FitTestDeck();

        EmbeddedFont added = deck.Presentation.Fonts.AddEmbeddedFont(font, FontEmbeddingScope.UsedCharacters);

        Assert.IsFalse(added.IsSubset);
        Assert.AreNotEqual(ColorGlyphFormats.None, DocumentFontLoader.Load(deck.Presentation).Single().Face!.ColorFormats);
    }

    [TestMethod]
    public void WrongInput_ChangesNothing()
    {
        using var deck = new FitTestDeck();
        long version = deck.Presentation.Version;
        byte[] font = EmbeddingTestFont.Create(Family);

        Assert.AreEqual("PS1201", Assert.ThrowsExactly<CorruptDocumentException>(() => deck.Presentation.Fonts.AddEmbeddedFont(new byte[] { 1, 2, 3 }, FontEmbeddingScope.AllCharacters)).Code.ToString());
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Presentation.Fonts.AddEmbeddedFont("No Such Font", FontEmbeddingScope.AllCharacters, deck.Fonts, null));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Presentation.Fonts.AddEmbeddedFont(font, (FontEmbeddingScope)7));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-399")]
    public void Permissions_AreReadFromTheBytes()
    {
        Assert.IsTrue(EmbeddingPermissionsReader.TryRead(EmbeddingTestFont.Create(Family, fsType: 0x0108), out FontEmbeddingPermissions? permissions));
        Assert.AreEqual(FontEmbeddingPermissions.Editable | FontEmbeddingPermissions.NoSubsetting, permissions);
        Assert.IsFalse(EmbeddingPermissionsReader.TryRead(new byte[] { 1, 2, 3 }, out _));
    }

    private static byte[] Pack(byte[] font, string format)
    {
        return format switch { "woff" => WoffCodec.Encode(font), "woff2" => Woff2Codec.Encode(font), _ => font };
    }
}
