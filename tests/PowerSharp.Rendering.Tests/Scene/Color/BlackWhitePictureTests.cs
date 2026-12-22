// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using DuotoneEffect = PowerSharp.Graphics.Images.Effects.DuotoneEffect;
using GradientStop = PowerSharp.Formatting.GradientStop;
using GrayscaleEffect = PowerSharp.Graphics.Images.Effects.GrayscaleEffect;
using LuminanceEffect = PowerSharp.Formatting.LuminanceEffect;

namespace PowerSharp.Rendering.Tests.Scene.ColorModes;

/// <summary>Pictures and backgrounds of pages without colors (T24.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlackWhitePictureTests
{
    [TestMethod]
    [Requirement("FR-SCN-343")]
    [DataRow(GrayscaleMode.Automatic, OutputColorMode.Grayscale, "gray")]
    [DataRow(GrayscaleMode.Automatic, OutputColorMode.BlackAndWhite, "gray")]
    [DataRow(GrayscaleMode.Gray, OutputColorMode.BlackAndWhite, "gray")]
    [DataRow(GrayscaleMode.LightGray, OutputColorMode.Grayscale, "0.5-1")]
    [DataRow(GrayscaleMode.InverseGray, OutputColorMode.Grayscale, "1-0")]
    [DataRow(GrayscaleMode.GrayWhite, OutputColorMode.Grayscale, "1-1")]
    [DataRow(GrayscaleMode.BlackGray, OutputColorMode.BlackAndWhite, "gray")]
    [DataRow(GrayscaleMode.BlackWhite, OutputColorMode.BlackAndWhite, "1-1")]
    [DataRow(GrayscaleMode.Black, OutputColorMode.Grayscale, "0-0")]
    [DataRow(GrayscaleMode.White, OutputColorMode.Grayscale, "1-1")]
    [DataRow(GrayscaleMode.Color, OutputColorMode.Grayscale, "none")]
    [DataRow(GrayscaleMode.Black, OutputColorMode.Color, "none")]
    public void APicture_HasTheEffectOfItsModeLast(GrayscaleMode mode, OutputColorMode output, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null))).GrayscaleMode = mode;

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = output });

        Assert.AreEqual(expected, Describe(page));
    }

    /// <summary>A picture that fills a shape is a fill: white in black and white.</summary>
    [TestMethod]
    [Requirement("FR-SCN-343")]
    [DataRow(OutputColorMode.Grayscale, "gray")]
    [DataRow(OutputColorMode.BlackAndWhite, "1-1")]
    public void APictureFill_ChangesAsAFill(OutputColorMode output, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null));

        Assert.AreEqual(expected, Describe(scene.BuildSlide(0, new RenderOptions { ColorMode = output })));
    }

    /// <summary>Backgrounds are left out unless their own mode says otherwise.</summary>
    [TestMethod]
    [Requirement("FR-SCN-344")]
    [DataRow(null, OutputColorMode.Grayscale, 255)]
    [DataRow(null, OutputColorMode.BlackAndWhite, 255)]
    [DataRow(GrayscaleMode.Automatic, OutputColorMode.Grayscale, 99)]
    [DataRow(GrayscaleMode.Automatic, OutputColorMode.BlackAndWhite, 255)]
    [DataRow(GrayscaleMode.Black, OutputColorMode.BlackAndWhite, 0)]
    public void ASolidBackground_FollowsItsMode(GrayscaleMode? mode, OutputColorMode output, int expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SlideBackground background = scene.Presentation.Slides[0].Background;
        background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(0x33, 0x66, 0xCC)));
        background.GrayscaleMode = mode;

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = output });

        Assert.AreEqual(expected, page.DisplayList.Background!.Value.R * 255, 0.75f);
    }

    [TestMethod]
    [Requirement("FR-SCN-344")]
    public void AGradientBackground_IsMappedOrWhite()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SlideBackground background = scene.Presentation.Slides[0].Background;
        background.Properties = new BackgroundProperties(Fill.LinearGradient(default, new GradientStop(default, ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 255))));
        background.GrayscaleMode = GrayscaleMode.Automatic;

        ScenePage gray = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.Grayscale });
        ScenePage white = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.BlackAndWhite });

        var paint = (LinearGradientPaint)gray.DisplayList.Resources[gray.Commands(Opcode.FillPath).Single().AsFillPath().Paint];
        Assert.AreEqual(54, paint.Stops[0].Color.B * 255, 0.75f);
        Assert.AreEqual(new ColorF(1, 1, 1, 1), white.DisplayList.Background);
        Assert.IsEmpty(white.Commands(Opcode.FillPath));
    }

    private static string Describe(ScenePage page)
    {
        Command draw = page.Commands(Opcode.DrawImage).Single();
        var image = (ImageResource)page.DisplayList.Resources[draw.AsDrawImage(page.DisplayList.Payloads).Image];
        return (image.Effects.Count == 0 ? null : image.Effects[^1]) switch
        {
            GrayscaleEffect => "gray",
            DuotoneEffect duotone => FormattableString.Invariant($"{duotone.Color1.R}-{duotone.Color2.B}"),
            null => "none",
            var other => other.ToString(),
        };
    }
}
