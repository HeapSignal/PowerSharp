// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Release;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Release;

/// <summary>T36.22.02, T35.12.06, NFR-TST-009 and TR-NFR-007: the statement behind a verified attestation, and the gate over the release files.</summary>
[TestClass]
public sealed class ProvenanceTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private static string Attestation(string sha256, string repository = "owner/repo", string runner = "github-hosted", string predicate = ReleaseProvenance.PredicateType)
    {
        return $$$"""
            [{"attestation":{},"verificationResult":{
              "statement":{"_type":"https://in-toto.io/Statement/v1","subject":[{"name":"other","digest":{"sha256":"00"}},{"name":"a","digest":{"sha256":"{{{sha256}}}"}}],
                "predicateType":"{{{predicate}}}","predicate":{"runDetails":{"builder":{"id":"https://github.com/{{{repository}}}/.github/workflows/_attest.yml@refs/tags/v1.0.0"} } } },
              "signature":{"certificate":{"runnerEnvironment":"{{{runner}}}","sourceRepositoryDigest":"{{{Commit}}}"} } } }]
            """;
    }

    [TestMethod]
    public void Problem_NamesWhatDoesNotHold()
    {
        ProvenanceExpectation expected = new("owner/repo", Commit);

        Assert.IsNull(ReleaseProvenance.Problem(Attestation("ab"), "ab", expected));
        Assert.IsNull(ReleaseProvenance.Problem(Attestation("ab"), "ab", expected with { Commit = null }));
        StringAssert.Contains(ReleaseProvenance.Problem(Attestation("ab"), "cd", expected), "checksum", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseProvenance.Problem(Attestation("ab", repository: "owner/repo2"), "ab", expected), "builder", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseProvenance.Problem(Attestation("ab", runner: "self-hosted"), "ab", expected), "Build Level 2", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseProvenance.Problem(Attestation("ab", predicate: "https://example.com"), "ab", expected), "no SLSA provenance", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseProvenance.Problem(Attestation("ab"), "ab", expected with { Commit = "ff" }), "commit", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseProvenance.Problem("[]", "ab", expected), "no attestation", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_RefusesATamperedFile()
    {
        using TempFolder folder = new();
        string file = folder.Write("a.nupkg", "content");
        string attested = Attestation(Checksums.Sha256(file));
        VerifyProvenanceCommand command = new((program, arguments) =>
        {
            Assert.AreEqual("gh", program);
            CollectionAssert.Contains(arguments.ToArray(), file);
            return new ToolResult(0, attested, string.Empty);
        });
        string[] arguments = [folder.Path, "--repository", "owner/repo", "--commit", Commit];

        Assert.AreEqual(0, command.Run(arguments, TextWriter.Null, TextWriter.Null));

        File.AppendAllText(file, "!");
        using StringWriter output = new();
        Assert.AreEqual(1, command.Run(arguments, output, TextWriter.Null));
        StringAssert.Contains(output.ToString(), "::error::The provenance of a.nupkg is refused", StringComparison.Ordinal);

        Assert.AreEqual(1, new VerifyProvenanceCommand(static (_, _) => new ToolResult(1, string.Empty, "no attestations found")).Run(arguments, TextWriter.Null, TextWriter.Null));
    }

    [TestMethod]
    public void Validate_NamesWhatIsSkippedAndRefusesWhatIsMissing()
    {
        using TempFolder folder = new();
        using TempFolder other = new();
        const string Bom = """{"bomFormat":"CycloneDX","specVersion":"1.6","version":1}""";
        folder.Write("a.nupkg", "content");
        folder.Write("a.cdx.json", Bom);
        folder.Write("a.spdx.json", Bom);
        File.WriteAllText(folder.Combine(Checksums.FileName), Checksums.Create(folder.Path));
        string scorecard = other.Write("scorecard.json", """{"score":8.25,"repo":{"name":"x","commit":"abc"}}""");
        string report = other.Combine("report.md");
        string[] lists = ["--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json"), "--npm-allowlist", RepoPaths.Combine("apps", "web", "policy", "allowlist.json")];
        ReleaseValidateCommand command = new(static (_, _) => new ToolResult(1, "NU3004: not signed", string.Empty));

        Assert.AreEqual(0, command.Run([folder.Path, "--signing", "unsigned", "--scorecard", scorecard, "--report", report, .. lists], TextWriter.Null, TextWriter.Null));
        string text = File.ReadAllText(report);
        StringAssert.Contains(text, "| Signatures | skipped: the release is unsigned", StringComparison.Ordinal);
        StringAssert.Contains(text, "| Provenance | skipped: no attestations were made |", StringComparison.Ordinal);
        StringAssert.Contains(text, "| OpenSSF Scorecard | 8.3 of 10 for commit abc", StringComparison.Ordinal);

        Assert.AreEqual(1, command.Run([folder.Path, "--signing", "signed", .. lists], TextWriter.Null, TextWriter.Null));
        Assert.AreEqual(1, command.Run([folder.Path, "--signing", "unsigned", "--repository", "owner/repo", .. lists], TextWriter.Null, TextWriter.Null));

        folder.Write("tool-1.0.0-linux-x64.tar.gz", "x");
        folder.Write("powersharp-native-symbols-linux-x64-abc.zip", "x");
        using StringWriter output = new();
        Assert.AreEqual(1, command.Run([folder.Path, "--signing", "unsigned", .. lists], output, TextWriter.Null));
        StringAssert.Contains(output.ToString(), "tool-1.0.0-linux-x64.tar.gz has no SBOM tool-1.0.0-linux-x64.spdx.json", StringComparison.Ordinal);
        StringAssert.Contains(output.ToString(), "tool-1.0.0-linux-x64.tar.gz is not listed", StringComparison.Ordinal);
        Assert.DoesNotContain("powersharp-native-symbols-linux-x64-abc.zip has no SBOM", output.ToString());
    }
}
