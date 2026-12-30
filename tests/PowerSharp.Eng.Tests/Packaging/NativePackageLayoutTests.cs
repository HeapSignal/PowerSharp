// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Eng.Native;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.07.06, T26.16.04 (FR-PLT-047, FR-NAT-214): the package PowerSharp.Rendering.Native has the library of every RID that a release builds and nothing that belongs to no RID, or it has none at all
/// and says so. A pack without libraries has to ask for that.
/// </summary>
[TestClass]
public sealed class NativePackageLayoutTests
{
    private const string Project = "src/PowerSharp.Rendering.Native/PowerSharp.Rendering.Native.csproj";

    [TestMethod]
    public void EveryLibraryOfARelease_Passes()
    {
        Assert.HasCount(21, PackageFixture.ReleasedNativeRids.ToList());

        Assert.IsEmpty(Verify(PackageFixture.Native()));
        Assert.IsEmpty(Verify(PackageFixture.Native().Add("runtimes/browser-wasm/native/libpowersharp_render.a").Add("buildTransitive/net10.0/PowerSharp.Rendering.Native.props")));
    }

    [TestMethod]
    public void NoLibrary_IsThePackageOfALocalBuild()
    {
        Assert.IsEmpty(Verify(Managed().Add("THIRD-PARTY-NOTICES.txt")));

        // T26.16.02: the notices are always in the package.
        PackageFinding finding = Assert.ContainsSingle(Verify(Managed()));
        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
        Assert.Contains("THIRD-PARTY-NOTICES.txt", finding.Message);
    }

    [TestMethod]
    public void AMissingLibrary_IsOneFinding()
    {
        foreach (NativeRid rid in PackageFixture.ReleasedNativeRids)
        {
            string file = PackageFixture.NativeLibrary(rid);

            PackageFinding finding = Assert.ContainsSingle(Verify(PackageFixture.Native().Without(file)), rid.Rid);

            Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
            Assert.Contains(file, finding.Message);
        }
    }

    [TestMethod]
    public void TheSbomOfTheLibraries_IsNeeded()
    {
        PackageFinding finding = Assert.ContainsSingle(Verify(PackageFixture.Native().Without("native.spdx.json")));

        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
        Assert.Contains("native.spdx.json", finding.Message);
    }

    [TestMethod]
    [DataRow("runtimes/linux-riscv64/native/libpowersharp_render.so", DisplayName = "a RID that is not released")]
    [DataRow("runtimes/linux-x64/native/libpowersharp_render.so.debug", DisplayName = "a symbol file")]
    [DataRow("runtimes/linux-x64/native/powersharp_render.dll", DisplayName = "the library of another system")]
    [DataRow("runtimes/linux-x64/libpowersharp_render.so", DisplayName = "another folder of the RID")]
    [DataRow("native/libpowersharp_render.so", DisplayName = "another folder")]
    public void AFileThatNoReleaseHas_IsOneFinding(string file)
    {
        PackageFinding finding = Assert.ContainsSingle(Verify(PackageFixture.Native().Add(file)));

        Assert.AreEqual(PackageFindingKind.UnexpectedFile, finding.Kind);
        Assert.Contains(file, finding.Message);
    }

    [TestMethod]
    public void APackWithoutLibraries_HasToBeAskedFor()
    {
        XElement project = XDocument.Load(RepoPaths.Combine(Project)).Root!;
        XElement check = project.Elements("Target").Single(static target => (string?)target.Attribute("Name") == "PowerSharpCheckNativeAssets");
        XElement error = check.Elements("Error").Single(static element => (string?)element.Attribute("Code") == "PSPACK006");

        Assert.IsNull(check.Attribute("Condition"));
        Assert.AreEqual("GenerateNuspec", (string?)check.Attribute("BeforeTargets"));
        Assert.AreEqual("'$(PowerSharpNativeAssets)' == '' and '$(AllowManagedOnlyNativePackage)' != 'true'", (string?)error.Attribute("Condition"));
    }

    [TestMethod]
    [DataRow(null, "Bindings to the optional Rust rendering core of PowerSharp.", DisplayName = "with the libraries")]
    [DataRow("true", "managed-only", DisplayName = "without them")]
    public void TheDescription_SaysWhetherThePackageIsManagedOnly(string? allowed, string expected)
    {
        ProcessResult result = ProcessRunner.Dotnet(["msbuild", RepoPaths.Combine(Project), "-nologo", "-getProperty:Description", .. allowed is null ? Array.Empty<string>() : ["-p:AllowManagedOnlyNativePackage=" + allowed]], RepoPaths.Root);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.Contains(expected, result.StandardOutput);
        Assert.AreEqual(allowed is not null, result.StandardOutput.Contains("managed-only", StringComparison.Ordinal));
    }

    /// <summary>T26.16.03, FR-NAT-213: the workflow that a release calls builds each of its libraries, and compares two more builds of it before anything is signed.</summary>
    [TestMethod]
    public void EveryLibraryOfARelease_IsBuiltAndBuiltTwiceByTheWorkflow()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "native.yml")).ReplaceLineEndings("\n");
        string matrix = workflow[workflow.IndexOf("\n  build:\n", StringComparison.Ordinal)..workflow.IndexOf("\n  build-android:\n", StringComparison.Ordinal)];
        foreach (NativeRid rid in PackageFixture.ReleasedNativeRids)
        {
            string loops = string.Join('\n', workflow.Split("for rid in ").Skip(1).Select(static loop => loop[..loop.IndexOf("done\n", StringComparison.Ordinal)]).Where(loop => loop[..loop.IndexOf(';')].Split(' ').Contains(rid.Rid)));
            string commands = matrix.Contains("rid: " + rid.Rid + "\n", StringComparison.Ordinal) ? matrix : loops;

            Assert.Contains("cargo xtask build --rid", commands, rid.Rid);
            Assert.Contains("cargo xtask repro-check --rid", commands, rid.Rid);
        }
    }

    /// <summary>T26.16.04, FR-NAT-215: the symbol files are files of the release and not of the package.</summary>
    [TestMethod]
    public void ARelease_PublishesTheSymbolFiles()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "release.yml"));

        Assert.Contains("--symbols ../artifacts/native-symbols", workflow);
        Assert.Contains("name: release-native-symbols", workflow);
        Assert.Contains("release-{packages,native-symbols,", workflow);
        Assert.DoesNotContain("AllowManagedOnlyNativePackage", workflow, "a release without the libraries has to fail");
    }

    private static IReadOnlyList<PackageFinding> Verify(PackageFixture package)
    {
        using TempFolder folder = new();
        package.WriteTo(folder.Path);
        return [.. new PackageVerifier(PackageLayouts.Load(RepoPaths.Combine("eng", "package-layouts.json")), AllowListFactory.Real()).VerifyFolder(folder.Path).Findings];
    }

    private static PackageFixture Managed()
    {
        return PackageFixture.Library("PowerSharp.Rendering.Native").Add("buildTransitive/PowerSharp.Rendering.Native.targets");
    }
}
