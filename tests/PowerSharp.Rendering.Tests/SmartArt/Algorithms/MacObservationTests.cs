// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

/// <summary>
/// What the layouts of the 1.0 subset showed about the engine, each in a small definition of our own: spaces on a circle, sizes that follow a scaled height,
/// boxes with an aspect ratio, font sizes by the type of a point, hidden texts, levels without a text and lines that shrink with a chart.
/// </summary>
[TestClass]
[Requirement("FR-SMA-152")]
[Requirement("FR-SMA-173")]
[Requirement("FR-SMA-174")]
[Requirement("FR-SMA-177")]
public sealed class MacObservationTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/macos");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/macos", name);
    }
}
