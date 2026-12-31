// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Organization Chart, Name and Title Organization Chart and Picture Organization Chart with their branch styles and assistants (T18.13.03, T18.13.04, T18.16.04).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class OrgChartLayoutTests
{
    public static IEnumerable<object[]> OrganizationChartCases => LayoutOracle.Cases("orgchart", nameof(SmartArtLayout.OrganizationChart));

    [TestMethod]
    [DynamicData(nameof(OrganizationChartCases))]
    public void OrganizationChart_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("orgchart", SmartArtLayout.OrganizationChart, name);
        LayoutOracle.AssertPositions("orgchart", SmartArtLayout.OrganizationChart, name);
    }

    public static IEnumerable<object[]> NameAndTitleOrganizationChartCases => LayoutOracle.Cases("orgchart", nameof(SmartArtLayout.NameAndTitleOrganizationChart));

    [TestMethod]
    [DynamicData(nameof(NameAndTitleOrganizationChartCases))]
    public void NameAndTitleOrganizationChart_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("orgchart", SmartArtLayout.NameAndTitleOrganizationChart, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(NameAndTitleOrganizationChartCases))]
    public void NameAndTitleOrganizationChart_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("orgchart", SmartArtLayout.NameAndTitleOrganizationChart, name);
    }

    public static IEnumerable<object[]> PictureOrganizationChartCases => LayoutOracle.Cases("orgchart", nameof(SmartArtLayout.PictureOrganizationChart));

    [TestMethod]
    [Requirement("FR-SMA-096")]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(PictureOrganizationChartCases))]
    public void PictureOrganizationChart_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("orgchart", SmartArtLayout.PictureOrganizationChart, name);
        LayoutOracle.AssertPositions("orgchart", SmartArtLayout.PictureOrganizationChart, name);
    }
}
