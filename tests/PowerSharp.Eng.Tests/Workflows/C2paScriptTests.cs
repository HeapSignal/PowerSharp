// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/ci/verify-c2pa.sh</c> (T40.22.06) of the nightly job <c>c2pa</c>. It runs against a reference tool that finds every file trusted but the one named in <c>BAD</c>.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class C2paScriptTests
{
    private const string Tool = """
        #!/usr/bin/env bash
        echo "$*" >> "$CALLS"
        case "$2" in
          */"$BAD") echo '{"validation_state":"Trusted","validation_results":{"activeManifest":{"failure":[]},"ingredientDeltas":[{"validationDeltas":{"failure":[{"code":"assertion.dataHash.mismatch"}]}}]}}' ;;
          */"$UNTRUSTED") echo '{"validation_state":"Valid","validation_results":{"activeManifest":{"failure":[]}}}' ;;
          */"$UNREADABLE") echo "no claim found" >&2; exit 1 ;;
          *) echo '{"validation_state":"Trusted","validation_results":{"activeManifest":{"failure":[]}}}' ;;
        esac
        """;

    private static readonly string[] s_files = ["signed.png", "signed-twice.png", "signed.jpg", "signed.pdf", "beside.svg"];

    [TestMethod]
    public void EveryFile_IsReadWithTheTestRootAsItsAnchor()
    {
        using TempFolder folder = new();

        (int exitCode, string output, string calls) = Run(folder, s_files);

        Assert.AreEqual(0, exitCode, output);
        string outputs = folder.Combine("out");
        foreach (string file in s_files)
        {
            string sidecar = file == "beside.svg" ? $" --external-manifest {outputs}/beside.c2pa" : string.Empty;
            Assert.Contains($"--offline {outputs}/{file}{sidecar} --detailed trust --trust_anchors {outputs}/root.pem\n", calls);
        }
    }

    [TestMethod]
    [DataRow("BAD", "error: signed.png is Trusted: [{\"code\":\"assertion.dataHash.mismatch\"}]")]
    [DataRow("UNTRUSTED", "error: signed.png is Valid: []")]
    [DataRow("UNREADABLE", "error: the tool cannot read signed.png")]
    public void FileThatTheToolRefuses_Fails_AndTheOthersAreRead(string kind, string expected)
    {
        using TempFolder folder = new();

        (int exitCode, string output, string calls) = Run(folder, s_files, kind);

        Assert.AreEqual(1, exitCode);
        Assert.Contains(expected, output);
        Assert.Contains("/beside.svg", calls);
    }

    [TestMethod]
    public void FileThatWasNotWritten_Fails()
    {
        using TempFolder folder = new();

        (int exitCode, string output, _) = Run(folder, s_files[1..]);

        Assert.AreEqual(1, exitCode);
        Assert.Contains("error: signed.png was not written", output);
    }

    [TestMethod]
    public void NightlyJob_ChecksTheHashOfTheTool_AndTakesTheNetworkAway()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "nightly.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Contains("| sha256sum --check --strict -\n", workflow);
        Assert.Contains("bash eng/ci/verify-c2pa.sh artifacts/c2pa sudo unshare --net \"$tool\"\n", workflow);
    }

    private static (int ExitCode, string Output, string Calls) Run(TempFolder folder, string[] files, string? kind = null)
    {
        string tool = folder.Write("bin/c2patool", Tool.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        foreach (string file in files)
        {
            _ = folder.Write("out/" + file, "signed");
        }

        string calls = folder.Write("calls.txt", string.Empty);
        Dictionary<string, string?> environment = new()
        {
            ["CALLS"] = calls,
            ["BAD"] = kind == "BAD" ? "signed.png" : "none",
            ["UNTRUSTED"] = kind == "UNTRUSTED" ? "signed.png" : "none",
            ["UNREADABLE"] = kind == "UNREADABLE" ? "signed.png" : "none",
        };
        ProcessResult result = ProcessRunner.Run(
            "bash",
            [RepoPaths.Combine("eng", "ci", "verify-c2pa.sh"), folder.Combine("out"), tool, "--offline"],
            folder.Path,
            environment,
            timeoutSeconds: 60);
        return (result.ExitCode, result.AllOutput, File.ReadAllText(calls));
    }
}
