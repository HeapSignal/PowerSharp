// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The layouts of the 1.0 subset are there and verified (T18.14.04, spec 18 section 3.8).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class SubsetCompletionTests
{
    private static readonly SmartArtLayout[] s_p0 =
    [
        SmartArtLayout.BasicBlockList, SmartArtLayout.VerticalBulletList, SmartArtLayout.BasicProcess, SmartArtLayout.BasicChevronProcess, SmartArtLayout.BasicCycle,
        SmartArtLayout.OrganizationChart, SmartArtLayout.Hierarchy, SmartArtLayout.BasicVenn, SmartArtLayout.BasicPyramid, SmartArtLayout.BasicMatrix,
    ];

    private static readonly SmartArtLayout[] s_p1 =
    [
        SmartArtLayout.HorizontalBulletList, SmartArtLayout.StackedList, SmartArtLayout.VerticalBoxList, SmartArtLayout.LinedList, SmartArtLayout.TableList, SmartArtLayout.AccentProcess,
        SmartArtLayout.ContinuousBlockProcess, SmartArtLayout.StepUpProcess, SmartArtLayout.BasicBendingProcess, SmartArtLayout.VerticalProcess, SmartArtLayout.BasicTimeline,
        SmartArtLayout.TextCycle, SmartArtLayout.BasicRadial, SmartArtLayout.NameAndTitleOrganizationChart, SmartArtLayout.HorizontalHierarchy, SmartArtLayout.HierarchyList,
        SmartArtLayout.LinearVenn, SmartArtLayout.BasicTarget, SmartArtLayout.TitledMatrix, SmartArtLayout.InvertedPyramid, SmartArtLayout.PictureCaptionList, SmartArtLayout.CaptionedPictures,
    ];

    [TestMethod]
    public void LayoutsOfTheSubset_HaveAVerifiedDefinition()
    {
        Assert.HasCount(10, s_p0);
        Assert.HasCount(22, s_p1);
        Dictionary<string, (string? Priority, string? Definition, string? Status)> rows = ReadTable();
        foreach (SmartArtLayout layout in s_p0.Concat(s_p1))
        {
            string name = layout.ToString();
            Assert.AreEqual((s_p0.Contains(layout) ? "P0" : "P1", "Layouts/" + name + ".xml", "verified"), rows[name], name);
            Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetLayout(layout, out LayoutDefinition? definition), name);
            Assert.IsNotNull(definition.Root, name);
        }

        Assert.AreEqual(32, rows.Values.Count(static row => row.Priority is "P0" or "P1"));
    }

    [TestMethod]
    public void IsAvailable_HoldsForExactlyTheAuthoredLayouts()
    {
        Dictionary<string, (string? Priority, string? Definition, string? Status)> rows = ReadTable();
        foreach (SmartArtLayoutInfo info in SmartArtLibrary.BuiltIn.Layouts)
        {
            Assert.AreEqual(rows[info.Layout.ToString()].Definition is not null, info.IsAvailable, info.Layout.ToString());
        }
    }

    private static Dictionary<string, (string? Priority, string? Definition, string? Status)> ReadTable()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/layouts.json")));
        return document.RootElement.GetProperty("layouts").EnumerateArray().ToDictionary(
            static row => row.GetProperty("member").GetString()!,
            static row => (row.GetProperty("priority").GetString(), row.GetProperty("definition").GetString(), row.GetProperty("status").GetString()),
            StringComparer.Ordinal);
    }
}
