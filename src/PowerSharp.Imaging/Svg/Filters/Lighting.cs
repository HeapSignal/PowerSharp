// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The kind of a light source element.</summary>
internal enum FilterLightKind : byte
{
    /// <summary><c>feDistantLight</c>.</summary>
    Distant,

    /// <summary><c>fePointLight</c>.</summary>
    Point,

    /// <summary><c>feSpotLight</c>.</summary>
    Spot,
}

/// <summary>A light source with its attributes; the positions are in the units of <c>primitiveUnits</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Position">The place of a point or spot light, or the direction to a distant one.</param>
/// <param name="PointsAt">Where a spot light points; for a distant light the direction halfway between the eye and a light straight below the surface, where the two cancel out.</param>
/// <param name="Exponent">The <c>specularExponent</c> of a spot light: how much its light gathers in the middle.</param>
/// <param name="ConeCosine">The cosine of <c>limitingConeAngle</c>, or -1 without one.</param>
internal sealed record FilterLight(FilterLightKind Kind, Vector3D Position, Vector3D PointsAt, double Exponent, double ConeCosine);

/// <summary>A vector with three components in double precision.</summary>
internal readonly record struct Vector3D(double X, double Y, double Z)
{
    public static Vector3D operator -(Vector3D a, Vector3D b)
    {
        return new Vector3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    internal double Dot(Vector3D other)
    {
        return (X * other.X) + (Y * other.Y) + (Z * other.Z);
    }

    // The vector with length 1, or the zero vector for one without length.
    internal Vector3D Normalize()
    {
        double length = Math.Sqrt(Dot(this));
        return length > 0 && double.IsFinite(length) ? new Vector3D(X / length, Y / length, Z / length) : default;
    }
}

/// <summary>How a surface answers to light: the attributes of <c>feDiffuseLighting</c> and <c>feSpecularLighting</c>.</summary>
/// <param name="Specular">Whether the surface shines (<c>feSpecularLighting</c>).</param>
/// <param name="SurfaceScale">The height of the surface where the alpha is 1.</param>
/// <param name="Constant">The <c>diffuseConstant</c> or <c>specularConstant</c>.</param>
/// <param name="Exponent">The <c>specularExponent</c>.</param>
internal readonly record struct FilterSurface(bool Specular, double SurfaceScale, double Constant, double Exponent);

/// <summary>Lights the alpha of an image as a height map (FR-IMG-520, Filter Effects Module Level 1 sections 9.10 and 9.20).</summary>
/// <remarks>
/// The normals come from the Sobel operator over neighbours one kernel unit apart, with the reduced operators of the standard at the edges. A diffuse result is opaque; the alpha of a
/// specular one is the largest of its components.
/// </remarks>
internal static class Lighting
{
    // The cosine over which the edge of a light cone fades, so that it has no steps.
    private const double ConeEdge = 0.016;

    /// <summary>Lights the pixels of a rectangle.</summary>
    /// <param name="source">The input, whose alpha is the height.</param>
    /// <param name="area">The rectangle that is read and written.</param>
    /// <param name="frame">The geometry, which gives the user space of the pixels.</param>
    /// <param name="surface">The surface.</param>
    /// <param name="light">The light, with its positions in user space.</param>
    /// <param name="color">The <c>lighting-color</c> in the colour space of the primitive.</param>
    /// <param name="unitX">The kernel unit along x in pixels.</param>
    /// <param name="unitY">The kernel unit along y in pixels.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Light(FilterImage source, PixelRect area, in FilterFrame frame, in FilterSurface surface, FilterLight light, (float R, float G, float B) color, double unitX, double unitY, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(light);
        var result = new FilterImage(source.Width, source.Height);
        int stepX = (int)Math.Clamp(Math.Floor(unitX + 0.5), 1, Math.Max(area.Width, 1));
        int stepY = (int)Math.Clamp(Math.Floor(unitY + 0.5), 1, Math.Max(area.Height, 1));

        // The slope is that of a whole kernel unit, whatever the step was rounded to.
        double scaleX = -surface.SurfaceScale * unitX / stepX;
        double scaleY = -surface.SurfaceScale * unitY / stepY;
        Vector3D axis = (light.PointsAt - light.Position).Normalize();
        Vector3D fixedLight = light.Kind == FilterLightKind.Distant ? light.Position.Normalize() : default;
        int right = area.X + area.Width - 1;
        int bottom = area.Y + area.Height - 1;
        float[] pixels = source.Pixels;
        int width = source.Width;

        // Flat surfaces under a distant light have the same result everywhere.
        (double X, double Y) lastSlope = (double.NaN, double.NaN);
        double lastAmount = 0;
        for (int y = area.Y; y <= bottom; y++)
        {
            ct.ThrowIfCancellationRequested();
            int above = y - stepY >= area.Y ? y - stepY : y;
            int below = y + stepY <= bottom ? y + stepY : y;
            double userY = frame.RegionY + ((y + 0.5) / frame.ScaleY);
            for (int x = area.X; x <= right; x++)
            {
                int before = x - stepX >= area.X ? x - stepX : x;
                int after = x + stepX <= right ? x + stepX : x;
                double slopeX = scaleX * Slope(before, after, x, y, above, below, vertical: false);
                double slopeY = scaleY * Slope(above, below, y, x, before, after, vertical: true);
                double amount;
                if (light.Kind == FilterLightKind.Distant)
                {
                    if (lastSlope != (slopeX, slopeY))
                    {
                        lastSlope = (slopeX, slopeY);
                        lastAmount = Reflect(surface, new Vector3D(slopeX, slopeY, 1).Normalize(), fixedLight, light.PointsAt);
                    }

                    amount = lastAmount;
                }
                else
                {
                    double height = surface.SurfaceScale * pixels[(((y * width) + x) * 4) + 3];
                    var point = new Vector3D(frame.RegionX + ((x + 0.5) / frame.ScaleX), userY, height);
                    Vector3D toLight = (light.Position - point).Normalize();
                    double strength = light.Kind == FilterLightKind.Spot ? SpotStrength(light, axis, toLight) : 1;
                    amount = strength > 0 ? strength * Reflect(surface, new Vector3D(slopeX, slopeY, 1).Normalize(), toLight, default) : 0;
                }

                int target = ((y * width) + x) * 4;
                float red = Clamp(amount * color.R);
                float green = Clamp(amount * color.G);
                float blue = Clamp(amount * color.B);
                result.Pixels[target] = red;
                result.Pixels[target + 1] = green;
                result.Pixels[target + 2] = blue;
                result.Pixels[target + 3] = surface.Specular ? Math.Max(red, Math.Max(green, blue)) : 1;
            }
        }

        return result;

        // The difference between two lines of three pixels, weighted 1, 2, 1. At an edge the missing pixels are left out and the rest counts more
        // (the factors 1/4, 1/3, 1/2 and 2/3 of the standard).
        double Slope(int from, int to, int middle, int line, int lineBefore, int lineAfter, bool vertical)
        {
            if (from == to)
            {
                return 0;
            }

            double sum = 2 * (Height(to, line) - Height(from, line));
            int weights = 2;
            if (lineBefore != line)
            {
                sum += Height(to, lineBefore) - Height(from, lineBefore);
                weights++;
            }

            if (lineAfter != line)
            {
                sum += Height(to, lineAfter) - Height(from, lineAfter);
                weights++;
            }

            int span = from != middle && to != middle ? 2 : 1;
            return sum * 2 / (weights * span);

            double Height(int along, int across)
            {
                return pixels[(((vertical ? (along * width) + across : (across * width) + along) * 4) + 3)];
            }
        }
    }

    private static double Reflect(in FilterSurface surface, Vector3D normal, Vector3D toLight, Vector3D fromBelow)
    {
        if (!surface.Specular)
        {
            return surface.Constant * Math.Max(normal.Dot(toLight), 0);
        }

        // The eye is above the surface, infinitely far away.
        var half = new Vector3D(toLight.X, toLight.Y, toLight.Z + 1);
        double shine = normal.Dot(half == default ? fromBelow : half.Normalize());
        return shine > 0 ? surface.Constant * Power(shine, surface.Exponent) : 0;
    }

    private static double SpotStrength(FilterLight light, Vector3D axis, Vector3D toLight)
    {
        double cosine = -toLight.Dot(axis);
        if (!(cosine > 0) || cosine < light.ConeCosine)
        {
            return 0;
        }

        double strength = Power(cosine, light.Exponent);
        return light.ConeCosine > -1 && cosine < light.ConeCosine + ConeEdge ? strength * (cosine - light.ConeCosine) / ConeEdge : strength;
    }

    private static double Power(double value, double exponent)
    {
        return exponent == 1 ? value : DeterministicMath.Pow(value, exponent);
    }

    private static float Clamp(double value)
    {
        return value > 0 ? (float)Math.Min(value, 1) : 0;
    }
}
