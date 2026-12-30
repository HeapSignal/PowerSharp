// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>The bevel of a front that a turned camera sees (T10.15.04), and the light that depends on where the viewer is.</summary>
[TestClass]
[Requirement("RR-FMT-037")]
public sealed class FrontBevelTests
{
    private static readonly LightRig3D s_rig = new(LightRigType.ThreePoint, LightRigDirection.Top, null);

    [TestMethod]
    public void ABevelNobodyDeclared_IsNotDrawn()
    {
        Assert.IsNull(FrontBevel.Create(Box(), Viewpoint.Parallel(new Vector2(5, 0), 10), null, new MaterialShading(PresetMaterial.Matte, s_rig), Vector2.One, CancellationToken.None));
    }

    /// <summary>The whole height of <c>cross</c> is that of the bevel, although its angles give less than a third of it.</summary>
    [TestMethod]
    [DataRow(BevelPreset.Cross, 1.0)]
    [DataRow(BevelPreset.Angle, 1.0)]
    public void AProfile_RisesByTheHeightOfTheBevel(BevelPreset preset, double share)
    {
        var bevel = new Bevel3D(Length.FromPoints(12), Length.FromPoints(8), preset);

        (float Inset, float Depth, double Rise, double Run)[] steps = BackBevel.GetSteps(bevel, 4)!;

        Assert.AreEqual(8 * share, steps[^1].Depth, 0.02);
        Assert.AreEqual(8 * share, BackBevel.GetHeight(bevel), 0.02);
        Assert.AreEqual(12, steps[^1].Inset, 1e-4);
        Assert.AreEqual(preset == BevelPreset.Cross ? 1 : 0, steps.Count(static step => step.Run == 0));
    }

    /// <summary>Seen from behind, a surface that looks at the viewer looks away from the front, and has the light that falls there.</summary>
    [TestMethod]
    public void FromBehind_TheLightsOfTheOtherSideCount()
    {
        var front = new MaterialShading(PresetMaterial.Matte, s_rig);
        var behind = new MaterialShading(PresetMaterial.Matte, s_rig, isBehind: true);

        Assert.AreEqual(front.Shade(0, 0, -1), behind.Facing);
        Assert.IsLessThan(front.Facing.Factor.X, behind.Facing.Factor.X);
        Assert.AreEqual(front.Shade(1, 0, 0), behind.Shade(1, 0, 0));
    }

    /// <summary>Highlights are where the viewer sees them; the light on a matte surface is the same from everywhere.</summary>
    [TestMethod]
    public void AHighlight_MovesWithTheViewer()
    {
        var slope = new Vector2(0.5f, 0.8f);

        Assert.AreEqual(new MaterialShading(PresetMaterial.Matte, s_rig).Facing, new MaterialShading(PresetMaterial.Matte, s_rig, slope: slope).Facing);
        Assert.AreNotEqual(new MaterialShading(PresetMaterial.Plastic, s_rig).Facing, new MaterialShading(PresetMaterial.Plastic, s_rig, slope: slope).Facing);
    }

    /// <summary>A bevel that is higher than wide is seen beside the outline, so it counts for the bounds.</summary>
    [TestMethod]
    public void AHighBevel_WidensTheBounds()
    {
        Assert.IsGreaterThan(GetWidth(1) + 5, GetWidth(40));

        static float GetWidth(double height)
        {
            using var scene = new ThreeDScene();
            scene.Shape.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, new Rotation3D(default, Angle.FromDegrees(40), default)), s_rig, null);
            scene.Shape.Format.Shape3D = new Shape3D(null, null, null, PresetMaterial.Matte, new Bevel3D(Length.FromPoints(4), Length.FromPoints(height), BevelPreset.Angle), null, null, null);
            return scene.Build().Metrics.Find(PowerSharp.AgentInterface.ElementRef.Of(scene.Shape))!.VisualBounds.Width;
        }
    }

    private static Silhouette Box()
    {
        return Silhouette.Of(new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 60)).LineTo(new Vector2(0, 60)).Close().ToPath(), 0);
    }
}
