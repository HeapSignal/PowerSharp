// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>The lock files of the programs of a release (eng/McpBinaries.targets, eng/release/AgentServerArchive.proj): a program has the packages of its project and no others, except the compiler and the tool for its SBOM.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-141")]
public sealed class BinaryLockTests
{
    [TestMethod]
    [DataRow("src/PowerSharp.Mcp.Tool", "eng/mcp-binaries", true)]
    [DataRow("src/PowerSharp.Cli", "eng/cli-binaries", true)]
    [DataRow("apps/agent-server", "eng/release/agent-server", false)]
    public void LockFiles_HaveThePackagesOfTheProject(string project, string folder, bool trimmed)
    {
        string root = ClientDocumentationTests.RepositoryRoot();
        Dictionary<string, string> tool = Packages(Path.Combine(root, project, "packages.lock.json"));
        string[] files = Directory.GetFiles(Path.Combine(root, folder), "*.lock.json");
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            Dictionary<string, string> binary = Packages(file);
            foreach ((string package, string locked) in binary)
            {
                if (!IsCompiler(package) && (package != "Microsoft.Sbom.Targets" || tool.ContainsKey(package)))
                {
                    Assert.AreEqual(tool.GetValueOrDefault(package), locked, Path.GetFileName(file) + ": " + package + ". The targets of the program say how to write the file again.");
                }
            }

            IEnumerable<string> expected = tool.Keys.Where(package => !IsCompiler(package) && (trimmed || package != "Microsoft.NET.ILLink.Tasks"));
            Assert.IsEmpty(expected.Except(binary.Keys, StringComparer.Ordinal), Path.GetFileName(file));
        }
    }

    private static bool IsCompiler(string package)
    {
        return package.Contains("ILCompiler", StringComparison.Ordinal);
    }

    // The part of the runtime identifier repeats packages with what they resolve to there, so each package is taken once.
    private static Dictionary<string, string> Packages(string file)
    {
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty target in JsonElement.Parse(File.ReadAllText(file)).GetProperty("dependencies").EnumerateObject())
        {
            foreach (JsonProperty package in target.Value.EnumerateObject())
            {
                if (package.Value.TryGetProperty("resolved", out JsonElement version))
                {
                    packages[package.Name] = version.GetString() + " " + package.Value.GetProperty("contentHash").GetString();
                }
            }
        }

        return packages;
    }
}
