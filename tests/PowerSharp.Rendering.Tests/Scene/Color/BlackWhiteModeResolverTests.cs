// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ColorModes;

/// <summary>The black-and-white mode that a shape is drawn with (T24.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlackWhiteModeResolverTests
{
    [TestMethod]
    [Requirement("FR-SCN-341")]
    public void TheMode_ComesFromTheShapeOrTheNearestGroup()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeList shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        var outer = new ShapeGroup();
        shapes.Add(outer);
        var inner = new ShapeGroup();
        outer.Shapes.Add(inner);
        VectorShape[] boxes = [.. new[] { inner.Shapes, inner.Shapes, outer.Shapes, shapes }.Select(static (owner, i) => TestSceneEnvironment.AddBox(owner, "b" + i))];
        outer.GrayscaleMode = GrayscaleMode.LightGray;
        boxes[1].GrayscaleMode = GrayscaleMode.Black;

        Assert.AreEqual(GrayscaleMode.LightGray, BlackWhiteModeResolver.Resolve(boxes[0]));
        Assert.AreEqual(GrayscaleMode.Black, BlackWhiteModeResolver.Resolve(boxes[1]));
        Assert.AreEqual(GrayscaleMode.LightGray, BlackWhiteModeResolver.Resolve(boxes[2]));
        Assert.AreEqual(GrayscaleMode.Automatic, BlackWhiteModeResolver.Resolve(boxes[3]));
        inner.GrayscaleMode = GrayscaleMode.White;
        Assert.AreEqual(GrayscaleMode.White, BlackWhiteModeResolver.Resolve(boxes[0]));
    }

    [TestMethod]
    [Requirement("FR-SCN-342")]
    [DataRow(OutputColorMode.Color, 1)]
    [DataRow(OutputColorMode.Grayscale, 0)]
    [DataRow(OutputColorMode.BlackAndWhite, 0)]
    public void AHiddenShape_IsLeftOutOfPagesWithoutColors(OutputColorMode output, int fills)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        box.GrayscaleMode = GrayscaleMode.Hidden;

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = output });

        Assert.HasCount(fills, page.Commands(Opcode.FillPath));
    }

    [TestMethod]
    [Requirement("FR-SCN-345")]
    public void AColorPage_IgnoresTheMode()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        string plain = TestSceneEnvironment.Text(scene.BuildSlide(0));

        foreach (GrayscaleMode mode in Enum.GetValues<GrayscaleMode>().Where(static mode => mode != GrayscaleMode.Unknown))
        {
            box.GrayscaleMode = mode;
            Assert.AreEqual(plain, TestSceneEnvironment.Text(scene.BuildSlide(0)), mode.ToString());
        }
    }
}
