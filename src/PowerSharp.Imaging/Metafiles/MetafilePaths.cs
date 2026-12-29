// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The path operations of the players. A path holds finite points only and the operations of the graphics library throw when a result has others (FR-DLS-013). The numbers of a metafile are not
/// ours, so here such a result is an empty path: a figure outside the range of <see cref="float"/> is not drawn, and the rest of the picture is.
/// </summary>
internal static class MetafilePaths
{
    /// <summary>Transforms a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The path, or an empty one when the matrix or a point of the result is not finite.</returns>
    internal static Path Transform(Path path, in Matrix3x2 matrix)
    {
        if (!MappingTransform.IsFinite(matrix))
        {
            return Path.Empty;
        }

        foreach (Vector2 point in path.Points)
        {
            double x = point.X;
            double y = point.Y;
            if (!float.IsFinite((float)((x * matrix.M11) + (y * matrix.M21) + matrix.M31)) || !float.IsFinite((float)((x * matrix.M12) + (y * matrix.M22) + matrix.M32)))
            {
                return Path.Empty;
            }
        }

        return PathTransform.Transform(path, matrix);
    }

    /// <summary>Gets the outline of a stroke.</summary>
    /// <param name="path">The path.</param>
    /// <param name="style">The pen.</param>
    /// <param name="transform">The matrix of the outline.</param>
    /// <returns>The outline, or an empty path when it does not fit into the range.</returns>
    internal static Path Outline(Path path, StrokeStyle style, in Matrix3x2 transform)
    {
        try
        {
            return Stroker.Stroke(path, style, transform, PathBracket.FlatteningTolerance);
        }
        catch (ArgumentException)
        {
            return Path.Empty;
        }
    }
}
