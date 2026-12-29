// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Cameras and extrusions (T10.15.04): explicit rotations below parallel and perspective cameras, deep perspective extrusions, bevels at the back, and shapes seen from behind.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-FMT-010")]
[Requirement("RR-FMT-037")]
public sealed class ThreeDLevelBTests
{
    internal static readonly VisualFixture Fixture = new("extrusion", "Formatting", CreateDeck, 0.85) { Scope = ScoreScope.Shape, Margin = 30 };

    private static readonly PresetShape[] s_outlines = [PresetShape.Rectangle, PresetShape.Ellipse, PresetShape.Plus, PresetShape.Donut];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Shapes_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();

        // Latitude, longitude and revolution in degrees.
        (int Latitude, int Longitude, int Revolution)[] turns = [(30, 0, 0), (0, 40, 0), (0, 0, 30), (330, 45, 0), (20, 320, 15), (300, 0, 60), (35, 35, 0), (0, 300, 345)];
        foreach (PresetCamera camera in new[] { PresetCamera.OrthographicFront, PresetCamera.PerspectiveFront })
        {
            Slide slide = AddSlide(deck);
            for (int i = 0; i < turns.Length; i++)
            {
                (int latitude, int longitude, int revolution) = turns[i];
                var rotation = new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
                (double x, double y) = Place(slide, i, $"{camera} {latitude} {longitude} {revolution}");
                Add(slide, $"{camera} {i + 1}", s_outlines[i % 4], x, y, camera, rotation, new Shape3D(null, Length.FromPoints(i < 4 ? 20 : 60), null, PresetMaterial.Matte, null, null, Orange, null));
            }
        }

        Slide bevels = AddSlide(deck);
        BevelPreset[] presets = [BevelPreset.Circle, BevelPreset.Angle, BevelPreset.Slope, BevelPreset.HardEdge, BevelPreset.RelaxedInset, BevelPreset.Convex, BevelPreset.ArtDeco, BevelPreset.Circle];
        for (int i = 0; i < presets.Length; i++)
        {
            (double x, double y) = Place(bevels, i, $"back {presets[i]}");
            var bevel = new Bevel3D(Length.FromPoints(12), Length.FromPoints(18), presets[i]);
            Add(
                bevels, $"back {i + 1} {presets[i]}", s_outlines[i % 4], x, y, i < 4 ? PresetCamera.IsometricOffAxis1Right : PresetCamera.PerspectiveContrastingLeftFacing, null,
                new Shape3D(null, i == 7 ? null : Length.FromPoints(10), null, PresetMaterial.Matte, i % 2 == 0 ? bevel : null, bevel, null, null));
        }

        Slide behind = AddSlide(deck);
        for (int i = 0; i < 8; i++)
        {
            int longitude = i < 4 ? 150 : 215;
            (double x, double y) = Place(behind, i, $"behind {longitude}");
            var top = new Bevel3D(Length.FromPoints(10), Length.FromPoints(10), BevelPreset.Angle);
            var bottom = new Bevel3D(Length.FromPoints(10), Length.FromPoints(10), BevelPreset.Circle);
            Add(
                behind, $"behind {i + 1}", s_outlines[i % 4], x, y, i < 4 ? PresetCamera.OrthographicFront : PresetCamera.PerspectiveFront, new Rotation3D(default, Angle.FromDegrees(longitude), default),
                new Shape3D(null, Length.FromPoints(24), null, PresetMaterial.Matte, top, i % 2 == 0 ? bottom : null, Orange, null));
        }

        return deck;
    }

    private static (double X, double Y) Place(Slide slide, int index, string label)
    {
        double x = 60 + (index % 4 * 230);
        double y = 70 + (index / 4 * 260);
        AddLabel(slide, x - 30, y - 60, 215, label);
        return (x, y);
    }

    private static void Add(Slide slide, string name, PresetShape outline, double x, double y, PresetCamera camera, Rotation3D? rotation, Shape3D format)
    {
        VectorShape shape = AddShape(slide, name, outline, x, y, 120, 100, Blue);
        shape.Format.Scene3D = new Scene3D(new Camera3D(camera, null, null, rotation), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        shape.Format.Shape3D = format;
    }
}
