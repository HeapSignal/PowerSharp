// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Pyramid and Inverted Pyramid (T18.14.02).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class PyramidLayoutTests
{
    public static IEnumerable<object[]> BasicPyramidCases => LayoutOracle.Cases("pyramid", nameof(SmartArtLayout.BasicPyramid));

    [TestMethod]
    [DynamicData(nameof(BasicPyramidCases))]
    public void BasicPyramid_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("pyramid", SmartArtLayout.BasicPyramid, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicPyramidCases))]
    public void BasicPyramid_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("pyramid", SmartArtLayout.BasicPyramid, name);
    }

    public static IEnumerable<object[]> InvertedPyramidCases => LayoutOracle.Cases("pyramid", nameof(SmartArtLayout.InvertedPyramid));

    [TestMethod]
    [DynamicData(nameof(InvertedPyramidCases))]
    public void InvertedPyramid_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("pyramid", SmartArtLayout.InvertedPyramid, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(InvertedPyramidCases))]
    public void InvertedPyramid_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("pyramid", SmartArtLayout.InvertedPyramid, name);
    }
}
