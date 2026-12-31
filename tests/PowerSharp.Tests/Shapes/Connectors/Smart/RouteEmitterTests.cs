// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors.Smart;

/// <summary>Emission of a route (T09.25.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-189")]
public sealed class RouteEmitterTests
{
    private static readonly (long X, long Y)[] s_stairs = [(0, 0), (100_000, 0), (100_000, 100_000), (200_000, 100_000), (200_000, 200_000), (300_000, 200_000), (300_000, 300_000)];

    [TestMethod]
    [DataRow(2, PresetShape.BentConnector3)]
    [DataRow(3, PresetShape.BentConnector2)]
    [DataRow(4, PresetShape.BentConnector3)]
    [DataRow(5, PresetShape.BentConnector4)]
    [DataRow(6, PresetShape.BentConnector5)]
    public void UpToFourBends_AreABentConnector(int count, PresetShape preset)
    {
        ShapeGeometry geometry = RouteEmitter.Emit([.. s_stairs.Take(count)], RouteSide.Right)!.Value.Geometry;

        Assert.AreEqual(preset, ((PresetGeometry)geometry).Preset);
    }

    [TestMethod]
    public void OneBend_IsPlacedByItsEnds()
    {
        ShapePose pose = RouteEmitter.Emit([(0, 0), (100_000, 0), (100_000, 50_000)], RouteSide.Right)!.Value.Pose;

        Assert.AreEqual(new ShapePose(50_000, 25_000, 100_000, 50_000, Angle.Zero, false, false), pose);
    }

    [TestMethod]
    public void MoreBends_GiveNoConnector()
    {
        Assert.IsNull(RouteEmitter.Emit(s_stairs, RouteSide.Right), "PowerPoint repairs a slide with a connector of custom geometry.");
    }
}
