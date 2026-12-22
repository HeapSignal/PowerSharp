// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>What the tests of graphic frames share.</summary>
internal static class FrameScene
{
    public const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public static UnknownGraphicShape Unknown(string uri)
    {
        string text = "<a:graphicData xmlns:a=\"" + DrawingMl + "\" uri=\"" + uri + "\"/>";
        return new UnknownGraphicShape(uri, PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), DrawingMl, "graphicData", text, prefix: "a"));
    }

    public static UnknownGraphicShape Chart()
    {
        return Unknown(GraphicDataUriTable.ChartUri);
    }

    public static T Add<T>(Slide slide, T shape, double x = 10, double y = 20, double width = 100, double height = 50)
        where T : Shape
    {
        Rect2D box = TestSceneEnvironment.Box(x, y, width, height);
        shape.DeclaredTransform = new DeclaredTransform(box.Location, box.Size, null, null, null);
        slide.Shapes.Shapes.Add(shape);
        return shape;
    }

    /// <summary>Gets the opcodes of the page without the markers and the transforms.</summary>
    public static string Order(ScenePage page)
    {
        return Pictures.PictureScene.Order(page);
    }

    public static ScenePage Build(TestSceneEnvironment scene, SceneContributors? contributors = null)
    {
        return scene.BuildSlide(0, new RenderOptions { Contributors = contributors ?? SceneContributors.Default });
    }

    /// <summary>A renderer that fills a unit square.</summary>
    public sealed class Renderer(Action<DisplayListBuilder>? then = null, bool can = true) : IGraphicFrameRenderer
    {
        public List<GraphicShape> Drawn { get; } = [];

        public bool CanRender(GraphicShape frame)
        {
            return can;
        }

        public void Render(GraphicShape frame, SceneContext context, DisplayListBuilder builder)
        {
            Drawn.Add(frame);
            var square = new PathBuilder().MoveTo(default).LineTo(new(1, 0)).LineTo(new(1, 1)).Close().ToPath();
            builder.FillPath(builder.AddPath(square), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
            then?.Invoke(builder);
        }
    }
}
