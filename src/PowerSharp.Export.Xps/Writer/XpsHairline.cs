// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Keeps a hairline as wide on the page under every transform (spec 28 FR-XPS-027). XPS scales the thickness of a stroke with the element, so the width is given in the space of the path; where the transform
/// scales the directions differently, no width is right, and the path is written in the space of the page instead.
/// </summary>
internal static class XpsHairline
{
    // A difference of the two directions that is not seen in a line of one pixel.
    private const double Uniform = 1.02;

    /// <summary>Tells whether a hairline has to be written in the space of the page. A dashed one stays, since its dashes are lengths in the space of the path.</summary>
    /// <param name="style">The style.</param>
    /// <param name="transform">The transform from the space of the path to the page.</param>
    /// <param name="back">Receives the transform from the page to the space of the path, for the element.</param>
    public static bool NeedsPageSpace(StrokeStyle style, Matrix3x2 transform, out Matrix3x2 back)
    {
        back = Matrix3x2.Identity;
        if (!style.IsHairline || style.IsDashed)
        {
            return false;
        }

        (double large, double small) = Scales(transform);
        return large > small * Uniform && small > 0d && Matrix3x2.Invert(transform, out back) && float.IsFinite(back.M31) && float.IsFinite(back.M32);
    }

    /// <summary>Gets a style whose width in the space of the path is that of a hairline on the page; a style that is no hairline as it is.</summary>
    /// <param name="style">The style.</param>
    /// <param name="transform">The transform from the space of the path to the page.</param>
    public static StrokeStyle InSpaceOf(StrokeStyle style, Matrix3x2 transform)
    {
        if (!style.IsHairline)
        {
            return style;
        }

        (double large, double small) = Scales(transform);
        double width = XpsStrokeWriter.HairlineThickness / Math.Sqrt(large * small);
        return width is > XpsStrokeWriter.MinimumThickness and < XpsNumberFormat.MaxMagnitude && Math.Abs((large * small) - 1d) > 1e-6
            ? new StrokeStyle((float)width, style.Cap, style.Join, style.MiterLimit, style.DashArray, style.DashOffset, style.CapsOnDashes)
            : style;
    }

    // The largest and the smallest factor by which a transform scales a length: its singular values.
    private static (double Large, double Small) Scales(Matrix3x2 m)
    {
        double sum = ((double)m.M11 * m.M11) + ((double)m.M12 * m.M12) + ((double)m.M21 * m.M21) + ((double)m.M22 * m.M22);
        double area = Math.Abs(((double)m.M11 * m.M22) - ((double)m.M12 * m.M21));
        double root = Math.Sqrt(Math.Max(0d, (sum * sum) - (4d * area * area)));
        double large = Math.Sqrt((sum + root) / 2d);
        return (large, large > 0d ? area / large : 0d);
    }
}
