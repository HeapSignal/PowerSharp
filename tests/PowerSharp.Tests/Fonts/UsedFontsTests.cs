// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Fonts;

/// <summary>The used fonts of a presentation (T12.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-390")]
public sealed class UsedFontsTests
{
    private static UsedFont? Find(Presentation presentation, string typeface, FontSlot slot)
    {
        return presentation.Fonts.GetUsedFonts().SingleOrDefault(font => font.Typeface == typeface && font.Slot == slot);
    }

    [TestMethod]
    public void ThemeReferences_AreResolvedToTheThemeTypeface()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        RefFixtures.TextShape shape = RefFixtures.AddTextShape(slide);
        Run run = shape.EnsureTextBody().Paragraphs[0].AppendRun("abc");
        run.Properties.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        string major = slide.GetEffectiveTheme().Fonts.Major.Latin.Typeface;

        UsedFont? used = Find(presentation, major, FontSlot.Latin);

        Assert.IsNotNull(used);
        Assert.IsGreaterThanOrEqualTo(3, used.CharacterCount);
        Assert.Contains(ElementRef.Of(slide).Append(RefStep.Shape(shape.Id)), used.Refs);
        Assert.IsFalse(presentation.Fonts.GetUsedFonts().Any(font => font.Typeface.StartsWith('+')));
    }

    // Section 6.4.3: PowerPoint writes lang="en-US" altLang="ja-JP" for text typed with a Japanese keyboard, and Arabic or Thai text has no East Asian language.
    [TestMethod]
    [Requirement("FR-LYT-061")]
    [Requirement("FR-LYT-062")]
    [DataRow("\u65E5\u672C", "en-US", "ja-JP", "Jpan", FontSlot.EastAsian)]
    [DataRow("\u65E5\u672C", "zh-Hant-SG", null, "Hant", FontSlot.EastAsian)]
    [DataRow("\u3042\u3044", "en-US", null, "Jpan", FontSlot.EastAsian)]
    [DataRow("\uD55C\uAD6D", "en-US", null, "Hang", FontSlot.EastAsian)]
    [DataRow("\u0645\u0631", "ar-SA", null, "Arab", FontSlot.ComplexScript)]
    [DataRow("\u0645\u0631", "ug-CN", null, "Uigh", FontSlot.ComplexScript)]
    [DataRow("\u0E2A\u0E27", "th-TH", null, "Thai", FontSlot.ComplexScript)]
    [DataRow("Vi", "vi-VN", null, "Viet", FontSlot.Latin)]
    [DataRow("\u10D0\u10D1", "ka-GE", null, "Geor", FontSlot.Latin)]
    public void TextInAScriptThatTheThemeHasAFontFor_CountsForThatFont(string text, string language, string? alternateLanguage, string script, FontSlot slot)
    {
        using var presentation = Presentation.Create();
        ThemeFontList minor = presentation.Masters[0].Theme.Fonts.Minor;
        minor.EastAsian = ThemeFont.Empty;
        minor.ComplexScript = ThemeFont.Empty;
        minor.SetScriptFont(script, "Contoso Script");
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Run run = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0].AppendRun(text);
        run.Properties.Language = language;
        run.Properties.AlternateLanguage = alternateLanguage;

        Assert.AreEqual(2, Find(presentation, "Contoso Script", slot)?.CharacterCount);
        Assert.Contains((int)text[0], presentation.Fonts.GetUsedCharacters()["Contoso Script"]);
    }

    [TestMethod]
    public void EastAsianRuns_CountInTheEastAsianSlot()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Run run = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0].AppendRun("ab\u65E5\u672C\u8A9E");
        run.Properties.Latin = new TextFont("Contoso Sans");
        run.Properties.EastAsian = new TextFont("Contoso Mincho");

        Assert.AreEqual(2, Find(presentation, "Contoso Sans", FontSlot.Latin)!.CharacterCount);
        Assert.AreEqual(3, Find(presentation, "Contoso Mincho", FontSlot.EastAsian)!.CharacterCount);
        Assert.IsNull(Find(presentation, "Contoso Mincho", FontSlot.Latin));
    }

    [TestMethod]
    public void ABulletInASymbolFont_IsCountedForThatFont()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        _ = paragraph.AppendRun("item");
        paragraph.Properties.Bullet = new Bullet.Character("\u00A7");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings", charset: 2));

        UsedFont? used = Find(presentation, "Wingdings", FontSlot.Symbol);

        Assert.IsNotNull(used);
        Assert.AreEqual(1, used.CharacterCount);
    }

    [TestMethod]
    public void ABulletOfAParagraphWithoutText_IsListedButNotCounted()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.Character("*");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Contoso Dingbats"));

        Assert.AreEqual(0, Find(presentation, "Contoso Dingbats", FontSlot.Latin)!.CharacterCount);
    }

    [TestMethod]
    public void UnusedThemeFonts_AreListedWithoutCharacters()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        // The East Asian and complex-script theme fonts format no text of the template.
        master.Theme.Fonts.Major.ComplexScript = new ThemeFont("Contoso Unused");

        UsedFont? used = Find(presentation, "Contoso Unused", FontSlot.ComplexScript);

        Assert.IsNotNull(used);
        Assert.AreEqual(0, used.CharacterCount);
        Assert.Contains(ElementRef.Of(master), used.Refs);
    }
    [TestMethod]
    public void NamesThatDifferInCase_AreOneFont()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        paragraph.AppendRun("ab").Properties.Latin = new TextFont("Contoso Sans");
        paragraph.AppendRun("cd").Properties.Latin = new TextFont("CONTOSO SANS");

        Assert.AreEqual(4, Find(presentation, "Contoso Sans", FontSlot.Latin)!.CharacterCount);
    }

    // The fonts of a chart show its names, categories, titles and numbers, so an embedded subset needs their characters.
    [TestMethod]
    [Requirement("FR-LYT-394")]
    public void TheCharactersOfAChart_AreThoseOfItsFonts()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ChartShape frame = slide.Shapes.Shapes.AddChart(
            ChartVariant.ClusteredColumn, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(4), Length.FromInches(3)), new NewChartData(["\u00E9"], [new("\u00FC", [1])]));
        frame.Chart.TextFormat.DefaultRun.Latin = new TextFont("Contoso Chart");

        SortedSet<int> characters = presentation.Fonts.GetUsedCharacters()["Contoso Chart"];

        CollectionAssert.IsSubsetOf((int[])[0xE9, 0xFC, '0', '9', '%'], characters.ToArray());

        // Each typeface counts the two names once.
        UsedFont font = Find(presentation, "Contoso Chart", FontSlot.Latin)!;
        Assert.AreEqual(2, font.CharacterCount);
        Assert.AreEqual(ElementRef.Of(frame), font.Refs.Single());
    }

    [TestMethod]
    [Requirement("FR-LYT-390")]
    [Requirement("FR-LYT-394")]
    public void TheTextOfSmartArt_CountsForItsFonts()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        DiagramShape frame = slide.Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.Zero, Length.Zero, Length.FromInches(4), Length.FromInches(3)), options: new SmartArtCreateOptions { Nodes = [new("\u00E9a"), new("b")] });
        frame.Diagram.GetAllNodes()[0].Text.Paragraphs[0].Runs.First().Properties.Latin = new TextFont("Contoso Node");

        SortedSet<int> characters = presentation.Fonts.GetUsedCharacters()["Contoso Node"];

        CollectionAssert.AreEquivalent((int[])[0xE9, 'a', 0x2022], characters.ToArray());
        UsedFont font = Find(presentation, "Contoso Node", FontSlot.Latin)!;
        Assert.AreEqual(2, font.CharacterCount);
        Assert.AreEqual(ElementRef.Of(frame), font.Refs.Single());
    }
}
