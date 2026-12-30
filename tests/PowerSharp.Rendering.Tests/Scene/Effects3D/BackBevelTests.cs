// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>What lies behind the front of a turned shape: where it is seen, the bevel around the back, and the view from behind (T10.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-037")]
public sealed class BackBevelTests
{
    private const float Depth = 30;
    private static readonly SizeF s_size = new(100, 60);
    private static readonly MaterialShading s_shading = new(PresetMaterial.Matte, ThreeDScene.Front.LightRig);

    private static Silhouette Box()
    {
        return Silhouette.Of(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(100, 0)).LineTo(new(100, 60)).LineTo(new(0, 60)).Close().ToPath(), 0);
    }

    private static Bevel3D Bevel(double width, double height)
    {
        return new Bevel3D(Length.FromPoints(width), Length.FromPoints(height), BevelPreset.Angle);
    }

    /// <summary>The exact map of the front, applied to a point where the viewpoint sees it, is where the camera shows the point.</summary>
    [TestMethod]
    [DataRow(PresetCamera.PerspectiveRelaxed)]
    [DataRow(PresetCamera.PerspectiveHeroicExtremeLeftFacing)]
    [DataRow(PresetCamera.PerspectiveFront)]
    [DataRow(PresetCamera.LegacyPerspectiveTopLeft)]
    [DataRow(PresetCamera.LegacyPerspectiveBottomRight)]
    public void ThePointsBehindTheFront_AreWhereAPerspectiveCameraShowsThem(PresetCamera preset)
    {
        using ThreeDScene scene = Turned(preset, null, Depth, null, null);
        var camera = CameraTransform.Create(preset);
        ProjectiveMap map = ProjectiveMap.OfCamera(camera, s_size, 0)!.Value;

        Viewpoint view = AffineCameraProjector.GetViewpoint(scene.Shape, scene.Shape.GetEffectiveFormat(), s_size, isExact: true)!.Value;

        Assert.IsTrue(view.IsPerspective);
        var middle = new Vector2(50, 30);
        foreach (Vector2 corner in new Vector2[] { new(0, 0), new(100, 0), new(0, 60), new(100, 60), new(20, 45) })
        {
            Vector2 seen = view.See(corner, Depth);
            Assert.IsTrue(map.TryMap(seen.X, seen.Y, out (double X, double Y) actual));
            Vector2 expected = camera.Project(new Vector3(corner - middle, -Depth), s_size) + middle;
            Assert.AreEqual(expected.X, actual.X, 0.01, $"{corner}");
            Assert.AreEqual(expected.Y, actual.Y, 0.01, $"{corner}");
        }
    }

    [TestMethod]
    public void ASlopeOf45Degrees_IsSeenFromMoreThan45Degrees()
    {
        // The camera sees the right side: a point 1 behind the front moves to the right by the tangent of the turn.
        Assert.IsNull(Create(0.9f));
        BackBevel back = Create(1.5f)!;

        // The angle preset has the same slope everywhere, so its steps lie end to end: 10 points further back and 10 further in.
        Assert.IsTrue(back.Facets.All(static facet => facet.Light == s_shading.Shade(Math.Sqrt(0.5), 0, -Math.Sqrt(0.5))), "Every part has the light of its own direction.");
        Assert.AreEqual(100 + (1.5f * Depth), back.Facets.Min(static facet => facet.A.X), 1e-3);
        Assert.AreEqual(90 + (1.5f * (Depth + 10)), back.Facets.Max(static facet => facet.C.X), 1e-3);
        Assert.AreEqual(back.Facets.Max(static facet => facet.Step), back.Facets[0].Step, "The farthest is first.");

        // The corners are mitered.
        Assert.AreEqual(10, back.Facets[0].D.Y < back.Facets[0].C.Y ? back.Facets[0].D.Y : back.Facets[0].C.Y, 1e-3);

        static BackBevel? Create(float slope)
        {
            return BackBevel.Create(Box(), Viewpoint.Parallel(new Vector2(slope * Depth, 0), Depth), Depth, Bevel(10, 10), s_shading, Vector2.One, CancellationToken.None);
        }
    }

    [TestMethod]
    public void ABevelThatIsWiderThanTheShape_EndsInItsMiddle()
    {
        BackBevel back = BackBevel.Create(Box(), Viewpoint.Parallel(new Vector2(3, 0), 1), 0, Bevel(50, 50), s_shading, Vector2.One, CancellationToken.None)!;

        // Half of the 60 points of the height; the last side is a point there.
        BackBevel.Facet last = back.Facets[0];
        Assert.AreEqual(100 - 30 + (3 * 30), last.C.X, 0.5);
        Assert.IsLessThan(1f, Vector2.Distance(last.C, last.D));
    }

    [TestMethod]
    public void ATurnedShape_ShowsTheBevelBehindItsSides()
    {
        var turn = new Rotation3D(default, Angle.FromDegrees(300), default);
        using ThreeDScene plain = Turned(PresetCamera.OrthographicFront, turn, Depth, null, null);
        using ThreeDScene beveled = Turned(PresetCamera.OrthographicFront, turn, Depth, null, Bevel(10, 10));

        int without = plain.Build().Commands(Opcode.FillPath).Length;
        ScenePage page = beveled.Build();

        Assert.IsGreaterThan(without, page.Commands(Opcode.FillPath).Length);

        // Its light is dimmer than that of the sides, because it leans away from the viewer; both are to be seen.
        RectangleF bounds = page.Metrics.Find(PowerSharp.AgentInterface.ElementRef.Of(beveled.Shape))!.VisualBounds;
        RectangleF flat = plain.Build().Metrics.Find(PowerSharp.AgentInterface.ElementRef.Of(plain.Shape))!.VisualBounds;
        Assert.IsGreaterThan(flat.Width + 3, bounds.Width);
        beveled.Environment.Sink.AssertCodes("PS1005", "PS2403");
    }

    /// <summary>From behind, the far end is nearer to the viewer by the depth, and its bevel is the one that is seen. The bevel of the front raises the face, which is at 0, above the outline.</summary>
    [TestMethod]
    public void AShapeFromBehind_ShowsItsBack()
    {
        var turn = new Rotation3D(default, Angle.FromDegrees(150), default);
        Bevel3D top = Bevel(10, 10);
        Bevel3D bottom = Bevel(5, 5);
        using ThreeDScene scene = Turned(PresetCamera.OrthographicFront, turn, Depth, top, bottom);
        EffectiveShapeFormat format = scene.Shape.GetEffectiveFormat();

        Shape3D seen = AffineCameraProjector.GetSeen(format, s_size)!;

        Assert.AreEqual((bottom, top), (seen.Top, seen.Bottom));
        float height = BackBevel.GetHeight(top);
        Assert.AreEqual(-Depth - height, seen.Z!.Value.ToPoints(), 1e-3);

        // The plane that is drawn is where the camera shows the back, and the way to the front leads there.
        var camera = CameraTransform.Create(format.Scene3D.Value!.Camera);
        Matrix3x2 view = camera.GetAffine(s_size, -Depth - height);
        Vector2 way = AffineCameraProjector.GetDepth(scene.Shape, format, s_size)!.Value;
        var middle = new Vector2(50, 30);
        Vector2 front = camera.Project(new Vector3(new Vector2(0, 60) - middle, -height), s_size) + middle;
        Assert.IsLessThan(0.01f, Vector2.Distance(front, Vector2.Transform(new Vector2(0, 60) + way, view)));

        ScenePage page = scene.Build();
        Assert.IsGreaterThan(6, page.Commands(Opcode.FillPath).Length);
        Assert.IsTrue(page.DisplayList.Resources.Paints.AsSpan().ToArray().OfType<SolidPaint>().Any());
        scene.Environment.Sink.AssertCodes("PS1005", "PS2403");
    }

    private static ThreeDScene Turned(PresetCamera preset, Rotation3D? rotation, double depth, Bevel3D? top, Bevel3D? bottom)
    {
        var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = new Scene3D(new Camera3D(preset, null, null, rotation), ThreeDScene.Front.LightRig, null);
        scene.Shape.Format.Shape3D = new Shape3D(null, Length.FromPoints(depth), null, PresetMaterial.Matte, top, bottom, null, null);
        return scene;
    }
}
