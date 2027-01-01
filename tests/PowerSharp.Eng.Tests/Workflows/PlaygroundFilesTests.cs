// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/release/playground-files.sh</c> (T35.16.09, FR-PLT-074, ADR-0014) with folders in the place of the bucket: a build overwrites the one before, the files that the pages on the web
/// use stay until the next deployment, and nothing but <c>next</c> and the major versions is kept.
/// </summary>
[TestClass]
[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The tests do not run on Windows.")]
public sealed class PlaygroundFilesTests
{
    // Of the AWS command line what the script uses. An address s3://bucket/key is the file key in the folder bucket.
    private const string Aws = """
        #!/usr/bin/env bash
        set -euo pipefail
        shift 2
        what="$1 $2"; shift 2
        place() { case "$1" in s3://*) echo "$FAKE/bucket/${1#s3://files/}" ;; *) echo "$1" ;; esac; }
        case "$what" in
          "s3api list-objects-v2") mkdir -p "$FAKE/bucket"; cd "$FAKE/bucket"; find . -type f | sed 's#^\./##' ;;
          "s3 rm") echo "rm $1" >> "$FAKE/calls.txt"; rm -rf "$(place "$1")" ;;
          "s3 cp")
            from="$(place "$1")"; to="$(place "$2")"
            case "$2" in s3://*) echo "cp $2" >> "$FAKE/calls.txt" ;; esac
            if [[ -d "$from" ]]; then mkdir -p "$to"; cp "$from"/*.wasm "$to/"; else mkdir -p "$(dirname "$to")"; cp "$from" "$to"; fi ;;
          *) echo "unknown: $what" >&2; exit 1 ;;
        esac
        """;

    private const string Curl = """
        #!/usr/bin/env bash
        set -euo pipefail
        while [[ $# -gt 1 ]]; do
          case "$1" in --data) data="$2"; shift ;; --output) output="$2"; shift ;; --dump-header) headers="$2"; shift ;; --header|--retry) shift ;; esac
          shift
        done
        if [[ "$1" == https://api.cloudflare.com/* ]]; then echo "$1 $(cat) $data" >> "$FAKE/purged.txt"; echo '{}' > "$output"; exit 0; fi
        echo "access-control-allow-origin: https://site.example" > "$headers"
        path="${1#https://files.example/}"
        cp "$FAKE/bucket/${path%%\?*}" "$output"
        """;

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Build_OverwritesTheOneBeforeTheLast()
    {
        using TempFolder folder = new();

        Assert.AreEqual("https://files.example/playground/next/a/", Deploy(folder, "next", "one"));
        Assert.AreEqual("https://files.example/playground/next/b/", Deploy(folder, "next", "two"));
        Assert.AreEqual("one", Read(folder, "next/a/_framework/PowerSharp.wasm"), "The pages of the first build are on the web until the second one is deployed.");

        Assert.AreEqual("https://files.example/playground/next/a/", Deploy(folder, "next", "three"));
        Assert.AreEqual("three", Read(folder, "next/a/_framework/PowerSharp.wasm"));
        Assert.AreEqual("two", Read(folder, "next/b/_framework/PowerSharp.wasm"));
        Assert.AreEqual("next/a/_framework/PowerSharp.wasm next/a/references.zip next/b/_framework/PowerSharp.wasm next/b/references.zip next/current", Files(folder));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void BuildWithoutAChange_UploadsNothing()
    {
        using TempFolder folder = new();
        string first = Deploy(folder, "next", "one");
        File.Delete(folder.Combine("calls.txt"));

        Assert.AreEqual(first, Deploy(folder, "next", "one"));
        Assert.IsFalse(File.Exists(folder.Combine("calls.txt")));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Release_HasTheFolderOfItsMajorVersion_AndABuildOfMainLeavesItAlone()
    {
        using TempFolder folder = new();
        ProcessRunner.Require("jq");
        _ = folder.Write("site/versions.json", """["next","2","1"]""");

        Assert.AreEqual("https://files.example/playground/v2/a/", Deploy(folder, "latest", "release"));
        _ = Deploy(folder, "next", "one");
        _ = Deploy(folder, "next", "two");

        Assert.AreEqual("release", Read(folder, "v2/a/_framework/PowerSharp.wasm"));
    }

    /// <summary>The builds before 2027 had a folder each. The pages on the web may still use the last one when the first build comes that overwrites.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void FolderWithAHash_GoesWithTheSecondBuild()
    {
        using TempFolder folder = new();
        _ = folder.Write("bucket/playground/4964116a6b9ec2e5/references.zip", "old");
        _ = folder.Write("bucket/other/4964116a6b9ec2e5/file", "of somebody else");

        _ = Deploy(folder, "next", "one");
        Assert.IsTrue(File.Exists(folder.Combine("bucket/playground/4964116a6b9ec2e5/references.zip")));

        _ = Deploy(folder, "next", "one");
        Assert.IsFalse(Directory.Exists(folder.Combine("bucket/playground/4964116a6b9ec2e5")));
        Assert.IsTrue(File.Exists(folder.Combine("bucket/other/4964116a6b9ec2e5/file")));
    }

    /// <summary>What was overwritten or removed also leaves the cache in front of the bucket, and nothing else does.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void OverwrittenAndRemovedFolders_LeaveTheCache()
    {
        using TempFolder folder = new();
        _ = folder.Write("bucket/playground/4964116a6b9ec2e5/references.zip", "old");

        _ = Deploy(folder, "next", "one", purges: true);
        _ = Deploy(folder, "next", "two", purges: true);
        _ = Deploy(folder, "next", "two", purges: true);

        const string Call = "https://api.cloudflare.com/client/v4/zones/zone/purge_cache Authorization: Bearer token ";
        Assert.AreEqual(
            Call + """{"prefixes":["files.example/playground/next/a/"]}""" + "\n"
            + Call + """{"prefixes":["files.example/playground/next/b/","files.example/playground/4964116a6b9ec2e5/"]}""" + "\n",
            File.ReadAllText(folder.Combine("purged.txt")));
    }

    private static string Deploy(TempFolder folder, string name, string content, bool purges = false)
    {
        ProcessRunner.Require("node");
        foreach ((string program, string text) in new[] { ("aws", Aws), ("curl", Curl) })
        {
            File.SetUnixFileMode(folder.Write("bin/" + program, text.Replace("\r\n", "\n", StringComparison.Ordinal)), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string app = $"site/{name}/playground/app/";
        _ = folder.Write(app + "_framework/PowerSharp.wasm", content);
        _ = folder.Write(app + "_framework/dotnet.js", "script");
        _ = folder.Write(app + "references.zip", "references");
        _ = folder.Write(app + "worker.js", "worker");
        _ = folder.Write(app + "program.json", "{}");
        var environment = new Dictionary<string, string?>
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["FILES_URL"] = "https://files.example",
            ["SITE_ORIGIN"] = "https://site.example",
            ["R2_ACCOUNT_ID"] = "account",
            ["R2_BUCKET"] = "files",
            ["AWS_ACCESS_KEY_ID"] = "key",
            ["AWS_SECRET_ACCESS_KEY"] = "secret",
            ["CLOUDFLARE_API_TOKEN"] = purges ? "token" : "",
            ["CLOUDFLARE_ZONE_ID"] = purges ? "zone" : "",
        };
        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "release", "playground-files.sh"), folder.Combine("site")], folder.Path, environment, timeoutSeconds: 60);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.IsFalse(File.Exists(folder.Combine(app + "_framework/PowerSharp.wasm")), "The large files are not in the site.");
        Assert.IsTrue(File.Exists(folder.Combine(app + "_framework/dotnet.js")), "The scripts are.");
        using var list = JsonDocument.Parse(File.ReadAllText(folder.Combine(app + "program.json")));
        Assert.AreEqual(2, list.RootElement.GetProperty("integrity").EnumerateObject().Count());
        string from = list.RootElement.GetProperty("from").GetString()!;
        Directory.Delete(folder.Combine("site/" + name), recursive: true);
        return from;
    }

    private static string Read(TempFolder folder, string key)
    {
        return File.ReadAllText(folder.Combine("bucket/playground/" + key));
    }

    private static string Files(TempFolder folder)
    {
        string root = folder.Combine("bucket/playground");
        return string.Join(' ', Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')).Order(StringComparer.Ordinal));
    }
}
