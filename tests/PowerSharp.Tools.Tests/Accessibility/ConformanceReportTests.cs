// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Testing;
using PowerSharp.Tools.Accessibility;

namespace PowerSharp.Tools.Tests.Accessibility;

/// <summary>The accessibility conformance report of a release (T35.13.05): the levels follow the results, and nothing is claimed for a check that did not run.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-210")]
[Requirement("TR-NFR-008")]
public sealed partial class ConformanceReportTests
{
    private static readonly FakeTest[] s_run =
    [
        new("Suite.GoodTests", "One", "Passed"),
        new("Suite.GoodTests", "Two", "Passed", DisplayName: "Two (1)"),
        new("Suite.GoodTests", "Two (2)", "Passed"),
        new("Suite.BrokenTests", "Pages", "Passed"),
        new("Suite.BrokenTests", "Pages", "Failed", "boom"),
        new("Suite.BrokenTests", "PagesOfOthers", "Failed", "boom"),
        new("Suite.OpenTests", "WithTool", "NotExecuted"),
        new("Suite.OpenTests", "OfCorpus", "NotExecuted"),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Report_OfAFixtureRun_IsTheSnapshot()
    {
        (int exitCode, string report, string output) = Run(Fixture("template.md"), s_run);

        Assert.AreEqual(File.ReadAllText(Fixture("expected.md")).ReplaceLineEndings("\n"), report);
        Assert.AreEqual(1, exitCode);
        Assert.Contains("::error::The accessibility check 'broken' failed.", output);
        Assert.Contains("::warning::The accessibility check 'gone' did not run, or not completely.", output);
        Assert.DoesNotContain("unused", output);
    }

    // The checks that the template needs are the tests that exist: a renamed test would leave its clauses without a result.
    [TestMethod]
    public void TemplateOfTheRepository_NamesTestsThatExist_AndClaimsOnlyWhatPassed()
    {
        string root = PowerSharp.Testing.Corpus.Corpus.Default.RepositoryRoot;
        string template = Path.Combine(root, "docs", "accessibility", "conformance-template.md");
        List<FakeTest> tests = [];
        foreach (Match match in TestName().Matches(File.ReadAllText(template)))
        {
            string[] parts = match.Groups[1].Value.Split('.');
            bool isClass = parts[^1].EndsWith("Tests", StringComparison.Ordinal);
            string type = isClass ? parts[^1] : parts[^2];
            string project = Directory.EnumerateDirectories(Path.Combine(root, "tests")).Select(static folder => Path.GetFileName(folder)).Where(name => match.Groups[1].Value.StartsWith(name + ".", StringComparison.Ordinal)).MaxBy(static name => name.Length)!;
            string source = Directory.EnumerateFiles(Path.Combine(root, "tests", project), type + ".cs", SearchOption.AllDirectories)
                .Single(file => File.ReadAllText(file).Contains($"namespace {string.Join('.', parts[..(isClass ? ^1 : ^2)])};", StringComparison.Ordinal));
            Assert.IsTrue(isClass || File.ReadAllText(source).Contains($" {parts[^1]}(", StringComparison.Ordinal), match.Value);
            tests.Add(new FakeTest(string.Join('.', isClass ? parts : parts[..^1]), isClass ? "Any" : parts[^1], "Passed"));
        }

        (int passed, string report, _) = Run(template, [.. tests], "--complete");
        Assert.AreEqual(0, passed);
        Assert.DoesNotContain("{{", report);
        Assert.Contains("| 10.1.1.1 | Non-text content | Supports (pdfua, pdf-criteria, pdf-content) |", report);

        (int open, string skipped, _) = Run(template, [.. tests.Select(static test => test with { Outcome = "NotExecuted" })], "--complete");
        Assert.AreEqual(1, open);
        Assert.Contains("| 10.1.1.1 | Non-text content | Not evaluated: pdfua, pdf-criteria, pdf-content did not run |", skipped);
    }

    [TestMethod]
    [DataRow("{{level:nothing=Supports}}")]
    [DataRow("{{when}}")]
    [DataRow("| a | {{result:a}} |")]
    [DataRow("| `T.A` | {{result:a}} |\n| `T.B` | {{result:a}} |")]
    public void Template_WithAMistake_IsRefused(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => ConformanceReport.Fill(text, new Dictionary<string, string>(), [], out _, out _));
    }

    [TestMethod]
    public void Arguments_ThatAreMissingOrWrong_AreAUsageError()
    {
        Assert.AreEqual(2, ConformanceReport.Run([], TextWriter.Null, TextWriter.Null));
        Assert.AreEqual(2, ConformanceReport.Run(["--what"], TextWriter.Null, TextWriter.Null));
        using StringWriter error = new();
        string folder = Directory.CreateTempSubdirectory("powersharp-a11y-").FullName;
        try
        {
            Assert.AreEqual(2, ConformanceReport.Run(["--results", folder, "--version", "1", "--commit", "a", "--date", "2027-01-31", "--out", Path.Combine(folder, "report.md")], TextWriter.Null, error));
            Assert.Contains("there is no TRX file", error.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static (int ExitCode, string Report, string Output) Run(string template, FakeTest[] tests, params string[] more)
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-a11y-").FullName;
        try
        {
            _ = TrxFiles.Write(Path.Combine(folder, "results", "suite"), "Suite", tests);
            string report = Path.Combine(folder, "out", "report.md");
            using StringWriter output = new();
            int exitCode = ConformanceReport.Run(
                ["--results", Path.Combine(folder, "results"), "--version", "1.2.0", "--commit", "abc123", "--date", "2027-01-31", "--template", template, "--out", report, .. more], output, TextWriter.Null);
            return (exitCode, File.ReadAllText(report), output.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Fixture(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "A11yReport", name);
    }

    [GeneratedRegex(@"`(PowerSharp\.[A-Za-z0-9_.]+Tests(\.\w+)?)`", RegexOptions.CultureInvariant)]
    private static partial Regex TestName();
}
