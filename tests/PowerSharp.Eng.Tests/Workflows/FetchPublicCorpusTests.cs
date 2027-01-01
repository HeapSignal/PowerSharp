// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/ci/fetch-public-corpus.sh</c> (FR-TST-483, D-093), against a store in a Git repository in a folder and a <c>dotnet</c> that writes down what it finds: a job whose reports everybody can
/// read has only the files that may be passed on, and nothing that runs after the script has the key.
/// </summary>
[TestClass]
public sealed class FetchPublicCorpusTests
{
    private const string Dotnet = """
        #!/usr/bin/env bash
        {
          echo "arguments: $*"
          echo "key: ${CORPUS_STORE_KEY:-none} ${GIT_SSH_COMMAND:-none}"
          (cd "$POWERSHARP_CORPUS_STORE" && find . -type f -not -path './.git/*' | sort)
          git -C "$POWERSHARP_CORPUS_STORE" rev-list --objects --all --missing=print | grep -c '^?'
        } > "$FAKE/calls.txt"
        """;

    private static readonly string s_open = new('a', 64);
    private static readonly string s_closed = new('b', 64);
    private static readonly string s_hostile = new('c', 64);

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void StoreInGit_GivesOnlyTheFilesThatMayBePassedOn()
    {
        using TempFolder folder = new();
        ProcessResult result = Run(folder, "file://" + folder.Combine("store"), "a key");

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.AreEqual(
            $"arguments: run --project tools/corpus -c Release -- fetch --redistributable-only\nkey: none none\n./aa/{s_open}\n2\n",
            File.ReadAllText(folder.Combine("calls.txt")));
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Combine("temp")), "The copy of the store and the key are gone.");
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void WholeCorpus_HasNoHostileFile()
    {
        using TempFolder folder = new();
        ProcessResult result = Run(folder, "file://" + folder.Combine("store"), "a key", "--whole");

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.AreEqual(
            $"arguments: run --project tools/corpus -c Release -- fetch --exclude-group hostile\nkey: none none\n./aa/{s_open}\n./bb/{s_closed}\n1\n",
            File.ReadAllText(folder.Combine("calls.txt")));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("", "variable CORPUS_STORE")]
    [DataRow("git@github.com:owner/store.git", "secret CORPUS_STORE_KEY")]
    public void StoreOrKeyIsMissing_TheJobGoesOnAndSaysSo(string store, string missing)
    {
        using TempFolder folder = new();
        ProcessResult result = Run(folder, store, key: "");

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.IsFalse(File.Exists(folder.Combine("calls.txt")));
        Assert.Contains(missing, File.ReadAllText(folder.Combine("summary.md")));
    }

    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The callers do not run on Windows.")]
    private static ProcessResult Run(TempFolder folder, string store, string key, params string[] selection)
    {
        ProcessRunner.Require("jq");
        File.SetUnixFileMode(folder.Write("bin/dotnet", Dotnet.Replace("\r\n", "\n", StringComparison.Ordinal)), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _ = folder.Write($"store/aa/{s_open}", "open");
        _ = folder.Write($"store/bb/{s_closed}", "closed");
        _ = folder.Write($"store/cc/{s_hostile}", "hostile");
        _ = folder.Write("checkout/corpus/manifest/hostile.json", $$"""{"group":"hostile","entries":[{"sha256":"{{s_hostile}}","redistributable":false}]}""");
        _ = folder.Write("checkout/corpus/manifest/group.json", $$"""{"group":"group","entries":[{"sha256":"{{s_open}}","redistributable":true},{"sha256":"{{s_closed}}","redistributable":false}]}""");
        _ = Directory.CreateDirectory(folder.Combine("temp"));
        foreach (string[] arguments in new string[][]
        {
            ["init", "--quiet", "--initial-branch=main"],
            ["add", "."],
            ["-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "store"],
            ["config", "uploadpack.allowFilter", "true"],
        })
        {
            ProcessResult git = ProcessRunner.Run("git", arguments, folder.Combine("store"), timeoutSeconds: 60);
            Assert.AreEqual(0, git.ExitCode, git.AllOutput);
        }

        var environment = new Dictionary<string, string?>
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["TMPDIR"] = folder.Combine("temp"),
            ["GITHUB_STEP_SUMMARY"] = folder.Combine("summary.md"),
            ["POWERSHARP_CORPUS_STORE"] = store,
            ["CORPUS_STORE_KEY"] = key,
        };
        return ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "fetch-public-corpus.sh"), .. selection], folder.Combine("checkout"), environment, timeoutSeconds: 60);
    }
}
