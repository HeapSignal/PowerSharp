// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>
/// Every P0 and P1 layout with all cases of its oracle file. With the environment variable <c>POWERSHARP_ORACLE_REPORTS</c>, which the nightly workflow sets, each
/// layout writes a report into that folder: the cases that differ from PowerPoint, with a line for each shape and value (T18.28.02).
/// </summary>
[TestClass]
[Requirement("TR-SMA-005")]
[Requirement("FR-SMA-186")]
public sealed class SubsetOracleTests
{
    private const string FolderVariable = "POWERSHARP_ORACLE_REPORTS";

    public static IEnumerable<object[]> Files
    {
        get
        {
            using var table = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/layouts.json")));
            HashSet<string> layouts = [.. table.RootElement.GetProperty("layouts").EnumerateArray()
                .Where(static layout => layout.GetProperty("priority").GetString() is "P0" or "P1").Select(static layout => layout.GetProperty("member").GetString()!)];
            return [.. Directory.GetFiles(RepositoryFiles.Path("corpus/smartart/oracle"), "*.json", SearchOption.AllDirectories)
                .Where(file => layouts.Contains(Path.GetFileNameWithoutExtension(file)))
                .Select(static file => new object[] { Path.GetFileName(Path.GetDirectoryName(file))!, Enum.Parse<SmartArtLayout>(Path.GetFileNameWithoutExtension(file)) })
                .OrderBy(static row => row[1].ToString(), StringComparer.Ordinal)];
        }
    }

    [TestMethod]
    public void Files_AreThoseOfAllLayoutsOfTheSubset()
    {
        using var table = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/layouts.json")));
        string[] layouts = [.. table.RootElement.GetProperty("layouts").EnumerateArray()
            .Where(static layout => layout.GetProperty("priority").GetString() is "P0" or "P1").Select(static layout => layout.GetProperty("member").GetString()!).Order(StringComparer.Ordinal)];
        Assert.AreSequenceEqual(layouts, Files.Select(static row => row[1].ToString()!).ToArray());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    public void Layout_HasThePlacesOfPowerPointInEveryCase(string family, SmartArtLayout layout)
    {
        if (!Library.LayoutOracle.HasFont)
        {
            WriteReport(layout, "Not compared: this computer does not have Calibri, the font of the oracle.");
            Assert.Inconclusive("The oracle holds for Calibri, which this computer does not have.");
        }

        (string Name, OracleReport Report)[] cases = [.. Library.LayoutOracle.Cases(family, layout.ToString()).Select(row => ((string)row[0], Library.LayoutOracle.CheckPositions(family, layout, (string)row[0])))];
        string report = Describe(cases);
        WriteReport(layout, report);
        Assert.IsTrue(cases.All(static test => test.Report.Passes), report);
    }

    [TestMethod]
    public void Report_NamesTheCaseAndTheShape()
    {
        var wrong = new OracleReport(1_000_000);
        wrong.CheckBounds("shape 2 (node1)", "left", 100_000, 250_000);
        wrong.CheckFont("shape 2 (node1)", "font size", 20, 20);

        string report = Describe([("n1", new OracleReport(1_000_000)), ("n3", wrong)]);

        Assert.StartsWith("1 of 2 cases are within the tolerances.", report);
        Assert.Contains("n3: 1 differences", report);
        Assert.Contains("shape 2 (node1): left is 250000 and should be 100000", report);
        Assert.DoesNotContain("n1:", report);
    }

    private static string Describe((string Name, OracleReport Report)[] cases)
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{cases.Count(static test => test.Report.Passes)} of {cases.Length} cases are within the tolerances.");
        foreach ((string name, OracleReport report) in cases.Where(static test => !test.Report.Passes))
        {
            _ = text.AppendLine().AppendLine().Append(name).Append(": ").Append(report);
        }

        return text.ToString();
    }

    private static void WriteReport(SmartArtLayout layout, string report)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder)
        {
            _ = Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, layout + ".txt"), report + "\n");
        }
    }
}
