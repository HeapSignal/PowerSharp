// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>Makes paths of lines and cubic curves from the outlines of glyphs.</summary>
internal static class GlyphPath
{
    /// <summary>Converts an outline.</summary>
    /// <param name="outline">The outline in the space of one em.</param>
    /// <param name="matrix">The matrix to the space of the path.</param>
    /// <returns>The path, or <see langword="null"/> for a glyph without ink.</returns>
    public static PdfPath? Create(Path outline, in PdfMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(outline);
        if (outline.IsEmpty)
        {
            return null;
        }

        ImmutableArray<PdfPathVerb>.Builder verbs = ImmutableArray.CreateBuilder<PdfPathVerb>(outline.Verbs.Length);
        ImmutableArray<PdfPoint>.Builder points = ImmutableArray.CreateBuilder<PdfPoint>(outline.Points.Length);
        int next = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    verbs.Add(PdfPathVerb.Move);
                    points.Add(Next(matrix));
                    break;
                case PathVerb.LineTo:
                    verbs.Add(PdfPathVerb.Line);
                    points.Add(Next(matrix));
                    break;
                case PathVerb.QuadTo:
                    // The same curve as a cubic one, whose control points are two thirds of the way to the one of the quadratic.
                    PdfPoint start = points[^1];
                    PdfPoint control = Next(matrix);
                    PdfPoint end = Next(matrix);
                    verbs.Add(PdfPathVerb.Cubic);
                    points.Add(new PdfPoint(start.X + (2 * (control.X - start.X) / 3), start.Y + (2 * (control.Y - start.Y) / 3)));
                    points.Add(new PdfPoint(end.X + (2 * (control.X - end.X) / 3), end.Y + (2 * (control.Y - end.Y) / 3)));
                    points.Add(end);
                    break;
                case PathVerb.CubicTo:
                    verbs.Add(PdfPathVerb.Cubic);
                    points.Add(Next(matrix));
                    points.Add(Next(matrix));
                    points.Add(Next(matrix));
                    break;
                default:
                    verbs.Add(PdfPathVerb.Close);
                    break;
            }
        }

        return new PdfPath(verbs.ToImmutable(), points.ToImmutable());

        PdfPoint Next(in PdfMatrix matrix)
        {
            Vector2 point = outline.Points[next++];
            return matrix.Transform(point.X, point.Y);
        }
    }
}
