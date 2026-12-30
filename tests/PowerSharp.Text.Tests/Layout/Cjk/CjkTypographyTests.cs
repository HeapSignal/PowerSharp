// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout.Cjk;

#pragma warning disable PSEXP002, PSEXP004 // The tests of the experimental options.

/// <summary>
/// The spacing of JLREQ, CLREQ and KLREQ (T12.27.03, FR-LYT-213). At 10 pt an East Asian character is 10 pt wide, and so is full-width punctuation: a mark of 5 pt and a
/// blank of 5 pt. A Western letter or digit is 5 pt wide. The expected places follow from that by hand; positions are left edges of clusters, so an opening bracket
/// whose blank is gone has its left edge 5 pt inside the character before it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-213")]
public sealed class CjkTypographyTests
{
    private const string Wide = "‐–〜～·／日本語文字組版中国한글ひらがなカナー々「」『』（）《》、。，．・：；！？　“”";
    private const string Narrow = "abcdefgABCDEFGW0123456789Жλ,.()-";
    private const double Tolerance = 1e-4;

    private static readonly byte[] s_latin = Font("Latin", null, (Narrow, 500), (" ", 250));
    private static readonly byte[] s_wide = Font("Wide", null, (Wide, 1000));
    private static readonly byte[] s_narrowMarks = Font("Wide", null, ("日本語文字", 1000), ("「」、。", 500));

    private static CjkTypography[] Modes => [CjkTypography.Jlreq, CjkTypography.Clreq, CjkTypography.Klreq];

    // ------------------------------------------------------------------ the default

    [TestMethod]
    public void TheDefault_KeepsEveryAdvance()
    {
        Assert.AreEqual(CjkTypography.PowerPointCompatible, TextLayoutOptions.Default.CjkTypography);
        TextLayout layout = Lay("「日本」、（ab）語", 200, CjkTypography.PowerPointCompatible);

        AssertLefts(layout, 0, [0, 10, 20, 30, 40, 50, 60, 65, 70, 80]);
    }

    // ------------------------------------------------------------------ the width of punctuation

    /// <summary>Each row is a text between two ideographs and where the characters after the first one start.</summary>
    [TestMethod]
    [DataRow("日、日", new double[] { 10, 20 }, DisplayName = "one mark keeps its blank")]
    [DataRow("日「日", new double[] { 10, 20 }, DisplayName = "one opening bracket keeps its blank")]
    [DataRow("日「『日", new double[] { 10, 15, 25 }, DisplayName = "two opening brackets are solid")]
    [DataRow("日』」日", new double[] { 10, 15, 25 }, DisplayName = "two closing brackets are solid")]
    [DataRow("日」。日", new double[] { 10, 15, 25 }, DisplayName = "a full stop after a closing bracket")]
    [DataRow("日。」日", new double[] { 10, 15, 25 }, DisplayName = "a closing bracket after a full stop")]
    [DataRow("日」「日", new double[] { 10, 15, 25 }, DisplayName = "half an em between a closing and an opening bracket")]
    [DataRow("日、「日", new double[] { 10, 15, 25 }, DisplayName = "half an em between a comma and an opening bracket")]
    [DataRow("日」・「日", new double[] { 10, 15, 20, 30 }, DisplayName = "a quarter of an em on both sides of a middle dot")]
    [DataRow("日・日", new double[] { 10, 20 }, DisplayName = "a middle dot between ideographs")]
    [DataRow("日』」、「『日", new double[] { 10, 15, 20, 25, 30, 40 }, DisplayName = "a group")]
    public void Punctuation_GivesItsBlankAwayBesideOtherPunctuation(string text, double[] lefts)
    {
        foreach (CjkTypography mode in Modes)
        {
            AssertLefts(Lay(text, 200, mode), 0, [0, .. lefts]);
        }
    }

    /// <summary>The marks at the end of a clause are on the left of their em in Simplified Chinese, in the middle in Japanese and in Traditional Chinese.</summary>
    [TestMethod]
    [DataRow(CjkTypography.Clreq, "zh-CN", 15.0)]
    [DataRow(CjkTypography.Clreq, "zh-Hant", 20.0)]
    [DataRow(CjkTypography.Clreq, "zh-TW", 20.0)]
    [DataRow(CjkTypography.Jlreq, "ja-JP", 20.0)]
    public void QuestionMarkBeforeABracket_FollowsTheLanguage(CjkTypography mode, string language, double left)
    {
        AssertLefts(Lay("日？」", 200, mode, language), 0, [0, 10, left]);
    }

    [TestMethod]
    [DataRow("zh-CN", 15.0, 25.0)]
    [DataRow("zh-HK", 15.0, 20.0)]
    public void ChineseComma_BetweenBrackets_FollowsTheRegion(string language, double comma, double bracket)
    {
        // Behind the comma of Simplified Chinese the opening bracket keeps half an em, as behind the centered one: that has a quarter, and a quarter before it.
        double open = language == "zh-CN" ? 20 : bracket;
        AssertLefts(Lay("日」，「", 200, CjkTypography.Clreq, language), 0, [0, 10, comma, open]);
    }

    /// <summary>A mark of half an em has no blank to give, and what is blank in a proportional glyph is not known.</summary>
    [TestMethod]
    public void GlyphsThatAreNotOneEmWide_KeepTheirAdvance()
    {
        using FontProvider provider = Provider(s_latin, s_narrowMarks);
        TextLayout layout = Lay(provider, "日」「日", 200, CjkTypography.Jlreq, "ja-JP");

        AssertLefts(layout, 0, [0, 10, 15, 20]);
    }

    /// <summary>The blank that goes is that of the smaller character.</summary>
    [TestMethod]
    public void MarksOfTwoSizes_LoseTheSmallerBlank()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutRunStyle style = Style("Latin", "Wide", language: "ja-JP");
        LayoutParagraph source = Paragraph(null, ("日」", style with { SizePt = 20 }), ("「日", style));

        AssertLefts(Lay(provider, source, 200, CjkTypography.Jlreq), 0, [0, 20, 35, 45]);
    }

    // ------------------------------------------------------------------ the ends of lines

    /// <summary>The bracket itself stands at the edge, on the first line, on the following ones and after a line break.</summary>
    [TestMethod]
    public void OpeningBracket_AtTheStartOfALine_HasNoBlank()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutRunStyle style = Style("Latin", "Wide", language: "ja-JP");
        LayoutParagraph source = Paragraph(null, ("「日本", style), ("\v", style), ("「日本「日", style));

        TextLayout layout = Lay(provider, source, 30, CjkTypography.Jlreq);

        Assert.HasCount(3, layout.Lines);
        AssertLefts(layout, 0, [-5, 5, 15]);
        AssertLefts(layout, 1, [-5, 5, 15]);
        AssertLefts(layout, 2, [-5, 5]);
        Assert.AreEqual(0, layout.Lines[1].Bounds.Left, Tolerance);
        Assert.AreEqual(25, layout.Lines[1].Bounds.Width, Tolerance);
    }

    /// <summary>
    /// 25 pt hold two ideographs and the mark, but not the blank behind it. With the advances of PowerPoint the mark takes the ideograph before it along; the paragraph lets
    /// no mark hang into the margin, which would hide that.
    /// </summary>
    [TestMethod]
    [DataRow("日本、語")]
    [DataRow("日本」語")]
    [DataRow("日本。語")]
    public void MarkAtTheEndOfAFullLine_LosesItsBlank(string text)
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutParagraph source = Paragraph(new LayoutParagraphStyle { HangingPunctuation = false }, (text, Style("Latin", "Wide", language: "ja-JP")));
        TextLayout before = Lay(provider, source, 25, CjkTypography.PowerPointCompatible);
        Assert.AreEqual(1, before.Lines[0].Length);

        foreach (CjkTypography mode in Modes)
        {
            TextLayout layout = Lay(provider, source, 25, mode);

            Assert.HasCount(2, layout.Lines);
            Assert.AreEqual(3, layout.Lines[0].Length);
            Assert.AreEqual(25, layout.Lines[0].Bounds.Width, Tolerance);
            Assert.AreEqual(0, layout.Overflow.ExcessWidthPt);
        }
    }

    [TestMethod]
    public void MarkAtTheEndOfALineWithRoom_KeepsItsBlank()
    {
        TextLayout layout = Lay("日本、語", 30, CjkTypography.Jlreq);

        Assert.AreEqual(3, layout.Lines[0].Length);
        Assert.AreEqual(30, layout.Lines[0].Bounds.Width, Tolerance);
    }

    /// <summary>A justified line ends with the mark at its edge: 27 pt less the 25 pt of the text are shared by the two gaps.</summary>
    [TestMethod]
    public void JustifiedLine_EndsWithTheMark()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutParagraph source = Paragraph(new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify }, ("日本、語", Style("Latin", "Wide", language: "ja-JP")));

        TextLayout layout = Lay(provider, source, 27, CjkTypography.Jlreq);

        AssertLefts(layout, 0, [0, 11, 22]);
        Assert.AreEqual(27, layout.Lines[0].Bounds.Right, Tolerance);
    }

    [TestMethod]
    public void OptimalLines_HaveTheSameEnds()
    {
        TextLayout layout = Lay("日本、語文、", 25, CjkTypography.Jlreq, "ja-JP", LineBreakingMode.Optimal);

        Assert.HasCount(2, layout.Lines);
        Assert.AreEqual(3, layout.Lines[0].Length);
        Assert.AreEqual(25, layout.Lines[1].Bounds.Width, Tolerance);
    }

    /// <summary>
    /// Two ideographs fill the line. PowerPoint breaks before the mark; a mode that keeps it off the start of a line takes an ideograph to the next line.
    /// JLREQ 3.1.7 names the hyphens, CLREQ 6.1.1 the connector marks, interpuncts and solidi, KLREQ 7.1.2 the hyphens and middle dots.
    /// </summary>
    [TestMethod]
    [DataRow(CjkTypography.Jlreq, "ja-JP", "‐", 1)]
    [DataRow(CjkTypography.Jlreq, "ja-JP", "〜", 1)]
    [DataRow(CjkTypography.Jlreq, "ja-JP", "／", 2)]
    [DataRow(CjkTypography.Clreq, "zh-CN", "·", 1)]
    [DataRow(CjkTypography.Clreq, "zh-CN", "～", 1)]
    [DataRow(CjkTypography.Clreq, "zh-CN", "／", 1)]
    [DataRow(CjkTypography.Clreq, "zh-CN", "‐", 2)]
    [DataRow(CjkTypography.Klreq, "ko-KR", "·", 1)]
    [DataRow(CjkTypography.PowerPointCompatible, "zh-CN", "·", 2)]
    public void HyphensDotsAndSlashes_StartALineAsTheModeSays(CjkTypography mode, string language, string mark, int firstLine)
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutParagraph source = Paragraph(new LayoutParagraphStyle { HangingPunctuation = false }, ("日本" + mark, Style("Latin", "Wide", language: language)));

        TextLayout layout = Lay(provider, source, 20, mode);

        Assert.AreEqual(firstLine, layout.Lines[0].Length);
    }

    /// <summary>CLREQ 6.3.2: in vertical text colons and question marks keep their em, so the bracket behind one does not move onto it.</summary>
    [TestMethod]
    public void VerticalChineseMarks_KeepTheirEm()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        foreach (string mark in (string[])["：", "？"])
        {
            var input = new TextLayoutInput
            {
                TextRectangle = new SizeF(200, 200),
                Box = NoInsets with { VerticalType = LayoutVerticalType.EastAsianVertical },
                Paragraphs = [Paragraph(null, ("日" + mark + "」", Style("Latin", "Wide", language: "zh-CN")))],
            };

            TextLayout plain = TextLayoutEngine.Layout(input, provider, TextLayoutOptions.Default);
            TextLayout chinese = TextLayoutEngine.Layout(input, provider, new TextLayoutOptions { CjkTypography = CjkTypography.Clreq });

            Assert.AreSequenceEqual(plain.GetClusterBoxes(0), chinese.GetClusterBoxes(0));
        }
    }

    // ------------------------------------------------------------------ between scripts

    [TestMethod]
    [DataRow("日ab本", new double[] { 0, 12.5, 17.5, 25 })]
    [DataRow("が12ナ", new double[] { 0, 12.5, 17.5, 25 })]
    [DataRow("日Ж本", new double[] { 0, 12.5, 20 })]
    [DataRow("日 a", new double[] { 0, 10, 12.5 })]
    [DataRow("日、a", new double[] { 0, 10, 20 })]
    [DataRow("日(a", new double[] { 0, 10, 15 })]
    public void AQuarterOfAnEm_StandsBetweenEastAsianAndWesternLetters(string text, double[] lefts)
    {
        foreach (CjkTypography mode in Modes)
        {
            AssertLefts(Lay(text, 200, mode), 0, lefts);
        }
    }

    [TestMethod]
    public void Hangul_IsAnEastAsianLetterInKoreanOnly()
    {
        AssertLefts(Lay("한W3", 200, CjkTypography.Klreq, "ko-KR"), 0, [0, 12.5, 17.5]);
        AssertLefts(Lay("한W3", 200, CjkTypography.Jlreq, "ko-KR"), 0, [0, 10, 15]);
    }

    /// <summary>KLREQ 5.2: no space between a Latin word and its particle; ideographs behind a Western letter keep their space.</summary>
    [TestMethod]
    public void HangulBehindAWesternLetterOrDigit_StaysBesideIt()
    {
        AssertLefts(Lay("W3한", 200, CjkTypography.Klreq, "ko-KR"), 0, [0, 5, 10]);
        AssertLefts(Lay("a中", 200, CjkTypography.Klreq, "ko-KR"), 0, [0, 7.5]);
    }

    /// <summary>CLREQ 6.3.2: the question mark of Traditional Chinese keeps its em at the end of a full line; the one of Japanese text has nothing to give either.</summary>
    [TestMethod]
    [DataRow(CjkTypography.Clreq, "zh-TW")]
    [DataRow(CjkTypography.Jlreq, "ja-JP")]
    public void MarkThatKeepsItsEm_DoesNotNarrowAtTheEndOfALine(CjkTypography mode, string language)
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutParagraph source = Paragraph(new LayoutParagraphStyle { HangingPunctuation = false }, ("日本？語", Style("Latin", "Wide", language: language)));

        TextLayout layout = Lay(provider, source, 28, mode);

        Assert.AreEqual(1, layout.Lines[0].Length);
    }

    /// <summary>The space is only within a line: 20 pt hold an ideograph and two letters only without it, and a line that ends there has no space at its end.</summary>
    [TestMethod]
    public void AtTheEndOfALine_ThereIsNoSpaceBetweenScripts()
    {
        TextLayout layout = Lay("日ab本", 24, CjkTypography.Jlreq);

        Assert.HasCount(2, layout.Lines);
        AssertLefts(layout, 0, [0, 12.5, 17.5]);
        Assert.AreEqual(22.5, layout.Lines[0].Bounds.Width, Tolerance);
        AssertLefts(layout, 1, [0]);

        Assert.AreEqual(1, Lay("日ab本", 20, CjkTypography.Jlreq).Lines[0].Length);
    }

    /// <summary>The space is part of the em of the East Asian character and follows the font scale of the autofit.</summary>
    [TestMethod]
    public void TheSpace_FollowsTheSize()
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        LayoutRunStyle style = Style("Latin", "Wide", language: "ja-JP");

        AssertLefts(Lay(provider, Paragraph(null, ("日", style with { SizePt = 20 }), ("a", style)), 200, CjkTypography.Jlreq), 0, [0, 25]);
    }

    // ------------------------------------------------------------------ the rest of the layout

    [TestMethod]
    public void WesternText_IsTheSameToTheLastBit()
    {
        foreach (CjkTypography mode in Modes)
        {
            TextLayout expected = Lay("abc (12), def. A-B", 33, CjkTypography.PowerPointCompatible);
            TextLayout actual = Lay("abc (12), def. A-B", 33, mode);

            Assert.AreSequenceEqual(expected.Lines, actual.Lines);
            for (int i = 0; i < expected.Lines.Count; i++)
            {
                Assert.AreSequenceEqual(expected.GetClusterBoxes(i), actual.GetClusterBoxes(i));
            }
        }
    }

    /// <summary>The last line is cut where it could break, which is not before the closing bracket: 5 pt of the bracket at its start, 10 pt of 日 and 5 pt of the ellipsis.</summary>
    [TestMethod]
    public void Ellipsis_StandsBehindTheAdjustedText()
    {
        using FontProvider provider = Provider(Font("Latin", null, (Narrow + "\u2026", 500)), Font("Wide", null, (Wide, 1000), ("\u2026", 500)));
        LayoutParagraph source = Paragraph(null, ("「日本」「日本」", Style("Latin", "Wide", language: "ja-JP")));
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(31, 14),
            Box = NoInsets with { VerticalOverflow = LayoutVerticalOverflow.Ellipsis },
            Paragraphs = [source],
        };

        TextLayout layout = TextLayoutEngine.Layout(input, provider, new TextLayoutOptions { CjkTypography = CjkTypography.Jlreq });

        Assert.HasCount(1, layout.Lines);
        Assert.AreEqual(20, layout.Lines[0].Bounds.Width, Tolerance);
        AssertLefts(layout, 0, [-5, 5]);
    }

    private static void AssertLefts(TextLayout layout, int line, double[] expected)
    {
        double[] actual = [.. layout.GetClusterBoxes(line).Select(static box => (double)box.Left)];
        Assert.HasCount(expected.Length, actual, string.Join(' ', actual));
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], Tolerance, $"cluster {i} of {string.Join(' ', actual)}");
        }
    }

    private static TextLayout Lay(string text, float width, CjkTypography mode, string language = "ja-JP", LineBreakingMode breaking = LineBreakingMode.Greedy)
    {
        using FontProvider provider = Provider(s_latin, s_wide);
        return Lay(provider, text, width, mode, language, breaking);
    }

    private static TextLayout Lay(FontProvider provider, string text, float width, CjkTypography mode, string language, LineBreakingMode breaking = LineBreakingMode.Greedy)
    {
        return Lay(provider, Paragraph(null, (text, Style("Latin", "Wide", language: language))), width, mode, breaking);
    }

    private static TextLayout Lay(FontProvider provider, LayoutParagraph source, float width, CjkTypography mode, LineBreakingMode breaking = LineBreakingMode.Greedy)
    {
        var input = new TextLayoutInput { TextRectangle = new SizeF(width, 400), Box = NoInsets, Paragraphs = [source] };
        return TextLayoutEngine.Layout(input, provider, new TextLayoutOptions { CjkTypography = mode, LineBreaking = breaking });
    }
}
