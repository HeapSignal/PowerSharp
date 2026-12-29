// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Tools.SupplyChain;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of the rules for the weekly result of OpenSSF Scorecard (T36.22.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-TST-010")]
[Requirement("NFR-NFR-202")]
public sealed class ScorecardGateTests
{
    [TestMethod]
    [DataRow("7.0", 0)]
    [DataRow("6.9", 1)]
    public void Gate_WantsSevenInAll(string score, int code)
    {
        using var folder = new TestTempDirectory();

        (int actual, string output, _) = Run(folder, Fixture(score, ("Maintained", 10)));

        Assert.AreEqual(code, actual);
        StringAssert.Contains(output, $"Score {score} of 10. The least is 7.0 (NFR-NFR-202): {(code == 0 ? "passed" : "failed")}.");
        StringAssert.Contains(File.ReadAllText(folder.GetPath("out", "summary.md")), "| `Maintained` | 10 |");
    }

    [TestMethod]
    public void Issues_AreForApplicableChecksBelowFive()
    {
        ScorecardResult result = ScorecardGate.Parse(Fixture("7.4", ("Pinned-Dependencies", 4), ("Code-Review", 0), ("Fuzzing", 5), ("Packaging", -1), ("License", 10)));

        IReadOnlyList<ScorecardIssue> issues = ScorecardGate.Issues(result, null);

        Assert.AreEqual("Scorecard: Code-Review, Scorecard: Pinned-Dependencies", string.Join(", ", issues.Select(static issue => issue.Title)));
        StringAssert.Contains(issues[0].Body, "0 of 10");
        StringAssert.Contains(issues[0].Body, "What the check wants: https://example.test/checks#code-review");
        StringAssert.Contains(ScorecardGate.Summarize(result, null), "| `Packaging` | n/a |");
    }

    // The text of a check may come from the repository that it judged.
    [TestMethod]
    public void Reason_IsShownAsCode()
    {
        ScorecardResult result = new(8, [new ScorecardCheck("A", 1, "x `y` | @someone\nz", "javascript:alert(1)")]);

        string body = ScorecardGate.Issues(result, null).Single().Body;

        StringAssert.Contains(body, "Reason: `x 'y' / @someone z`\n");
        Assert.DoesNotContain("javascript", body);
    }

    [TestMethod]
    [Requirement("FR-PLT-057")]
    public void LowerScoreThanBefore_HasAnIssueWithTheChecksThatFell()
    {
        ScorecardResult before = ScorecardGate.Parse(Fixture("8.1", ("Fuzzing", 10), ("SAST", 9), ("License", 9)));
        ScorecardResult now = ScorecardGate.Parse(Fixture("7.9", ("Fuzzing", 10), ("SAST", 7), ("License", 10)));

        ScorecardIssue issue = ScorecardGate.Issues(now, before).Single();

        Assert.AreEqual(ScorecardGate.FellTitle, issue.Title);
        StringAssert.Contains(issue.Body, "fell from 8.1 to 7.9");
        StringAssert.Contains(issue.Body, "- `SAST`: 9 before, 7 now\n");
        Assert.DoesNotContain("Fuzzing", issue.Body);
        Assert.DoesNotContain("License", issue.Body);
        Assert.IsEmpty(ScorecardGate.Issues(before, before));
    }

    [TestMethod]
    public void Files_AreThoseThatTheIssueScriptReads()
    {
        using var folder = new TestTempDirectory();

        _ = Run(folder, Fixture("7.0", ("SAST", 2)), "--previous", folder.GetPath("missing.json"));

        using var index = JsonDocument.Parse(File.ReadAllText(folder.GetPath("out", "issues.json")));
        Assert.AreEqual("scorecard", index.RootElement.GetProperty("label").GetString());
        JsonElement issue = index.RootElement.GetProperty("issues").EnumerateArray().Single();
        Assert.AreEqual("Scorecard: SAST", issue.GetProperty("title").GetString());
        Assert.IsTrue(File.Exists(folder.GetPath("out", issue.GetProperty("bodyFile").GetString()!)));
        Assert.AreEqual(ScorecardGate.FellTitle, index.RootElement.GetProperty("manual")[0].GetString());
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("no JSON")]
    [DataRow("""{"score":8,"checks":[]}""")]
    [DataRow("""{"score":8,"checks":[{"name":"A"}]}""")]
    public void AnotherFile_IsAnErrorAndNoResult(string json)
    {
        using var folder = new TestTempDirectory();

        (int code, _, string error) = Run(folder, json);

        Assert.AreEqual(2, code);
        StringAssert.StartsWith(error, "scorecard: ");
        Assert.IsFalse(File.Exists(folder.GetPath("out", "issues.json")));
    }

    private static (int Code, string Output, string Error) Run(TestTempDirectory folder, string json, params string[] more)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = ScorecardGate.Run(["--results", folder.WriteAllText("scorecard.json", json), "--out", folder.GetPath("out"), .. more], output, error);
        return (code, output.ToString(), error.ToString());
    }

    // The form that Scorecard writes with --format json.
    private static string Fixture(string score, params (string Name, int Score)[] checks)
    {
        IEnumerable<string> items = checks.Select(static check => $$"""
            {"details":null,"score":{{check.Score.ToString(CultureInfo.InvariantCulture)}},"reason":"a reason","name":"{{check.Name}}","documentation":{"url":"https://example.test/checks#{{check.Name.ToLowerInvariant()}}","short":"what it is"} }
            """);
        return $$"""{"date":"2026-12-28T05:40:00Z","repo":{"name":"github.com/o/r","commit":"abc"},"scorecard":{"version":"v5","commit":"def"},"score":{{score}},"checks":[{{string.Join(',', items)}}],"metadata":null}""";
    }
}
