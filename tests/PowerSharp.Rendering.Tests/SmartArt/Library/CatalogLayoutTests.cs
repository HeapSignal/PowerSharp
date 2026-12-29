// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Every layout of the catalog with the status <c>verified</c> against the oracle file of its family (T18.15.01 to T18.16.08).</summary>
[TestClass]
[Requirement("FR-SMA-096")]
[Requirement("FR-SMA-097")]
public sealed class CatalogLayoutTests
{
    public static IEnumerable<object[]> VerifiedLayouts
    {
        get
        {
            var files = Directory.EnumerateFiles(RepositoryFiles.Path("corpus/smartart/oracle"), "*.json", SearchOption.AllDirectories)
                .ToDictionary(static file => Path.GetFileNameWithoutExtension(file), static file => Path.GetFileName(Path.GetDirectoryName(file)!), StringComparer.Ordinal);
            using var table = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/layouts.json")));
            return [.. table.RootElement.GetProperty("layouts").EnumerateArray()
                .Where(static row => row.GetProperty("status").GetString() == "verified")
                .Select(static row => row.GetProperty("member").GetString()!)
                .Select(member => new object[] { files.GetValueOrDefault(member, "none"), Enum.Parse<SmartArtLayout>(member) })];
        }
    }

    [TestMethod]
    [DynamicData(nameof(VerifiedLayouts))]
    public void VerifiedLayout_HasTheShapesOfPowerPoint(string family, SmartArtLayout layout)
    {
        foreach (string name in Names(family, layout))
        {
            LayoutOracle.Check(family, layout, name);
        }
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(VerifiedLayouts))]
    public void VerifiedLayout_HasThePlacesOfPowerPoint(string family, SmartArtLayout layout)
    {
        foreach (string name in Names(family, layout))
        {
            LayoutOracle.AssertPositions(family, layout, name);
        }
    }

    private static string[] Names(string family, SmartArtLayout layout)
    {
        return [.. LayoutOracle.Cases(family, layout.ToString()).Select(static test => (string)test[0])];
    }
}
