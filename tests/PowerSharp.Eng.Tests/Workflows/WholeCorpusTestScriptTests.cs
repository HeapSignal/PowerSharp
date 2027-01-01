// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>The script <c>eng/ci/test-with-whole-corpus.sh</c> (FR-TST-483, D-093), against a test program that quotes a file: the public log has the names of the failed tests and nothing that they say.</summary>
[TestClass]
public sealed class WholeCorpusTestScriptTests
{
    private const string Failing = """
        echo "failed AFileOfTheCorpus_ComesBack (m365/some-deck) (1s 020ms)"
        echo "  Expected <a:t>the text of a deck</a:t>"
        echo "  total: 4"
        echo "  failed: 1"
        echo "  succeeded: 2"
        echo "  skipped: 1"
        exit 2
        """;

    private const string Passing = """
        echo "  total: 3"
        echo "  failed: 0"
        echo "  succeeded: 3"
        echo "  skipped: 0"
        """;

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void FailedTest_IsNamed_AndItsMessageIsNot()
    {
        ProcessResult result = Run(Failing, "2");

        Assert.AreEqual(2, result.ExitCode, result.AllOutput);
        Assert.Contains("2 tests passed, 1 failed, 1 had nothing to compare.", result.AllOutput);
        Assert.Contains("::error title=Whole corpus::AFileOfTheCorpus_ComesBack (m365/some-deck)\n", result.AllOutput);
        Assert.DoesNotContain("the text of a deck", result.AllOutput);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow(Passing, "3", 0, "3 tests passed")]
    [DataRow(Passing, "4", 1, "::error::Only 3 tests passed")]
    [DataRow("echo 'the text of a deck'; exit 134", "1", 1, "::error::The test program ended with 134")]
    public void Result_IsOnlyGoodWithEnoughTests(string program, string fewest, int exitCode, string says)
    {
        ProcessResult result = Run(program, fewest);

        Assert.AreEqual(exitCode, result.ExitCode, result.AllOutput);
        Assert.Contains(says, result.AllOutput);
        Assert.DoesNotContain("the text of a deck", result.AllOutput);
    }

    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The callers do not run on Windows.")]
    private static ProcessResult Run(string program, string fewest)
    {
        using TempFolder folder = new();
        string path = folder.Write("Some.Tests/bin/Release/net10.0/Some.Tests", ("#!/usr/bin/env bash\n" + program + "\n").Replace("\r\n", "\n", StringComparison.Ordinal));
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var environment = new Dictionary<string, string?> { ["GITHUB_STEP_SUMMARY"] = folder.Combine("summary.md") };
        return ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "test-with-whole-corpus.sh"), folder.Combine("Some.Tests"), "Name~Corpus", fewest], folder.Path, environment, timeoutSeconds: 60);
    }
}
