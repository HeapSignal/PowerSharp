// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests;

/// <summary>Draws a slide once before the tests, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class WarmUp
{
    [AssemblyInitialize]
    public static void Run(TestContext context)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage();
        Assert.IsFalse(image.Encode(RasterFormat.Png).IsEmpty);
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
