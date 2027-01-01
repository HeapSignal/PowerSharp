// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Themes;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Text;

/// <summary>
/// The scripts of every shaper, variable fonts and color fonts (T12.23.04). The deck embeds the open fonts that it uses, so that PowerPoint and PowerSharp draw with the same ones on every
/// computer. PowerPoint draws no embedded fonts with CFF outlines, and the Noto fonts for Han, Kana and Hangul have them; these scripts have a deck of their own in NanumGothic, whose outlines are TrueType
/// and whose rights let a document embed it. The color fonts have a deck of their own, because
/// PowerPoint for macOS replaces an embedded font with <c>COLR</c> colors by another one and writes no PDF of a deck that embeds one with <c>sbix</c> or <c>SVG</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-LYT-008")]
public sealed class FontVisualTests
{
    internal static readonly VisualFixture Fixture = new("fonts-and-scripts", "Text", CreateDeck, 0.95);

    internal static readonly VisualFixture Colors = new("color-fonts", "Text", CreateColorDeck, 0.95);

    internal static readonly VisualFixture EastAsian = new("east-asian-scripts", "Text", CreateEastAsianDeck, 0.95) { HasExpectedPictures = false };

    // Each has what its shaper does: joined letters, marks, reordered vowels, conjuncts, subscripts and stacks.
    private static readonly (string File, string Family, string Language, string Text)[] s_scripts =
    [
        ("noto-sans-arabic-regular.ttf", "Noto Sans Arabic", "ar-SA", "السَّلام عليكم"),
        ("noto-sans-hebrew-regular.ttf", "Noto Sans Hebrew", "he-IL", "שָׁלוֹם עולם"),
        ("noto-sans-syriac-regular.ttf", "Noto Sans Syriac", "syr-SY", "ܫܠܵܡܵܐ ܥܲܠܡܵܐ"),
        ("noto-sans-nko-regular.ttf", "Noto Sans NKo", "nqo-GN", "ߒߞߏ ߛߓߍߛߎ߲"),
        ("noto-sans-devanagari-regular.ttf", "Noto Sans Devanagari", "hi-IN", "हिन्दी क्षत्रिय वर्षा"),
        ("noto-sans-bengali-regular.ttf", "Noto Sans Bengali", "bn-BD", "বাংলা শিক্ষা কর্ম"),
        ("noto-sans-gurmukhi-regular.ttf", "Noto Sans Gurmukhi", "pa-IN", "ਪੰਜਾਬੀ ਕਿਤਾਬ ਸ੍ਰੀ"),
        ("noto-sans-gujarati-regular.ttf", "Noto Sans Gujarati", "gu-IN", "ગુજરાતી શિક્ષણ વર્ષ"),
        ("noto-sans-oriya-regular.ttf", "Noto Sans Oriya", "or-IN", "ଓଡ଼ିଆ ଶିକ୍ଷା କର୍ମ"),
        ("noto-sans-tamil-regular.ttf", "Noto Sans Tamil", "ta-IN", "தமிழ் கொடு ஸ்ரீ"),
        ("noto-sans-telugu-regular.ttf", "Noto Sans Telugu", "te-IN", "తెలుగు శిక్షణ స్త్రీ"),
        ("noto-sans-kannada-regular.ttf", "Noto Sans Kannada", "kn-IN", "ಕನ್ನಡ ಶಿಕ್ಷಣ ಕರ್ಮ"),
        ("noto-sans-malayalam-regular.ttf", "Noto Sans Malayalam", "ml-IN", "മലയാളം ശിക്ഷ കൊടി"),
        ("noto-sans-sinhala-regular.ttf", "Noto Sans Sinhala", "si-LK", "සිංහල ශ්‍රී කෝපි"),
        ("noto-sans-thai-regular.ttf", "Noto Sans Thai", "th-TH", "ภาษาไทย น้ำที่นี่"),
        ("noto-sans-lao-regular.ttf", "Noto Sans Lao", "lo-LA", "ພາສາລາວ ນ້ຳ"),
        ("noto-sans-myanmar-regular.ttf", "Noto Sans Myanmar", "my-MM", "မြန်မာဘာသာ ကြွေ"),
        ("noto-serif-tibetan-regular.ttf", "Noto Serif Tibetan", "bo-CN", "བོད་སྐད་བརྒྱུད"),
        ("noto-sans-mongolian-regular.ttf", "Noto Sans Mongolian", "mn-Mong-CN", "ᠮᠣᠩᠭᠣᠯ ᠪᠢᠴᠢᠭ"),
        ("noto-sans-javanese-regular.ttf", "Noto Sans Javanese", "jv-ID", "ꦧꦱꦗꦮ ꦏꦿꦩ"),
        ("noto-sans-regular.ttf", "Noto Sans", "en-US", "Áé fi – Ω ά – Ж ё"),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1, DisplayName = "scripts")]
    [DataRow(2, DisplayName = "variable fonts")]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    public void ColorFonts_LookAsExpected()
    {
        Colors.AssertExpected(1);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Pages_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ColorFonts_LookAsInPowerPoint()
    {
        Colors.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EastAsianScripts_LookAsInPowerPoint()
    {
        if (ReadEastAsianFont() is null)
        {
            Assert.Inconclusive("NanumGothic is neither in the corpus cache nor installed.");
        }

        EastAsian.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        Presentation deck = Create();
        Scripts(AddSlide(deck));
        Variable(AddSlide(deck));
        Embed(deck, s_scripts.Select(static script => script.File).Append("noto-sans-khmer-variable.ttf"));
        return deck;
    }

    private static Presentation CreateColorDeck()
    {
        Presentation deck = Create();
        Color(AddSlide(deck));
        Embed(deck, ["noto-sans-regular.ttf", "bungee-color-regular.ttf", "noto-handwriting-sbix.ttf", "noto-handwriting-picosvgz.ttf"]);
        return deck;
    }

    // The file of the corpus, or that of the computer.
    private static byte[]? ReadEastAsianFont()
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "NanumGothic-Regular.ttf");
        return Corpus.Default.Files.FirstOrDefault(static file => file.Id == "public-web/nanum-gothic-regular.ttf" && file.IsCached)?.ReadAllBytes() ?? (File.Exists(installed) ? File.ReadAllBytes(installed) : null);
    }

    private static Presentation CreateEastAsianDeck()
    {
        (string Label, string Language, string Text)[] scripts =
        [
            ("Hangul", "ko-KR", "한글 세종대왕 훈민정음 밝혀 읽다"),
            ("Hangul, from single letters", "ko-KR", "한글 세종대왕".Normalize(System.Text.NormalizationForm.FormD)),
            ("Han", "ja-JP", "漢字 大韓民國 東京 學校 國語"),
            ("Hiragana", "ja-JP", "ひらがな きょうは がっこうへ"),
            ("Katakana", "ja-JP", "カタカナ ヴァイオリン パーティー"),
            ("Kana with a mark of its own", "ja-JP", "がぎぐ パピプ".Normalize(System.Text.NormalizationForm.FormD)),
            ("Together", "ja-JP", "「漢字、かな。」（カナ・한글）ABC 123"),
        ];
        Presentation deck = Create();
        Slide lines = AddSlide(deck);
        for (int i = 0; i < scripts.Length; i++)
        {
            (string label, string language, string text) = scripts[i];
            AddLabel(lines, 20, 14 + (i * 74), 440, label);
            SetFont(AddText(lines, label, 20, 30 + (i * 74), 900, 54, text, 28), "NanumGothic", language);
        }

        Embed(deck, ["noto-sans-regular.ttf"]);
        _ = deck.Fonts.AddEmbeddedFont(ReadEastAsianFont()!, FontEmbeddingScope.UsedCharacters);
        return deck;
    }

    private static Presentation Create()
    {
        var deck = Presentation.Create();
        deck.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont("Noto Sans");
        return deck;
    }

    // Comes after the slides, because only the characters that are used are embedded.
    private static void Embed(Presentation deck, IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            _ = deck.Fonts.AddEmbeddedFont(Corpus.Default.Get("public-web/" + file).ReadAllBytes(), FontEmbeddingScope.UsedCharacters);
        }
    }

    private static void Scripts(Slide slide)
    {
        for (int i = 0; i < s_scripts.Length; i++)
        {
            (_, string family, string language, string text) = s_scripts[i];
            double x = 20 + (i % 3 * 310);
            double y = 14 + (i / 3 * 75);
            AddLabel(slide, x, y, 290, family);
            SetFont(AddText(slide, family, x, y + 16, 300, 54, text, 24), family, language);
        }
    }

    private static void Variable(Slide slide)
    {
        const string Khmer = "ភាសាខ្មែរ ស្ត្រី ក្រុម";
        double[] sizes = [18, 32, 54];
        for (int i = 0; i < sizes.Length; i++)
        {
            AddLabel(slide, 20, 14 + (i * 160), 400, $"Noto Sans Khmer, the default of its axes, {sizes[i]} pt");
            SetFont(AddText(slide, "variable", 20, 30 + (i * 160), 900, 130, Khmer, sizes[i]), "Noto Sans Khmer", "km-KH");
        }
    }

    private static void Color(Slide slide)
    {
        // Windows knows a font by the family name of name ID 1, which is another one than the typographic name "Bungee Color".
        (string Label, string Family, string Text)[] fonts =
        [
            ("Bungee Color", "Bungee Color Regular", "COLOR 123"),
            ("noto_handwriting-sbix", "noto_handwriting-sbix", "\u270D\u270D"),
            ("noto_handwriting-picosvgz", "noto_handwriting-picosvgz", "\u270D\u270D"),
        ];
        for (int i = 0; i < fonts.Length; i++)
        {
            AddLabel(slide, 20, 14 + (i * 160), 440, fonts[i].Label);
            SetFont(AddText(slide, "color", 20, 30 + (i * 160), 440, 130, fonts[i].Text, 54), fonts[i].Family, "en-US");
        }
    }

    private static void SetFont(VectorShape shape, string family, string language)
    {
        var font = new TextFont(family);
        foreach (Run run in shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Latin = run.Properties.EastAsian = run.Properties.ComplexScript = run.Properties.Symbol = font;
            run.Properties.Language = language;
        }
    }
}
