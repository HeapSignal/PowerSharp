// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;

namespace PowerSharp.Rendering.Scene;

// OLE objects, ActiveX controls, 3D models and camera feeds (spec 15 RR-MED-004, 005, 014, 015): the stored picture, else the fallback picture of
// the file, else a placeholder. A 3D model whose stored picture is out of date is drawn from its triangles.
internal sealed class ObjectFrameRenderer : IElementPart
{
    internal static ObjectFrameRenderer Instance { get; } = new();

    public void Emit(ElementContext element)
    {
        switch (element.Shape)
        {
            case EmbeddedObjectShape ole:
                if (!TryPicture(element, ole.Preview) && !FrameFallbackChain.TryDraw(element))
                {
                    element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.OLEPreviewMissing, element.Ref, element.Ref);
                    ObjectPlaceholders.Ole(element, string.IsNullOrWhiteSpace(ole.ProgId) ? ole.Name : ole.ProgId);
                }

                break;
            case Model3DShape model:
                if (!(model.NeedsPoster && TryMesh(element, model)) && !TryPicture(element, model.Poster) && !FrameFallbackChain.TryDraw(element) && !TryMesh(element, model))
                {
                    element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ThreeDModelInvalidOrPosterStale, element.Ref, element.Ref);
                    ObjectPlaceholders.Model3D(element);
                }

                break;
            case CameraFeedShape camera:
                if (!TryPicture(element, camera.Fill))
                {
                    ObjectPlaceholders.Camera(element);
                }

                break;
            default:
                break;
        }
    }

    // The triangles of a model whose poster no longer shows it (FR-MED-207).
    private static bool TryMesh(ElementContext element, Model3DShape model)
    {
        PageBuildState page = element.Page;
        if (Model3DPosterRenderer.Render(model, page.Colors.Theme, page.CancellationToken) is not { } picture)
        {
            return false;
        }

        float dpi = element.Size.Width > 0 ? picture.Width * 72 / element.Size.Width : 96;
        var image = ImageResource.CreateRaster(page.Snapshot.Presentation.Blobs.Add(picture.Png.ToArray()), DrawnFormat.Png, new Size2I(picture.Width, picture.Height), dpi, dpi);
        using (page.Builder.Transform(element.Transform))
        {
            page.Builder.DrawImage(page.Builder.AddImage(image), new Matrix3x2(element.Size.Width, 0, 0, element.Size.Height, 0, 0), new RectangleF(0, 0, 1, 1));
        }

        return true;
    }

    // The controls of a page are not in its shape tree; PowerPoint keeps their pictures beside it.
    internal static void EmitControls(PageBuildState page)
    {
        if (page.Request.Source is SlideBase source && page.Request.Page.Kind != ScenePageKind.ShapeImage)
        {
            EmitControls(source, page, isInherited: false);
        }
    }

    /// <summary>Draws the controls of a page. Those that a page shows of its master or layout are repeated content like the shapes beside them, so they are not tagged.</summary>
    internal static void EmitControls(SlideBase source, PageBuildState page, bool isInherited)
    {
        if (source.ControlsOrNull is not { } controls)
        {
            return;
        }

        foreach (ActiveXControl control in controls)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            try
            {
                EmitControl(control, source, page, isInherited);
            }
            catch (Exception exception) when (page.IsDrawingFailure(exception))
            {
                page.ReportOnce(PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors.ElementEmissionFailed, "control " + control.Name, page.PageElement);
            }
        }
    }

    private static void EmitControl(ActiveXControl control, SlideBase source, PageBuildState page, bool isInherited)
    {
        ShapePlacement frame = control.Frame;
        var shape = new VectorShape
        {
            DeclaredTransform = new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical),
        };
        shape.AttachTo(source);
        Matrix3x2 transform = page.Components.Transforms.GetShapeTransform(shape, out SizeF size);
        var element = new ElementContext(page, shape, page.PageElement, transform, size);
        using var scope = EmissionScope.Open(page.Builder);
        if (!isInherited)
        {
            ObjectStructureTagger.Open(element, control.Name);
        }

        if (!TryPicture(element, control.Fallback))
        {
            ObjectPlaceholders.Control(element, control.Name);
        }
    }

    // Draws a picture stretched over the outline of an element, when there is one that can be drawn.
    internal static bool TryPicture(ElementContext element, PictureFill? picture)
    {
        if (picture is null || picture.Blip is { Image: null, Link: null })
        {
            return false;
        }

        PageBuildState page = element.Page;
        PictureFill fill = picture.Mode is null ? picture with { Mode = new StretchMode(null) } : picture;
        bool isDrawn = true;
        using (page.Builder.Transform(element.Transform))
        {
            foreach (ShapePath path in element.Outline.Paths)
            {
                if (path.Fill == PathFillMode.None || path.Path.IsEmpty)
                {
                    continue;
                }

                var area = new FillArea(fill, path.Path, element.Size, page.Colors.Theme, element.Ref)
                {
                    FillRule = ShapeOutline.FillRule,
                    Shape = element.Shape,
                    Mode = path.Fill,
                    ToPage = element.Transform,
                };
                isDrawn &= PictureFillEmitter.TryDraw(page, fill, area);
            }
        }

        if (!isDrawn)
        {
            MissingImageEmitter.Report(page, fill.Blip, element.Ref);
        }

        return isDrawn;
    }
}
