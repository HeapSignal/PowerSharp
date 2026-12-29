// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Import.Pdf;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Import;

/// <summary>How much of the text of a PDF file is rebuilt (T31.29.04): the scorer with texts that are written here, and the gates of TR-IMP-008 on the corpus.</summary>
[TestClass]
[Requirement("TR-IMP-008")]
public sealed class TextAccuracyTests
{
    private const double MostCharacterErrors = 0.005;
    private const double LeastParagraphF1 = 0.90;
    private const double LeastRightPages = 0.95;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("", "", 0)]
    [DataRow("abc", "", 3)]
    [DataRow("", "abc", 3)]
    [DataRow("kitten", "sitting", 3)]
    [DataRow("the river", "the river", 0)]
    [DataRow("ab", "ba", 2)]
    public void Distance_CountsTheEdits(string a, string b, int edits)
    {
        Assert.AreEqual(edits, TextAccuracyScorer.Distance(a, b));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void EqualText_IsPerfect_WhateverItsSpaces()
    {
        TextAccuracy score = TextAccuracyScorer.Score(["One  two", "Three"], [" One\ntwo ", "Three", "  "]);

        Assert.AreEqual((0.0, 1.0, true), (score.CharacterErrorRate, score.ParagraphF1, score.IsOrderRight));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Mistake_CostsItsCharactersAndItsParagraph()
    {
        TextAccuracy score = TextAccuracyScorer.Score(["abcdefghij", "klmnopqrst"], ["abcdeXghij", "klmnopqrst"]);

        Assert.AreEqual((21, 1, 1), (score.Characters, score.Errors, score.RightParagraphs));
        Assert.AreEqual(1.0 / 21, score.CharacterErrorRate, 1e-9);
        Assert.AreEqual(0.5, score.ParagraphF1, 1e-9);
        Assert.IsTrue(score.IsOrderRight);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ParagraphInTwoParts_CostsTheParagraphOnly()
    {
        TextAccuracy cut = TextAccuracyScorer.Score(["The first half and the second"], ["The first half", "and the second"]);
        TextAccuracy joined = TextAccuracyScorer.Score(["The first half", "and the second"], ["The first half and the second"]);

        Assert.AreEqual((0, 0, 1, 2, true), (cut.Errors, cut.RightParagraphs, cut.Paragraphs, cut.FoundParagraphs, cut.IsOrderRight));
        Assert.AreEqual((0, 0, 2, 1, true), (joined.Errors, joined.RightParagraphs, joined.Paragraphs, joined.FoundParagraphs, joined.IsOrderRight));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void LostAndInventedText_CostItsCharacters()
    {
        TextAccuracy lost = TextAccuracyScorer.Score(["first part", "second bit"], ["first part"]);
        TextAccuracy invented = TextAccuracyScorer.Score(["first part"], ["first part", "XYZXYZ"]);

        Assert.AreEqual((21, 11), (lost.Characters, lost.Errors));
        Assert.AreEqual((10, 7), (invented.Characters, invented.Errors));
        Assert.IsTrue(invented.IsOrderRight);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void WrongOrder_IsAFaultOfTheOrderOnly()
    {
        TextAccuracy score = TextAccuracyScorer.Score(["first part", "second bit", "third one"], ["second bit", "first part", "third one"]);

        Assert.AreEqual((0, 1.0, false), (score.Errors, score.ParagraphF1, score.IsOrderRight));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void SameTextTwice_KeepsItsOrder()
    {
        Assert.IsTrue(TextAccuracyScorer.Score(["again", "other", "again"], ["again", "other", "again"]).IsOrderRight);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("1. Walk the river", "Walk the river")]
    [DataRow("12) Walk", "Walk")]
    [DataRow("\u2022 Walk", "Walk")]
    [DataRow("A gate", "A gate")]
    [DataRow("2019. A year", "2019. A year")]
    [DataRow("240 shrubs", "240 shrubs")]
    [DataRow("Word", "Word")]
    public void WithoutLabel_RemovesOnlyLabels(string text, string rest)
    {
        Assert.AreEqual(rest, TextAccuracyScorer.WithoutLabel(text));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Sum_AddsTheCounts()
    {
        var sum = TextAccuracy.Sum([new TextAccuracy(100, 1, 2, 2, 2, true), new TextAccuracy(300, 1, 2, 4, 1, false)]);

        Assert.AreEqual(0.005, sum.CharacterErrorRate, 1e-9);
        Assert.AreEqual(0.6, sum.ParagraphF1, 1e-9);
        Assert.IsFalse(sum.IsOrderRight);
    }

    /// <summary>The gates count the pages with text of all files; the order counts the pages with several columns.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Corpus_IsWithinTheGates()
    {
        List<(string Category, string Page, TextAccuracy Score)> pages = [];
        List<string> faults = [];
        foreach (CorpusPdf file in PdfImportCorpus.Files.Where(static file => !file.HasNoText))
        {
            using var presentation = Presentation.Create();
            PdfImportResult result = file.Import(presentation, new PdfReadOptions { Mode = PdfImportMode.Editable });
            Assert.HasCount(file.Pages.Count, result.Slides, file.Name);
            for (int i = 0; i < file.Pages.Count; i++)
            {
                string[] truth = [.. file.Pages[i].Paragraphs.Select(TextAccuracyScorer.WithoutLabel)];
                string[] found = [.. SlideTextParts.Paragraphs(result.Slides[i], FieldContext.For(result.Slides[i], new TestClock())).Select(TextAccuracyScorer.Normalize)];
                TextAccuracy score = TextAccuracyScorer.Score(truth, found);
                faults.AddRange(truth.Except(found).Select(text => $"{file.Name} {i + 1} lost: {text}"));
                faults.AddRange(found.Except(truth).Select(text => $"{file.Name} {i + 1} has: {text}"));
                pages.Add((file.Category, string.Create(CultureInfo.InvariantCulture, $"{file.Name} {i + 1}"), score));
            }
        }

        foreach ((_, string page, TextAccuracy score) in pages)
        {
            TestContext.WriteLine($"{page}: {score}");
        }

        TestContext.WriteLine(string.Join('\n', faults));

        foreach (IGrouping<string, TextAccuracy> category in pages.GroupBy(static page => page.Category, static page => page.Score))
        {
            TestContext.WriteLine($"{category.Key}: {TextAccuracy.Sum(category)}");
        }

        var all = TextAccuracy.Sum(pages.Select(static page => page.Score));
        bool[] columns = [.. pages.Where(static page => page.Category == "multi-column").Select(static page => page.Score.IsOrderRight)];
        TestContext.WriteLine($"All: {all}; {columns.Count(static isRight => isRight)} of {columns.Length} pages with several columns in the right order");
        Assert.IsLessThanOrEqualTo(MostCharacterErrors, all.CharacterErrorRate, "the character error rate");
        Assert.IsGreaterThanOrEqualTo(LeastParagraphF1, all.ParagraphF1, "the F1 of the paragraphs");
        Assert.IsGreaterThanOrEqualTo(LeastRightPages, columns.Average(static isRight => isRight ? 1.0 : 0.0), "the pages in the right order");
    }
}
