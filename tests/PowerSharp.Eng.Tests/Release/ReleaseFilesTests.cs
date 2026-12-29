// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Tar;
using System.IO.Compression;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Release;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Release;

/// <summary>T02.08.04 and T02.08.06: archives, checksums and the packages to push.</summary>
[TestClass]
public sealed class ReleaseFilesTests
{
    private static readonly DateTimeOffset s_time = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Archive_ForUnix_KeepsTheProgramExecutableAndIsReproducible()
    {
        using TempFolder folder = new();
        folder.Write("in/tool", "program");
        folder.Write("in/LICENSE", "text");
        folder.Write("in/wwwroot/index.html", "page");
        Assert.AreEqual("tool-1.0.0-linux-x64.tar.gz", ReleaseArchive.FileName("tool", "1.0.0", "linux-x64"));

        ReleaseArchive.Write(folder.Combine("in"), folder.Combine("a.tar.gz"), s_time, ["tool"]);
        File.SetLastWriteTimeUtc(folder.Combine("in", "tool"), DateTime.UnixEpoch.AddYears(40));
        ReleaseArchive.Write(folder.Combine("in"), folder.Combine("b.tar.gz"), s_time, ["tool"]);

        CollectionAssert.AreEqual(File.ReadAllBytes(folder.Combine("a.tar.gz")), File.ReadAllBytes(folder.Combine("b.tar.gz")));
        using GZipStream gzip = new(File.OpenRead(folder.Combine("a.tar.gz")), CompressionMode.Decompress);
        using TarReader tar = new(gzip);
        List<string> entries = [];
        while (tar.GetNextEntry() is { } entry)
        {
            entries.Add($"{entry.Name} {(entry.Mode.HasFlag(UnixFileMode.OtherExecute) ? "x" : "-")} {entry.Uid} {entry.ModificationTime.ToUnixTimeSeconds() - s_time.ToUnixTimeSeconds()}");
        }

        string[] expected = ["LICENSE - 0 0", "tool x 0 0", "wwwroot/index.html - 0 0"];
        CollectionAssert.AreEqual(expected, entries);
    }

    [TestMethod]
    public void Archive_ForWindows_IsAZip()
    {
        using TempFolder folder = new();
        folder.Write("in/tool.exe", "program");
        string path = folder.Combine(ReleaseArchive.FileName("tool", "1.0.0", "win-x64"));

        ReleaseArchive.Write(folder.Combine("in"), path, s_time, ["tool"]);

        StringAssert.EndsWith(path, "tool-1.0.0-win-x64.zip", StringComparison.Ordinal);
        using ZipArchive zip = ZipFile.OpenRead(path);
        Assert.AreEqual("tool.exe", zip.Entries.Single().FullName);
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseArchive.Write(folder.Combine("in"), path, s_time, ["other"]));
    }

    [TestMethod]
    public void Checksums_FindEveryDifference()
    {
        using TempFolder folder = new();
        folder.Write("a.nupkg", "a");
        folder.Write("b.zip", "b");
        File.WriteAllText(folder.Combine(Checksums.FileName), Checksums.Create(folder.Path));
        Assert.IsEmpty(Checksums.Check(folder.Path));

        folder.Write("a.nupkg", "changed");
        File.Delete(folder.Combine("b.zip"));
        folder.Write("c.zip", "c");
        File.AppendAllText(folder.Combine(Checksums.FileName), "text\n");

        string[] problems = ["a.nupkg has another checksum", "b.zip is missing", "c.zip is not listed", "not a line of SHA256SUMS: 'text'"];
        CollectionAssert.AreEquivalent(
            problems,
            Checksums.Check(folder.Path).ToArray());
    }

    [TestMethod]
    public void Push_TakesEveryPackageOfTheReleaseAndNoOther()
    {
        var layouts = PackageLayouts.Load(RepoPaths.Combine("eng", "package-layouts.json"));
        using TempFolder folder = new();
        folder.Write("PowerSharp.1.0.0.nupkg", "");
        folder.Write("PowerSharp.1.0.0.snupkg", "");
        folder.Write("PowerSharp.All.1.0.0.nupkg", "");
        folder.Write("PowerSharp.SpecTool.1.0.0.nupkg", "");
        string[] projects = ["PowerSharp", "PowerSharp.All"];

        IReadOnlyList<(string Package, bool Symbols)> plan = ReleasePush.Plan(folder.Path, "1.0.0", layouts, projects.Contains);

        CollectionAssert.AreEqual(new[] { ("PowerSharp.1.0.0.nupkg", true), ("PowerSharp.All.1.0.0.nupkg", false) }, plan.Select(static entry => (Path.GetFileName(entry.Package), entry.Symbols)).ToArray());
        Assert.ThrowsExactly<InvalidDataException>(() => ReleasePush.Plan(folder.Path, "1.0.1", layouts, projects.Contains));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => ReleasePush.Plan(folder.Path, "1.0.0", layouts, static id => id is "PowerSharp.Text")).Message, "missing: PowerSharp.Text", StringComparison.Ordinal);
        folder.Write("Other.1.0.0.nupkg", "");
        Assert.ThrowsExactly<InvalidDataException>(() => ReleasePush.Plan(folder.Path, "1.0.0", layouts, projects.Contains));
    }

    [TestMethod]
    public void PushCommand_PushesNothingWhileADecisionIsOpenOrInADryRun()
    {
        using TempFolder folder = new();
        foreach (string id in PackageLayouts.Load(RepoPaths.Combine("eng", "package-layouts.json")).PackageIds)
        {
            folder.Write($"packages/{id}.1.0.0.nupkg", "");
        }

        string open = folder.Write("open.md", "| D-001 | a | b | c | decided | | |\n| D-011 | a | b | c | pending | | |\n");
        string approved = folder.Write("approved.md", "| D-001 | a | b | c | decided | | |\n| D-011 | a | b | c | approved | | |\n");
        List<string> pushed = [];
        ReleasePushCommand command = new((_, arguments) =>
        {
            pushed.Add(string.Join(' ', arguments));
            return new ToolResult(pushed.Count == 2 ? 1 : 0, "refused key-1", string.Empty);
        }, static _ => "key-1");
        using StringWriter output = new();
        string packages = folder.Combine("packages");

        Assert.AreEqual(0, command.Run([packages, "--version", "1.0.0", "--dry-run"], output, TextWriter.Null));
        Assert.Contains("would push PowerSharp.1.0.0.nupkg", output.ToString());
        Assert.AreEqual(1, command.Run([packages, "--version", "1.0.0", "--decisions", open], output, TextWriter.Null));
        Assert.IsEmpty(pushed);

        // The second push fails: nothing follows it, and the key is not in the log.
        Assert.AreEqual(1, command.Run([packages, "--version", "1.0.0", "--decisions", approved, "--source", "feed"], output, TextWriter.Null));
        Assert.HasCount(2, pushed);
        StringAssert.EndsWith(pushed[0], ".nupkg --source feed --api-key key-1 --skip-duplicate", StringComparison.Ordinal);
        Assert.DoesNotContain("key-1", output.ToString());
        Assert.AreEqual(2, new ReleasePushCommand(null, static _ => null).Run([packages, "--version", "1.0.0", "--decisions", approved], output, TextWriter.Null));
    }
}
