// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>The process layouts of the 1.0 subset (T18.12.04 to T18.12.06).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class ProcessLayoutTests
{
    public static IEnumerable<object[]> BasicProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicProcess));

    [TestMethod]
    [DynamicData(nameof(BasicProcessCases))]
    public void BasicProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicProcessCases))]
    public void BasicProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicProcess, name);
    }

    public static IEnumerable<object[]> BasicChevronProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicChevronProcess));

    [TestMethod]
    [DynamicData(nameof(BasicChevronProcessCases))]
    public void BasicChevronProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicChevronProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicChevronProcessCases))]
    public void BasicChevronProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicChevronProcess, name);
    }

    public static IEnumerable<object[]> BasicTimelineCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicTimeline));

    [TestMethod]
    [DynamicData(nameof(BasicTimelineCases))]
    public void BasicTimeline_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicTimeline, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicTimelineCases))]
    public void BasicTimeline_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicTimeline, name);
    }

    public static IEnumerable<object[]> BasicBendingProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicBendingProcess));

    [TestMethod]
    [DynamicData(nameof(BasicBendingProcessCases))]
    public void BasicBendingProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicBendingProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicBendingProcessCases))]
    public void BasicBendingProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicBendingProcess, name);
    }

    public static IEnumerable<object[]> VerticalProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.VerticalProcess));

    [TestMethod]
    [DynamicData(nameof(VerticalProcessCases))]
    public void VerticalProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.VerticalProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(VerticalProcessCases))]
    public void VerticalProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.VerticalProcess, name);
    }

    public static IEnumerable<object[]> AccentProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.AccentProcess));

    [TestMethod]
    [DynamicData(nameof(AccentProcessCases))]
    public void AccentProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.AccentProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(AccentProcessCases))]
    public void AccentProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.AccentProcess, name);
    }

    public static IEnumerable<object[]> ContinuousBlockProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.ContinuousBlockProcess));

    [TestMethod]
    [DynamicData(nameof(ContinuousBlockProcessCases))]
    public void ContinuousBlockProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.ContinuousBlockProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(ContinuousBlockProcessCases))]
    public void ContinuousBlockProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.ContinuousBlockProcess, name);
    }

    public static IEnumerable<object[]> StepUpProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.StepUpProcess));

    [TestMethod]
    [DynamicData(nameof(StepUpProcessCases))]
    public void StepUpProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.StepUpProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(StepUpProcessCases))]
    public void StepUpProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.StepUpProcess, name);
    }
}
