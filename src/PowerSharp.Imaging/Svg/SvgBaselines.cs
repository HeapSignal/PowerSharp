// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Imaging.Svg;

/// <summary>The baselines and the vertical metrics of the faces of SVG text (FR-IMG-516, FR-IMG-517).</summary>
internal static class SvgBaselines
{
    private const uint Latin = 0x6C61746E;

    /// <summary>Gets the height of a named baseline above the alphabetic one.</summary>
    /// <param name="name">A value of <c>dominant-baseline</c> or <c>alignment-baseline</c>.</param>
    /// <param name="item">Glyphs of the face at the font size.</param>
    /// <returns>
    /// The height in user units, 0 for <c>auto</c>, <c>alphabetic</c> and names that are not known. The hanging, ideographic and mathematical baselines come from the
    /// <c>BASE</c> table where the face has them, else they are 0.8 of the ascent, the bottom of the line and half of the ascent, as in browsers.
    /// </returns>
    internal static double GetHeight(string name, SvgShapedItem item)
    {
        double ascent = item.Metrics.Ascent;
        double descent = item.Metrics.Descent;
        return name switch
        {
            "middle" => (item.Face is FontFace { Metrics.XHeight: > 0 } face ? face.Metrics.XHeight * Scale(item, face) : ascent / 2.0) / 2.0,
            "central" => (ascent - descent) / 2.0,
            "hanging" => FromTable(BaseTag.Hanging, item) ?? ascent * 0.8,
            "mathematical" => FromTable(BaseTag.Math, item) ?? ascent / 2.0,
            "ideographic" => FromTable(BaseTag.IdeographicEmBoxBottom, item) ?? -descent,
            "text-before-edge" or "text-top" or "before-edge" => ascent,
            "text-after-edge" or "text-bottom" or "after-edge" => -descent,
            _ => 0.0,
        };
    }

    /// <summary>Gets the advance of an upright glyph down a vertical line and the height of the start of that advance above its baseline.</summary>
    /// <param name="item">The glyphs.</param>
    /// <param name="glyph">The index of the glyph.</param>
    /// <returns>The advance and the height in user units: those of the <c>vmtx</c> and <c>VORG</c> tables, else the ascent plus descent and the ascent.</returns>
    internal static (double Advance, double Top) GetVertical(SvgShapedItem item, int glyph)
    {
        if (item.Face is FontFace { HasVerticalMetrics: true } face && item.GlyphIds[glyph] < face.GlyphCount)
        {
            GlyphMetrics metrics = face.GetGlyphMetrics((ushort)item.GlyphIds[glyph], vertical: true);
            double scale = Scale(item, face);
            return (metrics.Advance * scale, metrics.OriginY * scale);
        }

        return (item.Metrics.Ascent + item.Metrics.Descent, item.Metrics.Ascent);
    }

    private static double? FromTable(uint baseline, SvgShapedItem item)
    {
        return item.Face is FontFace face && face.Base?.HorizontalAxis is { } axis && axis.TryGetBaseline(Latin, baseline, out BaseCoordinate at)
            ? at.Coordinate * Scale(item, face)
            : null;
    }

    private static double Scale(SvgShapedItem item, FontFace face)
    {
        return item.EmSize / (double)face.UnitsPerEm;
    }
}
