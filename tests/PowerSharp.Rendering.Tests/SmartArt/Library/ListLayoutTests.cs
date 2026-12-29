// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>The list layouts of the 1.0 subset (T18.12.01 to T18.12.03).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class ListLayoutTests
{
    public static IEnumerable<object[]> BasicBlockListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.BasicBlockList));

    [TestMethod]
    [DynamicData(nameof(BasicBlockListCases))]
    public void BasicBlockList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.BasicBlockList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicBlockListCases))]
    public void BasicBlockList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.BasicBlockList, name);
    }

    public static IEnumerable<object[]> VerticalBulletListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.VerticalBulletList));

    [TestMethod]
    [DynamicData(nameof(VerticalBulletListCases))]
    public void VerticalBulletList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.VerticalBulletList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(VerticalBulletListCases))]
    public void VerticalBulletList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.VerticalBulletList, name);
    }

    public static IEnumerable<object[]> HorizontalBulletListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.HorizontalBulletList));

    [TestMethod]
    [DynamicData(nameof(HorizontalBulletListCases))]
    public void HorizontalBulletList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.HorizontalBulletList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(HorizontalBulletListCases))]
    public void HorizontalBulletList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.HorizontalBulletList, name);
    }

    public static IEnumerable<object[]> StackedListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.StackedList));

    [TestMethod]
    [DynamicData(nameof(StackedListCases))]
    public void StackedList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.StackedList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(StackedListCases))]
    public void StackedList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.StackedList, name);
    }

    public static IEnumerable<object[]> VerticalBoxListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.VerticalBoxList));

    [TestMethod]
    [DynamicData(nameof(VerticalBoxListCases))]
    public void VerticalBoxList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.VerticalBoxList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(VerticalBoxListCases))]
    public void VerticalBoxList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.VerticalBoxList, name);
    }

    public static IEnumerable<object[]> LinedListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.LinedList));

    [TestMethod]
    [DynamicData(nameof(LinedListCases))]
    public void LinedList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.LinedList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(LinedListCases))]
    public void LinedList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.LinedList, name);
    }

    public static IEnumerable<object[]> TableListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.TableList));

    [TestMethod]
    [DynamicData(nameof(TableListCases))]
    public void TableList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.TableList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(TableListCases))]
    public void TableList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.TableList, name);
    }
}
