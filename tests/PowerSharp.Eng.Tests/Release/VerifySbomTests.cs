// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Sbom;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Release;

/// <summary>T36.22.01 and NFR-TST-008: an SBOM fits its schema and names nothing outside the allow-lists.</summary>
[TestClass]
public sealed class VerifySbomTests
{
    private static readonly Lazy<SbomAllowList> s_allowed = new(static () => new SbomAllowList(
        AllowList.Load(RepoPaths.Combine("eng", "dependency-allowlist.json")),
        SbomAllowList.ReadNpm(File.ReadAllText(RepoPaths.Combine("apps", "web", "policy", "allowlist.json")))));

    private static IReadOnlyList<string> Check(string json)
    {
        using var document = JsonDocument.Parse(json);
        return SbomCheck.Check(document.RootElement, s_allowed.Value);
    }

    private static string CycloneDx(params string[] purls)
    {
        string components = string.Join(",", purls.Select(static purl => $$"""{"type":"library","bom-ref":"{{purl}}","name":"x","version":"1","purl":"{{purl}}"}"""));
        return $$"""{"bomFormat":"CycloneDX","specVersion":"1.6","version":1,"components":[{{components}}]}""";
    }

    private static string Spdx(string version, string purl)
    {
        return $$"""
            {"spdxVersion":"{{version}}","dataLicense":"CC0-1.0","SPDXID":"SPDXRef-DOCUMENT","name":"x","documentNamespace":"https://example.com/x",
             "creationInfo":{"created":"2026-12-28T00:00:00Z","creators":["Tool: x"]},"documentDescribes":["SPDXRef-Root"],
             "packages":[
               {"name":"PowerSharp","SPDXID":"SPDXRef-Root","downloadLocation":"NOASSERTION","filesAnalyzed":false,"licenseConcluded":"NOASSERTION","licenseDeclared":"NOASSERTION","copyrightText":"NOASSERTION",
                "externalRefs":[{"referenceCategory":"PACKAGE-MANAGER","referenceType":"purl","referenceLocator":"pkg:swid/x/spdx.org/x@1.0.0?tag_id=1"}]},
               {"name":"x","SPDXID":"SPDXRef-1","downloadLocation":"NOASSERTION","filesAnalyzed":false,"licenseConcluded":"NOASSERTION","licenseDeclared":"NOASSERTION","copyrightText":"NOASSERTION",
                "externalRefs":[{"referenceCategory":"PACKAGE-MANAGER","referenceType":"purl","referenceLocator":"{{purl}}"}]}]}
            """;
    }

    [TestMethod]
    [DataRow("pkg:nuget/System.IO.Hashing@10.0.0")]
    [DataRow("pkg:nuget/PowerSharp.Text@1.0.0")]
    [DataRow("pkg:nuget/Microsoft.AspNetCore.App.Runtime.linux-x64@10.0.0")]
    [DataRow("pkg:nuget/Microsoft.NETCore.App.Runtime.NativeAOT.osx-arm64@10.0.0")]
    [DataRow("pkg:nuget/runtime.osx-arm64.Microsoft.DotNet.ILCompiler@10.0.0")]
    [DataRow("pkg:npm/svelte@5.0.0")]
    [DataRow("pkg:npm/%40jridgewell/remapping@2.0.0")]
    public void KnownComponent_IsAccepted(string purl)
    {
        Assert.IsEmpty(Check(CycloneDx(purl)));
    }

    [TestMethod]
    [DataRow("pkg:nuget/Newtonsoft.Json@13.0.3")]
    [DataRow("pkg:nuget/PowerSharpX@1.0.0")]
    [DataRow("pkg:nuget/Other.App.Runtime.linux-x64@1.0.0")]
    [DataRow("pkg:npm/left-pad@1.0.0")]
    [DataRow("pkg:pypi/x@1.0.0")]
    public void UnknownComponent_IsRefused(string purl)
    {
        StringAssert.Contains(Check(CycloneDx("pkg:nuget/System.IO.Hashing@10.0.0", purl)).Single(), purl, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Spdx_IsReadToo()
    {
        Assert.IsEmpty(Check(Spdx("SPDX-2.2", "pkg:nuget/System.IO.Hashing@10.0.0")));
        StringAssert.Contains(Check(Spdx("SPDX-2.2", "pkg:nuget/Newtonsoft.Json@13.0.3")).Single(), "Newtonsoft.Json", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("{\"bomFormat\":\"CycloneDX\",\"specVersion\":\"1.6\",\"version\":\"one\"}", "does not fit its schema")]
    [DataRow("{\"bomFormat\":\"CycloneDX\",\"specVersion\":\"1.6\",\"version\":1,\"components\":[{\"type\":\"library\",\"name\":\"x\"}]}", "without a package URL: x")]
    [DataRow("{\"name\":\"x\"}", "neither SPDX nor CycloneDX")]
    public void DamagedDocument_IsRefused(string json, string expected)
    {
        StringAssert.Contains(Check(json)[0], expected, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_RefusesAFolderWithoutSboms()
    {
        using TempFolder folder = new();
        string[] lists = ["--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json"), "--npm-allowlist", RepoPaths.Combine("apps", "web", "policy", "allowlist.json")];
        Assert.AreEqual(2, new VerifySbomCommand().Run([folder.Path, .. lists], TextWriter.Null, TextWriter.Null));

        folder.Write("a.cdx.json", CycloneDx("pkg:nuget/System.IO.Hashing@10.0.0"));
        Assert.AreEqual(0, new VerifySbomCommand().Run([folder.Path, .. lists], TextWriter.Null, TextWriter.Null));

        folder.Write("b.cdx.json", CycloneDx("pkg:nuget/Newtonsoft.Json@13.0.3"));
        Assert.AreEqual(1, new VerifySbomCommand().Run([folder.Path, .. lists], TextWriter.Null, TextWriter.Null));
    }

    [TestMethod]
    public void ArchiveSboms_HaveTheWebAppToo()
    {
        string app = """
            {"bomFormat":"CycloneDX","specVersion":"1.6","version":1,
             "metadata":{"component":{"type":"application","bom-ref":"pkg:npm/powersharp-web@1.0.0","name":"powersharp-web","version":"1.0.0","licenses":[{"license":{"id":"MIT"}}],"purl":"pkg:npm/powersharp-web@1.0.0"}},
             "components":[{"type":"library","bom-ref":"pkg:npm/%40jridgewell/remapping@2.0.0","group":"@jridgewell","name":"remapping","version":"2.0.0","licenses":[{"license":{"id":"MIT"}}],"purl":"pkg:npm/%40jridgewell/remapping@2.0.0"}],
             "dependencies":[{"ref":"pkg:npm/powersharp-web@1.0.0","dependsOn":["pkg:npm/%40jridgewell/remapping@2.0.0"]},{"ref":"pkg:npm/%40jridgewell/remapping@2.0.0","dependsOn":[]}]}
            """;
        JsonObject spdx = JsonNode.Parse(Spdx("SPDX-2.2", "pkg:nuget/System.IO.Hashing@10.0.0"))!.AsObject();
        spdx["relationships"] = new JsonArray();
        byte[] build = Encoding.UTF8.GetBytes(spdx.ToJsonString());

        (byte[] mergedSpdx, byte[] mergedCycloneDx) = ArchiveSbom.Create(build, Encoding.UTF8.GetBytes(app), packageFolder: null);

        Assert.IsEmpty(Check(Encoding.UTF8.GetString(mergedSpdx)));
        Assert.IsEmpty(Check(Encoding.UTF8.GetString(mergedCycloneDx)));
        JsonNode cycloneDx = JsonNode.Parse(mergedCycloneDx)!;
        string[] components = ["pkg:nuget/System.IO.Hashing@10.0.0", "pkg:npm/powersharp-web@1.0.0", "pkg:npm/%40jridgewell/remapping@2.0.0"];
        CollectionAssert.AreEquivalent(
            components,
            cycloneDx["components"]!.AsArray().Select(static node => (string)node!["purl"]!).ToArray());
        JsonNode package = JsonNode.Parse(mergedSpdx)!["packages"]!.AsArray().Single(static node => (string)node!["name"]! == "@jridgewell/remapping")!;
        Assert.AreEqual("MIT", (string)package["licenseDeclared"]!);
        Assert.HasCount(2, JsonNode.Parse(mergedSpdx)!["relationships"]!.AsArray());
        Assert.AreSame(build, ArchiveSbom.Create(build, npm: null, packageFolder: null).Spdx);
    }
}
