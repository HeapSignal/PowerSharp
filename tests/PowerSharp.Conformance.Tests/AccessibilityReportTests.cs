// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Accessibility;
using PowerSharp.Conformance.Accessibility;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of <see cref="ExportAccessibilityReport"/> and its table with reports in the form of veraPDF (T36.14.04, FR-TST-344).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-344")]
public sealed class AccessibilityReportTests
{
    // The clauses that the PDF/UA-2 profile of veraPDF has rules for, from the list of its rules.
    private const string VeraPdfClauses =
        "5 6.1 6.2 8.2.1 8.2.2 8.2.4 8.2.5.2 8.2.5.8 8.2.5.12 8.2.5.14 8.2.5.20 8.2.5.23 8.2.5.24 8.2.5.25 8.2.5.26 8.2.5.27 8.2.5.28.2 8.2.5.29 8.4.3 8.4.4 8.4.5.3.1 8.4.5.3.2 8.4.5.4 8.4.5.5.1 8.4.5.6 "
        + "8.4.5.7 8.4.5.8 8.4.5.9 8.6 8.7 8.8 8.9.2.2 8.9.2.3 8.9.2.4.7 8.9.2.4.8 8.9.2.4.9 8.9.2.4.10 8.9.2.4.11 8.9.2.4.12 8.9.2.4.13 8.9.2.4.14 8.9.2.4.15 8.9.2.4.16 8.9.2.4.19 8.9.3.3 8.9.4.2 8.10.1 "
        + "8.10.2.3 8.10.3.3 8.10.3.5 8.11.1 8.11.2 8.14.1";

    [TestMethod]
    public void Table_HasEveryClauseOfVeraPdf_AndOnlyKnownCriteria()
    {
        AccessibilityMap map = AccessibilityMap.Default;
        string[] clauses = VeraPdfClauses.Split(' ');
        using var deck = Presentation.Create();
        string[] criteria = [.. new AccessibilityReporter().Create(deck).Criteria.Select(static criterion => criterion.Id), .. map.Criteria.Select(static criterion => criterion.Id)];

        Assert.AreEqual("2.2", map.Wcag);
        Assert.IsEmpty(clauses.Where(clause => map.Find(clause) is null));
        Assert.IsEmpty(map.Clauses.Where(entry => !clauses.Any(clause => map.Find(clause) == entry)), "A clause of the table belongs to no rule.");
        CollectionAssert.AllItemsAreUnique(criteria);
        CollectionAssert.IsSubsetOf(map.Clauses.SelectMany(static entry => entry.Criteria).Distinct().ToArray(), criteria);
        Assert.AreEqual("8.2.5.2", map.Find("8.2.5.2")!.Clause);
        Assert.AreEqual("8.2.5.20", map.Find("8.2.5.20")!.Clause);
        Assert.IsNull(map.Find("9.1"));
    }

    // A rule that is added to a criterion of the library has to be brought to the clauses of PDF/UA-2 as well.
    [TestMethod]
    public void Table_HasExactlyTheLintRulesOfTheLibrary()
    {
        using var deck = Presentation.Create();
        string[] rules = [.. new AccessibilityReporter().Create(deck).Criteria.SelectMany(static criterion => criterion.Rules).Distinct().Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(rules, AccessibilityMap.Default.Checks.Select(static check => check.Rule).ToArray());
        Assert.IsEmpty(AccessibilityMap.Default.Checks.SelectMany(static check => check.Clauses).Where(static clause => AccessibilityMap.Default.Find(clause) is null));
    }

    [TestMethod]
    public void FailedRules_BreakTheirCriteria()
    {
        using Presentation deck = DeckWithAnUndescribedPicture();
        VeraPdfReport pdf = Report(("8.2.5.28.2", "Figures have a description"), ("8.4.4", "There is a language"), ("6.1", "The version is 2.0"));

        var report = ExportAccessibilityReport.Create("team/deck", new AccessibilityReporter().Create(deck), pdf);

        AccessibilityCriterionRow nonText = Row(report, "1.1.1");
        Assert.AreEqual(AccessibilityStatus.Fail, nonText.Status);
        CollectionAssert.AreEquivalent((string[])["veraPDF", "PowerSharp"], nonText.Evidence.Select(static item => item.Source).Distinct().ToArray());
        CollectionAssert.AreEquivalent((string[])["8.2.5.28.2", "8.2.5.28"], nonText.Evidence.SelectMany(static item => item.Clauses).Distinct().ToArray());
        Assert.AreEqual(AccessibilityStatus.Fail, Row(report, "3.1.1").Status);
        Assert.AreEqual(AccessibilityStatus.Fail, Row(report, "3.1.2").Status);
        Assert.AreEqual(AccessibilityStatus.Pass, Row(report, "4.1.2").Status);
        Assert.AreEqual("6.1-1", report.Technical.Single().Rule);
        CollectionAssert.AreEqual(report.Criteria.Select(static row => row.Id).OrderBy(Version.Parse).ToArray(), report.Criteria.Select(static row => row.Id).ToArray());
    }

    [TestMethod]
    public void Report_SaysWhenVeraPdfDidNotRun()
    {
        using var deck = Presentation.Create();

        var report = ExportAccessibilityReport.Create("deck", new AccessibilityReporter().Create(deck), pdf: null);

        Assert.IsFalse(report.IsValidated);
        Assert.AreEqual(AccessibilityStatus.NeedsReview, Row(report, "4.1.2").Status);
        Assert.Contains("veraPDF did not check this file.", report.ToMarkdown());
    }

    [TestMethod]
    public void ReportOfAnotherStandard_IsRefused()
    {
        using var deck = Presentation.Create();
        var pdf = new VeraPdfReport("1", "PDF/A-2B", false, 0, [new VeraPdfFinding("ISO 19005-2:2011", "6.2", 1, "x", "y", "z", 1, [], [])]);

        _ = Assert.ThrowsExactly<ArgumentException>(() => ExportAccessibilityReport.Create("deck", new AccessibilityReporter().Create(deck), pdf));
    }

    // The dashboard lists the rule and the file of a finding, so the criterion is the rule. A fault of the deck is a note, because the export cannot help it.
    [TestMethod]
    public void Log_HasARuleForEachCriterion()
    {
        using Presentation deck = DeckWithAnUndescribedPicture();
        var report = ExportAccessibilityReport.Create("team/deck", new AccessibilityReporter().Create(deck), Report(("8.2.5.28.2", "Figures have a description"), ("5", "There is an identification")));

        SarifRun run = AccessibilityLog.ToSarif([report], "1.30.1");
        string json = SarifLog.Create(run).ToJson();

        Assert.AreEqual(SarifLevel.Error, run.Results.Single(static result => result.RuleId == "WCAG-1.1.1" && result.Message.Text!.StartsWith("veraPDF", StringComparison.Ordinal)).Level);
        Assert.AreEqual(SarifLevel.Note, run.Results.Single(static result => result.RuleId == "WCAG-1.1.1" && result.Message.Text!.StartsWith("PowerSharp", StringComparison.Ordinal)).Level);
        Assert.AreEqual(SarifLevel.Error, run.Results.Single(static result => result.RuleId == "PDFUA2").Level);
        Assert.Contains("corpus://team/deck", json);
        Assert.Contains("\"pdfUa2\": \"8.2.5.28.2\"", json);
        Assert.Contains("| 1.1.1 Non-text Content | A | **fail** | 8.2.5.28.2, 8.2.5.28 | veraPDF 8.2.5.28.2-1 (1); PowerSharp PSL3810 (1) |", report.ToMarkdown());
    }

    private static AccessibilityCriterionRow Row(ExportAccessibilityReport report, string id)
    {
        return report.Criteria.Single(row => row.Id == id);
    }

    private static Presentation DeckWithAnUndescribedPicture()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddPicture(
            deck.Images.Add(Testing.Imaging.TestPng.Write(new Testing.Imaging.RgbaImage(4, 4))).Reference,
            new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(100), Length.FromPoints(100)),
            PictureFit.Stretch);
        return deck;
    }

    private static VeraPdfReport Report(params (string Clause, string Text)[] failed)
    {
        string rules = string.Concat(failed.Select(static rule =>
            $"<rule specification=\"ISO 14289-2:2024\" clause=\"{rule.Clause}\" testNumber=\"1\" status=\"failed\" failedChecks=\"1\"><description>{rule.Text}</description><check status=\"failed\"><context>root</context></check></rule>"));
        return VeraPdfReport.Parse(
            "<report><buildInformation><releaseDetails id=\"core\" version=\"1.30.1\"/></buildInformation><jobs><job><validationReport profileName=\"PDF/UA-2\" isCompliant=\""
            + (failed.Length == 0 ? "true" : "false") + "\"><details passedRules=\"1\">" + rules + "</details></validationReport></job></jobs></report>");
    }
}
