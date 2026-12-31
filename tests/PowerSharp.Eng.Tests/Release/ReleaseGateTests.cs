// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Release;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Release;

/// <summary>T00.05.01 and FR-GEN-006: nothing is published before the license is decided and the legal review is approved.</summary>
[TestClass]
public sealed class ReleaseGateTests
{
    [TestMethod]
    [DataRow("decided: MIT ([ADR-0009](x.md))", "approved", 0)]
    [DataRow("decided", "approved: by counsel", 0)]
    [DataRow("decided: MIT", "pending", 1)]
    [DataRow("decided: MIT", "decided: later", 1)]
    [DataRow("decided: MIT", "approved with changes that are open", 1)]
    [DataRow("undecided", "approved", 1)]
    [DataRow("pending", "", 2)]
    public void Blockers_NameEveryOpenDecision(string license, string review, int expected)
    {
        string markdown = $"| ID | Topic | Options | Default | Status | Target | Date |\n|---|---|---|---|---|---|---|\n| D-001 | License | a | b | {license} | | |\r\n| D-011 | Review | a | b | {review} | | |\n";

        Assert.HasCount(expected, ReleaseDecisions.Blockers(markdown));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("| D-001 | a | b | c | decided | | |\n| D-011 | a | b | c | approved | | |\n| D-011 | a | b | c | approved | | |\n")]
    public void Blockers_RefuseAMissingOrDoubleRow(string markdown)
    {
        Assert.IsNotEmpty(ReleaseDecisions.Blockers(markdown));
    }

    [TestMethod]
    public void Command_ReadsTheDecisionsOfTheRepository()
    {
        string decisions = RepoPaths.Combine("docs", "decisions.md");
        using StringWriter output = new();

        int code = new ReleaseGateCommand().Run(["--decisions", decisions], output, TextWriter.Null);

        // The outcome changes on the day the owner records the review; until then the gate has to refuse and to name it.
        bool approved = File.ReadLines(decisions).Single(static line => line.StartsWith("| D-011 |", StringComparison.Ordinal)).Split('|')[5].Trim().StartsWith("approved", StringComparison.Ordinal);
        Assert.AreEqual(approved ? 0 : 1, code);
        Assert.AreEqual(!approved, output.ToString().Contains("D-011 (legal review of licenses, patents and the origin of the code)", StringComparison.Ordinal));
        Assert.DoesNotContain("D-001", output.ToString());
    }
}
