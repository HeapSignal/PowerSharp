// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the fill overlay and the inner shadow of shapes and pictures (FR-SCN-181, <c>a:fillOverlay</c>, <c>a:innerShdw</c>).</summary>
/// <remarks>
/// Measured in PowerPoint: the overlay is a second fill, laid out as the first one, that is blended with it alone. The line and the text are above it
/// and keep their colors. It fills the whole geometry, transparent parts of the first fill too; without a first fill there is none.
/// An inner shadow is that of the fill too: the line above it keeps its color, and a shape without a fill has none. It lies over the overlay, which does not change its color.
/// </remarks>
internal static class FillOverlayEmitter
{
    /// <summary>Gets the effects without those that are drawn with the fill.</summary>
    internal static EffectList WithoutOwn(Shape shape, EffectList effects)
    {
        return IsDrawnWithFill(shape) && effects is not { FillOverlay: null, InnerShadow: null } ? effects with { FillOverlay = null, InnerShadow = null } : effects;
    }

    /// <summary>Tells whether the overlay and the inner shadow of a shape are drawn with its fill and are not effects of its layer.</summary>
    private static bool IsDrawnWithFill(Shape shape)
    {
        return shape is VectorShape or Connector or PictureShape;
    }

    /// <summary>Tells whether an element has effects that are drawn with its fill.</summary>
    internal static bool HasOwn(ElementContext element)
    {
        return IsDrawnWithFill(element.Shape) && EffectDagMapper.ToList(element.Format.Effects.Value) is not { FillOverlay: null, InnerShadow: null };
    }

    /// <summary>Draws a fill and, when the element has one, the overlay above it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="drawFill">Draws the fill.</param>
    /// <param name="drawOverlay">Draws the fill of the overlay in the same geometry.</param>
    /// <param name="drawMixed">Draws the fill with the colors that the blend <c>over</c> of one color gives (<see cref="Mix"/>), or <see langword="null"/> when the fill is not of single colors.</param>
    internal static void Draw(ElementContext element, Action drawFill, Action<Fill> drawOverlay, Action<SolidFill>? drawMixed = null)
    {
        EffectList effects = IsDrawnWithFill(element.Shape) ? EffectDagMapper.ToList(element.Format.Effects.Value) : EffectList.Empty;
        DrawShaded(element, effects.InnerShadow, () =>
        {
            if (effects.FillOverlay is not { Fill: not (NoFill or GroupFill) } overlay)
            {
                drawFill();
                return;
            }

            if (drawMixed is not null && overlay is { Blend: Formatting.BlendMode.Over, Fill: SolidFill color })
            {
                drawMixed(color);
                return;
            }

            DisplayListBuilder builder = element.Builder;
            using BuilderScope both = builder.Layer(new LayerParams(1, isolated: true));
            drawFill();
            using BuilderScope blended = builder.Layer(new LayerParams(1, EffectStackMapper.MapOverlay(overlay.Blend), isolated: true));
            drawOverlay(overlay.Fill);
        });
    }

    /// <summary>Gives the color of a fill under an overlay with the blend <c>over</c>, as PowerPoint computes it (<see cref="PictureOverlay"/>): a translucent overlay is not the W3C mode.</summary>
    /// <param name="fill">The color of the fill.</param>
    /// <param name="overlay">The color of the overlay.</param>
    internal static ColorF Mix(ColorF fill, ColorF overlay)
    {
        double alpha = overlay.A + (fill.A * (1.0 - overlay.A));
        return alpha <= 0 ? fill : new ColorF(Channel(fill.R, overlay.R), Channel(fill.G, overlay.G), Channel(fill.B, overlay.B), (float)alpha);

        float Channel(float below, float above)
        {
            return (float)(PictureOverlay.Blend((double)above * overlay.A, overlay.A, (double)below * fill.A, fill.A) / alpha);
        }
    }

    /// <summary>Draws a fill, with its overlay, and its inner shadow.</summary>
    private static void DrawShaded(ElementContext element, InnerShadow? shadow, Action drawFill)
    {
        using var layer = EmissionScope.Open(element.Builder);
        if (shadow is not null)
        {
            Path outline = PathTransform.Transform(element.Outline.Whole, element.Transform);
            var placement = new EffectPlacement(element.Transform, element.Size, 0) { PageContent = outline.IsEmpty ? null : outline.Bounds };
            _ = new EffectScope(element.Page, placement, () => element.Outline.Boundary, element.Ref).Open(new EffectList(InnerShadow: shadow), hasBounds: true);
        }

        drawFill();
    }
}
