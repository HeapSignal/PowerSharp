// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Matrix and Titled Matrix (T18.14.01).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class MatrixLayoutTests
{
    public static IEnumerable<object[]> BasicMatrixCases => LayoutOracle.Cases("matrix", nameof(SmartArtLayout.BasicMatrix));

    [TestMethod]
    [DynamicData(nameof(BasicMatrixCases))]
    public void BasicMatrix_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("matrix", SmartArtLayout.BasicMatrix, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicMatrixCases))]
    public void BasicMatrix_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("matrix", SmartArtLayout.BasicMatrix, name);
    }

    public static IEnumerable<object[]> TitledMatrixCases => LayoutOracle.Cases("matrix", nameof(SmartArtLayout.TitledMatrix));

    [TestMethod]
    [DynamicData(nameof(TitledMatrixCases))]
    public void TitledMatrix_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("matrix", SmartArtLayout.TitledMatrix, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(TitledMatrixCases))]
    public void TitledMatrix_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("matrix", SmartArtLayout.TitledMatrix, name);
    }
}
