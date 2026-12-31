// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.06 (FR-PLT-048): what the real build produces passes <c>powersharp-eng verify-packages</c>. Fixture projects with the
/// names and the project files of the real packages (the real file of
/// PowerSharp.Generators, a library, a tool and the meta-package) are packed in a synthetic copy of the build
/// infrastructure (<see cref="SharedPacks"/>) and the folder of each is verified with the real eng/package-layouts.json and eng/dependency-allowlist.json. A project
/// with the name of the analyzer package but without its pack shape is rejected.
/// </summary>
[TestClass]
public sealed class PackageVerifierPackTests
{
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void ALibraryAndTheMetaPackage_PassTheVerifier()
    {
        (int exitCode, string output) = Verify(SharedPacks.Library);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 2 packages verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void TheRealAnalyzerProject_PassesTheVerifier()
    {
        (int exitCode, string output) = Verify(SharedPacks.Generators);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 1 package verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AnAnalyzerProjectWithoutThePackShape_IsRejected()
    {
        // The project has only a description and tags, so its assembly goes under lib/netstandard2.0.
        (int exitCode, string output) = Verify(SharedPacks.ShapelessAnalyzer);

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("missing-file: required file 'analyzers/dotnet/cs/PowerSharp.Generators.dll' is missing", output);
        Assert.Contains("unexpected-file: unexpected file 'lib/netstandard2.0/PowerSharp.Generators.dll'", output);
        Assert.Contains("metadata: a package of kind 'analyzer' must be a development dependency", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackage_PassesTheVerifierWithItsCommand()
    {
        (int exitCode, string output) = Verify(SharedPacks.Tool);

        Assert.AreEqual(0, exitCode, output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackageWithAnotherCommandName_IsRejected()
    {
        (int exitCode, string output) = Verify(SharedPacks.MisnamedTool);

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("tool: the tool command must be 'powersharp'", output);
    }

    private static (int ExitCode, string Output) Verify(string package)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new VerifyPackagesCommand().Run(
            [SharedPacks.Good.PackedFolder(package), "--layouts", RepoPaths.Combine("eng", "package-layouts.json"), "--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json")],
            output,
            error);
        return (exitCode, output + error.ToString());
    }
}
