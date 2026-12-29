// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Venn, Linear Venn and Basic Target (T18.13.07).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class RelationshipLayoutTests
{
    public static IEnumerable<object[]> LinearVennCases => LayoutOracle.Cases("relationship", nameof(SmartArtLayout.LinearVenn));

    [TestMethod]
    [DynamicData(nameof(LinearVennCases))]
    public void LinearVenn_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("relationship", SmartArtLayout.LinearVenn, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(LinearVennCases))]
    public void LinearVenn_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("relationship", SmartArtLayout.LinearVenn, name);
    }

    public static IEnumerable<object[]> BasicVennCases => LayoutOracle.Cases("relationship", nameof(SmartArtLayout.BasicVenn));

    [TestMethod]
    [DynamicData(nameof(BasicVennCases))]
    public void BasicVenn_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("relationship", SmartArtLayout.BasicVenn, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicVennCases))]
    public void BasicVenn_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("relationship", SmartArtLayout.BasicVenn, name);
    }

    public static IEnumerable<object[]> BasicTargetCases => LayoutOracle.Cases("relationship", nameof(SmartArtLayout.BasicTarget));

    [TestMethod]
    [DynamicData(nameof(BasicTargetCases))]
    public void BasicTarget_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("relationship", SmartArtLayout.BasicTarget, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicTargetCases))]
    public void BasicTarget_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("relationship", SmartArtLayout.BasicTarget, name);
    }
}
