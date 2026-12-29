// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Hierarchy, Horizontal Hierarchy and Hierarchy List (T18.13.05, T18.13.06).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class HierarchyLayoutTests
{
    public static IEnumerable<object[]> HierarchyCases => LayoutOracle.Cases("hierarchy", nameof(SmartArtLayout.Hierarchy));

    [TestMethod]
    [DynamicData(nameof(HierarchyCases))]
    public void Hierarchy_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("hierarchy", SmartArtLayout.Hierarchy, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(HierarchyCases))]
    public void Hierarchy_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("hierarchy", SmartArtLayout.Hierarchy, name);
    }

    public static IEnumerable<object[]> HorizontalHierarchyCases => LayoutOracle.Cases("hierarchy", nameof(SmartArtLayout.HorizontalHierarchy));

    [TestMethod]
    [DynamicData(nameof(HorizontalHierarchyCases))]
    public void HorizontalHierarchy_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("hierarchy", SmartArtLayout.HorizontalHierarchy, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(HorizontalHierarchyCases))]
    public void HorizontalHierarchy_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("hierarchy", SmartArtLayout.HorizontalHierarchy, name);
    }

    public static IEnumerable<object[]> HierarchyListCases => LayoutOracle.Cases("hierarchy", nameof(SmartArtLayout.HierarchyList));

    [TestMethod]
    [DynamicData(nameof(HierarchyListCases))]
    public void HierarchyList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("hierarchy", SmartArtLayout.HierarchyList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(HierarchyListCases))]
    public void HierarchyList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("hierarchy", SmartArtLayout.HierarchyList, name);
    }
}
