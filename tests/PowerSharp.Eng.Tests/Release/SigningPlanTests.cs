// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Release;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Release;

/// <summary>T02.08.03, T26.16.05, FR-PLT-073 and FR-NAT-216.</summary>
[TestClass]
public sealed class SigningPlanTests
{
    private static readonly SigningCertificate s_certificate = new("AA11", "BB22", "Developer ID Application: Test");

    [TestMethod]
    [DataRow(false, true, "D-005")]
    [DataRow(true, false, "no certificate")]
    public void WithoutDecisionOrCertificate_NothingIsSigned(bool decided, bool certificate, string reason)
    {
        var plan = SigningPlan.Create(SigningKind.Packages, ["a.nupkg"], decided, certificate ? s_certificate : null, "work");

        Assert.IsFalse(plan.Signs);
        Assert.IsEmpty(plan.Commands);
        StringAssert.Contains(plan.Reason, reason, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Packages_AreSignedWithATimestampAndVerified()
    {
        var plan = SigningPlan.Create(SigningKind.Packages, ["b.nupkg", "a.nupkg", "a.snupkg"], true, s_certificate, "work");

        CollectionAssert.AreEqual(
            new[]
            {
                "dotnet nuget sign a.nupkg b.nupkg --certificate-fingerprint BB22 --timestamper " + SigningPlan.Timestamper + " --overwrite",
                "dotnet nuget verify --all a.nupkg b.nupkg",
            },
            plan.Commands.Select(static command => command.ToString()).ToArray());
    }

    [TestMethod]
    public void Programs_AreFoundByTheirContent()
    {
        using TempFolder folder = new();
        byte[] machO = [0xCF, 0xFA, 0xED, 0xFE, 1, 2, 3];
        foreach ((string name, byte[] content) in new (string, byte[])[]
        {
            ("tool", machO), ("lib.dylib", machO), ("crate.o", machO), ("tool.exe", [(byte)'M', (byte)'Z', 0, 0]), ("lib.so", [0x7F, (byte)'E', (byte)'L', (byte)'F']), ("lib.a", "!<arch>\n"u8.ToArray()), ("LICENSE", "MIT"u8.ToArray()),
        })
        {
            File.WriteAllBytes(folder.Combine(name), content);
        }

        string[] files = Directory.GetFiles(folder.Path);
        var windows = SigningPlan.Create(SigningKind.Windows, files, true, s_certificate, "work");
        var macOs = SigningPlan.Create(SigningKind.MacOs, files, true, s_certificate, "work");

        string[] windowsFiles = ["tool.exe"];
        string[] macOsFiles = ["lib.dylib", "tool"];
        CollectionAssert.AreEqual(windowsFiles, windows.Files.Select(Path.GetFileName).ToArray());
        CollectionAssert.AreEqual(macOsFiles, macOs.Files.Select(Path.GetFileName).ToArray());
        StringAssert.StartsWith(windows.Commands[0].ToString(), "signtool sign /sha1 AA11 /fd SHA256 /tr ", StringComparison.Ordinal);
        StringAssert.StartsWith(windows.Commands[1].ToString(), "signtool verify /pa ", StringComparison.Ordinal);
        StringAssert.StartsWith(macOs.Commands[1].ToString(), "codesign --verify --strict ", StringComparison.Ordinal);
        Assert.AreEqual("notarytool", macOs.Commands[^1].Arguments[0]);
        Assert.IsFalse(SigningPlan.Create(SigningKind.Windows, [folder.Combine("LICENSE")], true, s_certificate, "work").Signs);
    }

    [TestMethod]
    public void Command_WithoutSecrets_ReportsUnsigned()
    {
        using TempFolder folder = new();
        folder.Write("files/a.nupkg", "");
        string decided = folder.Write("decided.md", "| D-005 | a | b | c | decided | | |\n");
        string pending = folder.Write("pending.md", "| D-005 | a | b | c | pending | | |\n");
        SignCommand command = new(static (_, _) => throw new InvalidOperationException("nothing may run"), static _ => null);

        foreach (string decisions in new[] { decided, pending })
        {
            using StringWriter output = new();
            Assert.AreEqual(0, command.Run(["packages", folder.Combine("files"), "--decisions", decisions], output, TextWriter.Null));
            StringAssert.Contains(output.ToString(), "::notice::Skipped signing (packages, 1 files)", StringComparison.Ordinal);
            StringAssert.EndsWith(output.ToString().TrimEnd(), "state=unsigned", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [DataRow("status: Accepted", 0, "state=signed")]
    [DataRow("status: Invalid", 1, "::error::xcrun failed")]
    public void Command_ReadsTheAnswerOfTheNotaryService(string answer, int expected, string line)
    {
        using TempFolder folder = new();
        File.WriteAllBytes(folder.Combine("tool"), [0xCF, 0xFA, 0xED, 0xFE]);
        using TempFolder other = new();
        string decided = other.Write("decided.md", "| D-005 | a | b | c | decided | | |\n");
        SignCommand command = new((program, _) => new ToolResult(0, program == "xcrun" ? answer + "\n" : string.Empty, string.Empty), static name => name == "APPLE_SIGNING_IDENTITY" ? "Test" : null);
        using StringWriter output = new();

        Assert.AreEqual(expected, command.Run(["macos", folder.Path, "--decisions", decided], output, TextWriter.Null));
        StringAssert.Contains(output.ToString(), line, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Verify_NeedsFilesAndTheirSignatures()
    {
        using TempFolder folder = new();
        folder.Write("LICENSE", "MIT");
        foreach ((int answer, int expected) in new[] { (0, 1), (0, 0), (1, 1) })
        {
            using StringWriter output = new();
            SignCommand command = new((program, arguments) => new ToolResult(answer, string.Empty, string.Empty), static _ => null);
            Assert.AreEqual(expected, command.Run(["macos", folder.Path, "--verify"], output, TextWriter.Null), output.ToString());
            File.WriteAllBytes(folder.Combine("lib.dylib"), [0xCF, 0xFA, 0xED, 0xFE]);
        }
    }
}
