// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Eng.Build;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Build;

/// <summary>The parts of the test run (<c>eng/test-parts/*.slnf</c>): together they are the test projects of the solution, each one once, so that no project is left out of CI.</summary>
[TestClass]
public sealed class TestPartsTests
{
    private static readonly string[] s_extensions = ["TrxReport", "CrashDump", "HangDump"];

    [TestMethod]
    public void Parts_AreTheFilesOfTheFolder()
    {
        string[] files = [.. Directory.EnumerateFiles(RepoPaths.Combine("eng", "test-parts")).Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(BuildPlan.TestParts.Select(static part => part + ".slnf").ToArray(), files);
    }

    [TestMethod]
    public void EveryTestProjectOfTheSolution_IsInExactlyOnePart()
    {
        string[] expected = [.. XDocument.Load(RepoPaths.Combine("PowerSharp.slnx")).Descendants("Project")
            .Select(static project => (string)project.Attribute("Path")!)
            .Where(static path => IsTestProject(path))
            .Order(StringComparer.Ordinal)];

        string[] actual = [.. BuildPlan.TestParts.SelectMany(static part => Projects(part)).Order(StringComparer.Ordinal)];

        Assert.IsGreaterThan(40, expected.Length);
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', actual));
    }

    /// <summary>
    /// The TRX report and the dumps of crashes and hangs (FR-TST-011, FR-PLT-053) come from tests/Directory.Build.props. A test project in another folder has them only
    /// when it imports that file; the three that did not ran until the time limit of the whole job when a test hung, and left no dump.
    /// </summary>
    [TestMethod]
    public void EveryTestProject_ReportsAndLeavesDumps()
    {
        string[] projects = [.. BuildPlan.TestParts.SelectMany(static part => Projects(part))];

        string[] without = [.. projects.Where(static path =>
        {
            string packages = File.ReadAllText(RepoPaths.Combine([.. path.Split('/')[..^1], "packages.lock.json"]));
            return s_extensions.Any(name => !packages.Contains($"\"Microsoft.Testing.Extensions.{name}\"", StringComparison.Ordinal));
        })];

        Assert.IsEmpty(without, string.Join(", ", without));
    }

    private static bool IsTestProject(string path)
    {
        var file = XDocument.Load(RepoPaths.Combine(path.Split('/')));
        return (string?)file.Root!.Attribute("Sdk") == "MSTest.Sdk"
            && !file.Descendants("IsTestApplication").Any(static item => string.Equals(item.Value, "false", StringComparison.OrdinalIgnoreCase));
    }

    // The files have the separators of Windows, as Visual Studio writes them; MSBuild accepts these on every system and the other ones only elsewhere.
    private static IEnumerable<string> Projects(string part)
    {
        using var filter = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("eng", "test-parts", part + ".slnf")));
        JsonElement solution = filter.RootElement.GetProperty("solution");
        Assert.AreEqual("..\\..\\PowerSharp.slnx", solution.GetProperty("path").GetString(), part);
        return [.. solution.GetProperty("projects").EnumerateArray().Select(static project => project.GetString()!.Replace('\\', '/'))];
    }
}
