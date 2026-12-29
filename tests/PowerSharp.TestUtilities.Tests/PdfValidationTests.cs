// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Tests.Conformance;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests;

/// <summary>
/// Tests of <see cref="PdfValidation"/> and <see cref="VeraPdfReport"/> (T36.14.02, FR-TST-343, TR-TST-012). The reports are written here in the form of veraPDF; the fixtures are judged by veraPDF
/// itself where <c>POWERSHARP_VERAPDF</c> names it, as in the nightly job.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-343")]
[Requirement("TR-TST-012")]
public sealed class PdfValidationTests
{
    private const string Head =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><report><buildInformation><releaseDetails id=\"core\" version=\"1.30.1\" buildDate=\"2026-08-01T00:00:00Z\"/></buildInformation><jobs><job>"
        + "<item size=\"900\"><name>/data/file.pdf</name></item>";

    private const string Tail = "</job></jobs><batchSummary totalJobs=\"1\" failedToParse=\"0\" encrypted=\"0\"/></report>";

    private const string Good = Head
        + "<validationReport jobEndStatus=\"normal\" profileName=\"PDF/A-4 validation profile\" statement=\"PDF file is compliant with Validation Profile requirements.\" isCompliant=\"true\">"
        + "<details passedRules=\"109\" failedRules=\"0\" passedChecks=\"37\" failedChecks=\"0\"/></validationReport>" + Tail;

    private const string Bad = Head
        + "<validationReport jobEndStatus=\"normal\" profileName=\"PDF/UA-2 validation profile\" statement=\"PDF file is not compliant with Validation Profile requirements.\" isCompliant=\"false\">"
        + "<details passedRules=\"120\" failedRules=\"2\" passedChecks=\"300\" failedChecks=\"5\">"
        + "<rule specification=\"ISO 14289-2:2024\" clause=\"8.4.4\" testNumber=\"1\" status=\"failed\" failedChecks=\"1\" tags=\"lang\"><description>The catalog\n        has a Lang entry</description>"
        + "<object>PDDocument</object><test>containsLang == true</test><check status=\"failed\"><context>root/document[0]</context><errorMessage>Lang is missing</errorMessage><errorArguments/></check></rule>"
        + "<rule specification=\"ISO 14289-2:2024\" clause=\"8.2.5.28.2\" testNumber=\"1\" status=\"failed\" failedChecks=\"4\"><description>Figures have a description</description><object>SEFigure</object>"
        + "<test>Alt != null</test><check status=\"failed\"><context>root/a[0]</context></check><check status=\"failed\"><context>root/a[1]</context></check></rule>"
        + "<rule specification=\"ISO 14289-2:2024\" clause=\"5\" testNumber=\"1\" status=\"passed\" failedChecks=\"0\"/>"
        + "</details></validationReport>" + Tail;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    public void Parse_OfAFileThatConforms_HasNoFindings()
    {
        var report = VeraPdfReport.Parse(Good);

        Assert.IsTrue(report.IsCompliant);
        Assert.IsEmpty(report.Findings);
        Assert.AreEqual("1.30.1", report.Version);
        Assert.AreEqual("PDF/A-4 validation profile", report.ProfileName);
        Assert.AreEqual(109, report.PassedRules);
        PdfValidation.AssertConforms(report, PdfProfiles.Get("4"), "fixture");
    }

    [TestMethod]
    public void Parse_OfAFileThatDoesNotConform_HasRulesClausesAndPlaces()
    {
        var report = VeraPdfReport.Parse(Bad);

        Assert.IsFalse(report.IsCompliant);
        Assert.HasCount(2, report.Findings);
        VeraPdfFinding language = report.Findings[0];
        Assert.AreEqual("ISO 14289-2:2024 8.4.4-1", language.RuleId);
        Assert.AreEqual("8.4.4", language.Clause);
        Assert.AreEqual("The catalog has a Lang entry", language.Description);
        Assert.AreEqual("PDDocument", language.ObjectType);
        Assert.AreEqual("containsLang == true", language.Test);
        Assert.AreEqual("root/document[0]", language.Locations.Single());
        Assert.AreEqual("ISO 14289-2:2024 8.4.4-1: Lang is missing at root/document[0]", language.ToString());
        Assert.AreEqual("ISO 14289-2:2024 8.2.5.28.2-1: Figures have a description at root/a[0], root/a[1] (4 in all)", report.Findings[1].ToString());

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => PdfValidation.AssertConforms(report, PdfProfiles.Get("ua2"), "fixture"));
        Assert.StartsWith("fixture is not PDF/UA-2: 2 failed rules (veraPDF 1.30.1)\nISO 14289-2:2024 8.4.4-1: Lang is missing", failure.Message);
    }

    // A report that says nothing about the file must never read as "no findings".
    [TestMethod]
    [DataRow("", "not XML", DisplayName = "empty")]
    [DataRow("<report/>", "0 validation reports", DisplayName = "no job")]
    [DataRow(Head + "<taskException type=\"PARSE\"><exceptionMessage>Couldn't parse stream</exceptionMessage></taskException>" + Tail, "Couldn't parse stream", DisplayName = "file that cannot be read")]
    [DataRow("<report><validationReport/><validationReport/></report>", "2 validation reports", DisplayName = "two files")]
    [DataRow("<report><validationReport><details/></validationReport></report>", "does not say", DisplayName = "no verdict")]
    [DataRow("<report><validationReport isCompliant=\"false\"><details/></validationReport></report>", "names no rule", DisplayName = "failure without a rule")]
    [DataRow("<report><validationReport isCompliant=\"true\"><details><rule specification=\"a\" clause=\"1\" status=\"failed\"/></details></validationReport></report>", "has failed rules", DisplayName = "contradiction")]
    [DataRow("<!DOCTYPE report [<!ENTITY a \"b\">]><report>&a;</report>", "not XML", DisplayName = "document type")]
    public void Parse_OfAnotherText_IsRefused(string xml, string message)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => VeraPdfReport.Parse(xml));

        Assert.Contains(message, exception.Message);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [UnsupportedOSPlatform("windows")]
    public async Task Validate_RunsTheProgramAndKeepsTheReportOfAFailure()
    {
        using var folder = new TestTempDirectory();
        string file = folder.WriteAllBytes("deck.pdf", PdfFixtures.BadPdfUa2());
        _ = folder.WriteAllText("report.xml", Bad);

        // veraPDF ends with 1 when the file does not conform.
        string script = folder.WriteAllText("verapdf", $"#!/bin/sh\necho \"$@\" > '{folder.GetPath("arguments.txt")}'\ncat '{folder.GetPath("report.xml")}'\nexit 1\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        VeraPdfReport report = await PdfValidation.ValidateAsync(new ViewerProgram(script), file, PdfProfiles.Get("ua2"), "group/deck 1", folder.GetPath("reports"), TestContext.CancellationToken);

        Assert.HasCount(2, report.Findings);
        Assert.AreEqual("--format xml --flavour ua2 " + file, File.ReadAllText(folder.GetPath("arguments.txt")).Trim());
        Assert.AreEqual(Bad, File.ReadAllText(folder.GetPath("reports", "group_deck_1-ua2.xml")));
    }

    [TestMethod]
    public void AddTo_GivesTheRuleOfVeraPdfToTheLog()
    {
        SarifRunBuilder log = HarnessRules.Create(HarnessRules.VeraPdfHarness);
        PdfValidation.AddTo(log, "team-authored/deck", PdfProfiles.Get("ua2"), VeraPdfReport.Parse(Bad));

        string json = SarifLog.Create(log.WithInvocation(new HarnessInvocation("subset", new Dictionary<string, string>())).Build()).ToJson();

        Assert.Contains("\"veraPdfRule\": \"ISO 14289-2:2024 8.2.5.28.2-1\"", json);
        Assert.Contains("\"veraPdfVersion\": \"1.30.1\"", json);
        Assert.Contains("corpus://team-authored/deck", json);
    }

    [TestMethod]
    [DataRow("4", true)]
    [DataRow("4", false)]
    [DataRow("ua2", true)]
    [DataRow("ua2", false)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task Fixtures_AreJudgedByVeraPdf(string flavour, bool isGood)
    {
        using var folder = new TestTempDirectory();
        byte[] file = (flavour, isGood) switch
        {
            ("4", true) => PdfFixtures.GoodPdfA4(),
            ("4", false) => PdfFixtures.BadPdfA4(),
            (_, true) => PdfFixtures.GoodPdfUa2(),
            _ => PdfFixtures.BadPdfUa2(),
        };
        string path = folder.WriteAllBytes("fixture.pdf", file);
        if (isGood)
        {
            _ = await PdfValidation.AssertConformsAsync(path, PdfProfiles.Get(flavour), "good " + flavour, TestContext.CancellationToken);
            return;
        }

        VeraPdfReport report = await PdfValidation.ValidateAsync(path, PdfProfiles.Get(flavour), "bad " + flavour, TestContext.CancellationToken);
        string[] expected = flavour == "4" ? ["6.1.3"] : ["8.4.4", "8.11.2"];
        CollectionAssert.IsSubsetOf(expected, report.Findings.Select(static finding => finding.Clause).ToArray(), string.Join('\n', report.Findings));
    }
}
