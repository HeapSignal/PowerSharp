// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the fill of shapes, and the fills of backgrounds (FR-SCN-092 to FR-SCN-098, FR-SCN-071).</summary>
internal sealed class FillEmitter : IElementPart, IFillEmitter
{
    private readonly GradientFillEmitter _gradients = new();

    public void Emit(ElementContext element)
    {
        PageBuildState page = element.Page;
        EffectiveValue<Fill> fill = element.Format.Fill;
        if (fill.Value is NoFill)
        {
            return;
        }

        using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(page.Builder, PaintRole.Fill);
        Matrix3x2 boxToPage = GetBox(fill, element, out SizeF box, out bool isOwn);
        if (element.Shape is PictureShape)
        {
            // The image lies between this fill and the overlay.
            Emit(element, fill.Value, boxToPage, box, isOwn);
            return;
        }

        if (FillOverlayEmitter.HasOwn(element))
        {
            EmitWithEffects(element, fill.Value, boxToPage, box, isOwn);
        }
        else
        {
            Emit(element, fill.Value, boxToPage, box, isOwn);
        }

        WhiteShapeOutline.Emit(element, fill.Value);
    }

    private static void EmitWithEffects(ElementContext element, Fill fill, Matrix3x2 boxToPage, SizeF box, bool isOwn)
    {
        Action<SolidFill>? drawMixed = fill is SolidFill or PatternFill ? overlay => Emit(element, fill, boxToPage, box, isOwn, overlay) : null;
        FillOverlayEmitter.Draw(element, () => Emit(element, fill, boxToPage, box, isOwn), overlay => Emit(element, overlay, element.Transform, element.Size, true), drawMixed);
    }

    /// <summary>Fills every path of the geometry of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="fill">The fill.</param>
    /// <param name="boxToPage">The matrix from the box of the fill to the page.</param>
    /// <param name="box">The size of the box of the fill.</param>
    /// <param name="isOwn">Whether the box is that of the element, not that of its group or of the page.</param>
    /// <param name="overlay">The color that lies over a fill of single colors with the blend <c>over</c>, or <see langword="null"/>.</param>
    internal static void Emit(ElementContext element, Fill fill, Matrix3x2 boxToPage, SizeF box, bool isOwn, SolidFill? overlay = null)
    {
        IReadOnlyList<ShapePath> paths = element.Outline.Paths;
        int first = 0;
        while (first < paths.Count && !HasArea(paths[first]))
        {
            first++;
        }

        if (first == paths.Count)
        {
            return;
        }

        PageBuildState page = element.Page;
        using BuilderScope transform = page.Builder.Transform(element.Transform);
        for (int i = first; i < paths.Count; i++)
        {
            ShapePath path = paths[i];
            if (!HasArea(path))
            {
                continue;
            }

            var area = new FillArea(fill, path.Path, box, page.Colors.Theme, element.Ref)
            {
                FillRule = ShapeOutline.FillRule,
                Shape = element.Shape,
                Mode = path.Fill,
                Overlay = overlay,
                ToPage = element.Transform,
                BoxToPage = boxToPage,
                Boundary = isOwn ? element.Outline.Boundary : ShapeOutline.OfBox(box).Boundary,
                GradientForm = isOwn ? element.Outline.GradientForm : ShapeGradientForm.Outline,
            };
            if (!page.Components.TryFill(page, area))
            {
                page.ReportFallback("fill", "fill", element.Ref);
                return;
            }
        }
    }

    /// <summary>What has no area has a line only (RR-SHP-007).</summary>
    private static bool HasArea(ShapePath path)
    {
        return path.Fill != PathFillMode.None && path.Path.Points.Length > 2 && path.Path.Bounds is { Width: > 0, Height: > 0 };
    }

    public bool TryFill(PageBuildState page, FillArea area)
    {
        ColorF? overlay = area.Overlay is { } above ? SolidPaintMapper.Map(above.Color, area.Colors, area.Mode).Color : null;
        switch (area.Fill)
        {
            case NoFill:
                return true;
            case SolidFill solid:
                SolidPaint paint = SolidPaintMapper.Map(solid.Color, area.Colors, area.Mode);
                Fill(page.Builder, area, overlay is { } over ? new SolidPaint(FillOverlayEmitter.Mix(paint.Color, over)) : paint);
                return true;
            case PatternFill pattern:
                Fill(page.Builder, area, PatternPaintMapper.Map(pattern, page, area.Colors, area.ToPage, area.Mode, overlay: overlay));
                return true;
            case PictureFill picture when page.Components.PictureFill is { } pictures:
                pictures.Fill(page, picture, area);
                return true;
            default:
                return _gradients.TryFill(page, area);
        }
    }

    /// <summary>
    /// Gets the box that a fill is laid out in: that of the shape, for a group fill that of the group which declares it (FR-SCN-098), and for the
    /// background (<c>useBgFill</c>) the page.
    /// </summary>
    private static Matrix3x2 GetBox(in EffectiveValue<Fill> fill, ElementContext element, out SizeF size, out bool isOwn)
    {
        isOwn = false;
        PageBuildState page = element.Page;
        if (fill.Source == SourceLevel.Group && fill.SourceNode?.Parent is ShapeGroup group)
        {
            return page.Components.Transforms.GetShapeTransform(group, out size);
        }

        if (fill.Source == SourceLevel.Background)
        {
            size = PageGeometry.GetSize(page.Request);
            return page.SlideToPage;
        }

        isOwn = true;
        size = element.Size;
        return element.Transform;
    }

    private static void Fill(DisplayListBuilder builder, FillArea area, Paint paint)
    {
        builder.FillPath(builder.AddPath(area.Outline), builder.AddPaint(paint), area.FillRule);
    }
}
