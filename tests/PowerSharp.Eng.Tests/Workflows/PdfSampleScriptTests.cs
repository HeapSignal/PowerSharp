// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/ci/validate-pdf-samples.sh</c> (T27.26.02) of the nightly job <c>verapdf</c>. It runs against a <c>dotnet</c> that writes the files of the samples, and a veraPDF that refuses
/// the file named in <c>BAD</c>.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class PdfSampleScriptTests
{
    private const string Dotnet = """
        #!/usr/bin/env bash
        target="${!#}"
        case "$*" in
          *samples/PdfExport/Archival*) echo pdf > "$target/pdfa-2b.pdf"; echo pdf > "$target/pdfa-4.pdf" ;;
          *samples/PdfExport/Accessible*) echo pdf > "$target/pdfua-1.pdf"; if [ -z "${FEWER:-}" ]; then echo pdf > "$target/pdfua-2.pdf"; fi ;;
          *samples/Compliance/ArchivalPdf*) echo pdf > "$target" ;;
        esac
        """;

    private const string VeraPdf = """
        #!/usr/bin/env bash
        echo "$*" >> "$CALLS"
        case "$*" in *"/$BAD.pdf") echo "FAIL clause 6.1"; exit 1 ;; esac
        """;

    [TestMethod]
    public void EveryFile_IsCheckedWithTheProfileThatItsSampleShows()
    {
        using TempFolder folder = new();

        (int exitCode, string output, string calls) = Run(folder, "none", fewer: false);

        Assert.AreEqual(0, exitCode, output);
        foreach (string call in (string[])["--flavour 2a |pdfa-2a", "--flavour 2b |pdfa-2b", "--flavour 4 |pdfa-4", "--flavour ua1 |pdfua-1", "--flavour ua2 |pdfua-2"])
        {
            Assert.Contains(call.Replace("|", folder.Combine("out") + "/", StringComparison.Ordinal) + ".pdf\n", calls);
        }
    }

    [TestMethod]
    public void FileThatDoesNotConform_FailsWithTheReport_AndTheOthersAreChecked()
    {
        using TempFolder folder = new();

        (int exitCode, string output, string calls) = Run(folder, "pdfa-2a", fewer: false);

        Assert.AreEqual(1, exitCode);
        Assert.Contains("error: pdfa-2a.pdf does not conform to 2a\nFAIL clause 6.1", output);
        Assert.Contains("--flavour ua2 ", calls);
    }

    [TestMethod]
    public void FileThatNoSampleWrote_Fails()
    {
        using TempFolder folder = new();

        (int exitCode, string output, _) = Run(folder, "none", fewer: true);

        Assert.AreEqual(1, exitCode);
        Assert.Contains("error: the samples did not write pdfua-2.pdf", output);
    }

    [TestMethod]
    public void NightlyJob_CallsTheScript_AlsoAfterAFailedExport()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "nightly.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Contains("\n        if: ${{ !cancelled() }}\n        run: bash eng/ci/annotate.sh bash eng/ci/validate-pdf-samples.sh \"$PWD/artifacts/verapdf/verapdf\" ", workflow);
    }

    private static (int ExitCode, string Output, string Calls) Run(TempFolder folder, string bad, bool fewer)
    {
        foreach ((string name, string text) in ((string, string)[])[("dotnet", Dotnet), ("verapdf", VeraPdf)])
        {
            string file = folder.Write("bin/" + name, text.Replace("\r\n", "\n", StringComparison.Ordinal));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        string calls = folder.Write("calls.txt", string.Empty);
        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["BAD"] = bad,
            ["CALLS"] = calls,
            ["FEWER"] = fewer ? "1" : null,
        };
        ProcessResult result = ProcessRunner.Run(
            "bash",
            [RepoPaths.Combine("eng", "ci", "validate-pdf-samples.sh"), folder.Combine("bin", "verapdf"), folder.Combine("out")],
            folder.Path,
            environment,
            timeoutSeconds: 60);
        return (result.ExitCode, result.AllOutput, File.ReadAllText(calls));
    }
}
