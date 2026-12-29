// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Cycle, Text Cycle and Basic Radial (T18.13.01, T18.13.02).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class CycleLayoutTests
{
    public static IEnumerable<object[]> BasicCycleCases => LayoutOracle.Cases("cycle", nameof(SmartArtLayout.BasicCycle));

    [TestMethod]
    [DynamicData(nameof(BasicCycleCases))]
    public void BasicCycle_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("cycle", SmartArtLayout.BasicCycle, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicCycleCases))]
    public void BasicCycle_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("cycle", SmartArtLayout.BasicCycle, name);
    }

    public static IEnumerable<object[]> TextCycleCases => LayoutOracle.Cases("cycle", nameof(SmartArtLayout.TextCycle));

    [TestMethod]
    [DynamicData(nameof(TextCycleCases))]
    public void TextCycle_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("cycle", SmartArtLayout.TextCycle, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(TextCycleCases))]
    public void TextCycle_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("cycle", SmartArtLayout.TextCycle, name);
    }

    public static IEnumerable<object[]> BasicRadialCases => LayoutOracle.Cases("cycle", nameof(SmartArtLayout.BasicRadial));

    [TestMethod]
    [DynamicData(nameof(BasicRadialCases))]
    public void BasicRadial_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("cycle", SmartArtLayout.BasicRadial, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicRadialCases))]
    public void BasicRadial_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("cycle", SmartArtLayout.BasicRadial, name);
    }
}
