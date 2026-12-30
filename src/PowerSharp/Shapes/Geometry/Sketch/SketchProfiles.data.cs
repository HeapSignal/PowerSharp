// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Shapes.Geometry;

/// <summary>How a sketch style bends the sides of an outline (RR-FMT-025). Lengths are in EMU.</summary>
/// <param name="PieceLength">The longest side that is one curve; a longer one is a chain of them. Infinity for a style with one curve a side.</param>
/// <param name="LineFactor">How far a control point leaves a straight side at most, as a share of the length of its curve.</param>
/// <param name="FirstControl">The nearest place of the first control point, as a share of the length of its curve; the farthest is the middle.</param>
/// <param name="LastControl">The farthest place of the second control point, as a share of the length of its curve; the nearest is the middle.</param>
/// <param name="IsWave">Whether the control points of a straight side lie on one side of it before a joint and on the other one after it, so that the line crosses it at every joint.</param>
/// <param name="CurveFactor">How far a control point of a curved side moves at most, as a share of the shorter one of the last two sides of its control polygon.</param>
/// <param name="SmallestShift">How far such a point moves at least, as a share of the farthest.</param>
internal readonly record struct SketchProfile(double PieceLength, double LineFactor, double FirstControl, double LastControl, bool IsWave, double CurveFactor, double SmallestShift);

/// <summary>
/// The profiles of the sketch styles, read from the coordinates of 1,000 outlines in the PDF files of PowerPoint 16.0 for Windows, which have them to 0.01 pt (T24.23.03). They do not depend on the
/// width of the line.
/// </summary>
internal static class SketchProfiles
{
    /// <summary>The farthest that a control point of the style <c>curved</c> leaves a straight side.</summary>
    internal const double LargestHeight = 170_000;

    private static readonly SketchProfile s_curved = new(double.PositiveInfinity, 0.09, 0.1, 0.9, false, 0.2, 0.06);
    private static readonly SketchProfile s_freehand = new(700_000, 0.05, 0.2, 0.8, false, 0.25, 0.09);
    private static readonly SketchProfile s_scribble = new(600_000, 0.12, 0.2, 0.8, true, 0.3, 0.07);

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
