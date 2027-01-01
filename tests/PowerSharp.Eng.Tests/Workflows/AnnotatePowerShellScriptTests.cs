// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Testing;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary><c>eng/ci/annotate.ps1</c>, which the steps on the Windows computer with PowerPoint run their commands with. Only there: it is written for Windows PowerShell.</summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
public sealed class AnnotatePowerShellScriptTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(101)]
    public void TheExitCodeOfTheCommand_IsTheOneOfTheScript(int code)
    {
        (int exitCode, string output) = Run("cmd /c \"echo hello& exit " + code + "\"");

        Assert.AreEqual(code, exitCode, output);
        Assert.StartsWith("hello\n", output);
        Assert.AreEqual(code != 0, output.Contains("::error", StringComparison.Ordinal));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AFailedTest_IsShownWithItsMessage_AndLinesOfBothStreamsAreRead()
    {
        (int exitCode, string output) = Run("cmd /c \"echo passed A (1ms)& echo failed B (2ms)& echo   Expected 100%.& echo tool: error : broken 1>&2& exit 2\"");

        Assert.AreEqual(2, exitCode, output);
        Assert.Contains("::error title=Exit code 2::failed B (2ms)", output);
        Assert.Contains("%0A  Expected 100%25.", output);
        Assert.Contains("%0Atool: error : broken", output);
        Assert.DoesNotContain("%0Apassed A", output);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AFailureWithoutErrorLines_ShowsTheEnd_WithoutTheFolderOfTheUser()
    {
        (_, string output) = Run("cmd /c \"echo in %USERPROFILE%\\store& exit 1\"");

        Assert.EndsWith("::error title=Exit code 1::in ...\\store", output.TrimEnd());
    }

    private static (int ExitCode, string Output) Run(string command)
    {
        using TempFolder folder = new();
        string script = folder.Write("step.ps1", "$ErrorActionPreference = 'Stop'\n& '" + RepoPaths.Combine("eng", "ci", "annotate.ps1") + "' { " + command + " }\nexit $LASTEXITCODE\n");
        ProcessResult result = ProcessRunner.Run("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script], folder.Path, timeoutSeconds: 60);
        return (result.ExitCode, result.AllOutput.ReplaceLineEndings("\n"));
    }
}
