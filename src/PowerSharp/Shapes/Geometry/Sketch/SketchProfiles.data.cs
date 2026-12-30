// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Shapes.Geometry;

/// <summary>How a sketch style bends the sides of an outline (RR-FMT-025).</summary>
/// <param name="PieceLength">The length in points from which on a straight side has one curve more, or infinity for one curve a side.</param>
/// <param name="LineFactor">How far a control point leaves a straight side at most, as a share of the length of its curve.</param>
/// <param name="CurveFactor">How far a control point of a curved side moves at most, as a share of the distance between the ends of the curve.</param>
/// <param name="LastControl">The place of the second control point at most, as a share of the length of its curve.</param>
internal readonly record struct SketchProfile(float PieceLength, float LineFactor, float CurveFactor, float LastControl);

/// <summary>
/// The profiles of the sketch styles, read from 540 rectangles and ellipses of 6 to 800 pt that PowerPoint 16.118 for macOS sketched itself (T10.13.03). They do not depend on the width of the line.
/// </summary>
internal static class SketchProfiles
{
    /// <summary>The longest straight side whose curves are higher when it is longer.</summary>
    internal const float LongestGrowingSide = 150;

    /// <summary>How far two curves of a straight side meet from the place that divides it evenly, as a share of the length of a curve.</summary>
    internal const float JointFactor = 0.06f;

    private static readonly SketchProfile s_curved = new(float.PositiveInfinity, 4 / 45f, 4 / 45f, 0.9f);
    private static readonly SketchProfile s_freehand = new(60, 0.049f, 0.1f, 0.8f);
    private static readonly SketchProfile s_scribble = new(48, 0.118f, 0.127f, 0.8f);

    /// <summary>Gets the profile of a style, or <see langword="null"/> for a line that is not sketched.</summary>
    internal static SketchProfile? Get(LineSketch? sketch)
    {
        return sketch?.Type switch
        {
            SketchedLineStyle.Curved => s_curved,
            SketchedLineStyle.Freehand => s_freehand,
            SketchedLineStyle.Scribble => s_scribble,
            _ => null,
        };
    }
}
