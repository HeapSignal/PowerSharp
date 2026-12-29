// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The step <c>scene</c> (T24.27.06, NFR-SCN-008): the first slide as a tagged scene with an overlay, the image of one shape and a thumbnail, with the embedded font alone. They use the parts of the
/// scene code that the step <c>render</c> does not reach.
/// </summary>
internal static class SceneSteps
{
    private const string Text = "Scene text";

    private const int ThumbnailEdge = 128;

    /// <summary>Creates the step.</summary>
    /// <param name="state">The deck that <see cref="DocumentSteps"/> saved.</param>
    /// <returns>The step.</returns>
    internal static SmokeStep Create(DocumentState state)
    {
        return new SmokeStep("scene", host => Run(state, host));
    }

    private static void Run(DocumentState state, ISmokeHost host)
    {
        using Presentation presentation = SmokeFont.Load(host, state.Saved!);
        Slide slide = presentation.Slides[0];
        VectorShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(200), Length.FromPoints(60)), Text);

        CheckTaggedScene(slide);

        using RenderedImage image = box.RenderToImage(new ShapeImageOptions(Raster: new RasterOptions { Width = 400, Format = RasterFormat.Png }));
        SmokeFailureException.ThrowUnless(image.Width == 400 && image.Height is > 60 and < 240, $"The image of the shape has {image.Width} x {image.Height} pixels.");
        SmokeFailureException.ThrowUnless(image.Encode().Length > 0, "The image of the shape has no bytes.");

        using RenderedImage thumbnail = slide.RenderThumbnail(ThumbnailEdge);
        SmokeFailureException.ThrowUnless(Math.Max(thumbnail.Width, thumbnail.Height) == ThumbnailEdge, $"The thumbnail has {thumbnail.Width} x {thumbnail.Height} pixels and not {ThumbnailEdge} on its long side.");
    }

    // The overlay adds a frame around each element, so the page with it has more commands; the tags say what the text is.
    private static void CheckTaggedScene(Slide slide)
    {
        ScenePage plain = slide.BuildScene(new RenderOptions { Structure = StructureMode.Tagged });
        var frames = new Frames();
        ScenePage page = slide.BuildScene(new RenderOptions { Structure = StructureMode.Tagged, Overlay = frames });

        int tags = 0;
        foreach (Command command in page.DisplayList.Commands)
        {
            tags += command.Opcode == Opcode.BeginTag ? 1 : 0;
        }

        SmokeFailureException.ThrowUnless(tags > 0, "The tagged scene has no structure element.");
        SmokeFailureException.ThrowUnless(frames.Count > 0, "The overlay was not asked to draw.");
        int added = page.DisplayList.Commands.Length - plain.DisplayList.Commands.Length;
        SmokeFailureException.ThrowUnless(added >= frames.Count, $"The overlay drew {frames.Count} frames and the scene has {added} more commands.");
    }

    private sealed class Frames : ISceneOverlay
    {
        public int Count { get; private set; }

        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            PaintId red = builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1)));
            StrokeId thin = builder.AddStroke(new StrokeStyle(1));
            foreach (ElementMetrics element in metrics.Elements)
            {
                RectangleF box = element.VisualBounds;
                builder.StrokePath(
                    builder.AddPath(new PathBuilder().MoveTo(new(box.Left, box.Top)).LineTo(new(box.Right, box.Top)).LineTo(new(box.Right, box.Bottom)).LineTo(new(box.Left, box.Bottom)).Close().ToPath()),
                    thin,
                    red);
                Count++;
            }
        }
    }
}
