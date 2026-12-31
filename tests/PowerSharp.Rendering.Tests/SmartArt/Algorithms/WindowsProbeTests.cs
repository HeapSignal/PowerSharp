// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

/// <summary>
/// Small definitions of our own whose drawings were recorded from PowerPoint for Windows (16.0.20729): connectors on a circle, sizes that a line shrinks, containers without a
/// size, rows in rows, the order in which shapes are drawn, space with a negative length, and text that more than one shape shows.
/// </summary>
[TestClass]
[Requirement("FR-SMA-152")]
[Requirement("FR-SMA-173")]
[Requirement("FR-SMA-174")]
[Requirement("FR-SMA-177")]
public sealed class WindowsProbeTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/windows");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/windows", name);
    }
}
