// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using PowerSharp.Conformance.External;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of <see cref="LibreOfficeRunner"/> and <see cref="LibreOfficeComparison"/> (T36.13.01, T36.13.02, FR-TST-340, FR-TST-341).</summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("FR-TST-340")]
public sealed class LibreOfficeRunnerTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-TST-341")]
    public async Task Version_IsNamed()
    {
        string version = await LibreOfficeRunner.Require().GetVersionAsync(TestContext.CancellationToken);

        TestContext.WriteLine(version);
        Assert.IsGreaterThanOrEqualTo(24, Version.Parse(version).Major);
    }

    [TestMethod]
    [DataRow("pdf", "%PDF-")]
    [DataRow("png", "\u0089PNG")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task BuilderMadeDeck_IsConverted(string format, string signature)
    {
        using var folder = new TestTempDirectory();
        string deck = folder.WriteAllBytes("deck.pptx", MinimalPptx.CreateBuilder().Build());

        LibreOfficeConversion result = await LibreOfficeRunner.Require().ConvertAsync(deck, format, folder.GetPath("out"), TestContext.CancellationToken);

        Assert.IsTrue(result.IsOpened, result.Message);
        Assert.IsTrue(result.IsConverted, result.Message);
        Assert.AreEqual(folder.GetPath("out", "deck." + format), result.OutputPath);
        Assert.StartsWith(signature, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(result.OutputPath!)));
    }

    // The control: LibreOffice ends without an error code for a file that it cannot load.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task DamagedDeck_IsNotOpened()
    {
        using var folder = new TestTempDirectory();
        byte[] deck = MinimalPptx.CreateBuilder().Build();
        string file = folder.WriteAllBytes("deck.pptx", deck[..(deck.Length / 2)]);

        LibreOfficeConversion result = await LibreOfficeRunner.Require().ConvertAsync(file, "pdf", folder.GetPath("out"), TestContext.CancellationToken);

        Assert.IsFalse(result.IsOpened);
        Assert.IsFalse(result.IsConverted);
        Assert.IsNull(result.OutputPath);
        Assert.DoesNotContain(folder.Path, result.Message!);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [UnsupportedOSPlatform("windows")]
    public async Task RunThatTakesTooLong_IsEnded()
    {
        using var folder = new TestTempDirectory();
        string script = folder.WriteAllText("soffice", "#!/bin/sh\nexec sleep 60\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var runner = new LibreOfficeRunner(script) { Timeout = TimeSpan.FromMilliseconds(200) };

        LibreOfficeConversion result = await runner.ConvertAsync(folder.WriteAllText("deck.odp", "x"), "pdf", folder.GetPath("out"), TestContext.CancellationToken);

        Assert.IsFalse(result.IsOpened);
        Assert.AreEqual("LibreOffice did not end in time.", result.Message);
    }

    [TestMethod]
    public async Task AnotherFormatOrAMissingFile_IsAMistakeOfTheCaller()
    {
        using var folder = new TestTempDirectory();
        var runner = new LibreOfficeRunner("soffice");

        _ = await Assert.ThrowsExactlyAsync<ArgumentException>(() => runner.ConvertAsync(folder.WriteAllText("a.odp", "x"), "docx", folder.Path));
        _ = await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => runner.ConvertAsync(folder.GetPath("b.odp"), "pdf", folder.Path));
    }

    [TestMethod]
    public void Log_HasAnErrorForAFileThatDoesNotOpen_AndOnlyNotesForPages()
    {
        var good = new LibreOfficeConversion(true, true, "x.pdf", null);
        var bad = new LibreOfficeConversion(false, false, null, "source file could not be loaded");
        LibreOfficeFile[] files =
        [
            new("team/a", "pptx", good, good, [new LibreOfficePage(1, 0.5, 0.4, 255)], null),
            new("team/b", "odp", bad, bad, [], null),
        ];

        SarifRun run = LibreOfficeComparison.ToSarif(files, "cross-check", "26.8.4.1");
        string json = SarifLog.Create(run).ToJson();

        Assert.HasCount(2, run.Results.Where(static result => result.RuleId == "PSH-LO-001" && result.Level == SarifLevel.Error));
        Assert.AreEqual(SarifLevel.Note, run.Results.Single(static result => result.RuleId == "PSH-LO-003").Level);
        Assert.Contains("\"ssim\": 0.5", json);
        Assert.Contains("26.8.4.1", json);
        Assert.Contains("| team/b | odp | **no** |", LibreOfficeComparison.ToMarkdown(files, "26.8.4.1"));
    }
}
