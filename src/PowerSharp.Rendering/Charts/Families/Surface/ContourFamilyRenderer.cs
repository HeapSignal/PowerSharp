// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>The part of a band with one light.</summary>
/// <param name="Band">The band.</param>
/// <param name="Light">The light, in steps of 1/255.</param>
/// <param name="Path">The area.</param>
internal readonly record struct SurfaceShade(int Band, FaceLight Light, Path Path);

/// <summary>A contour chart as it is drawn.</summary>
/// <param name="Areas">The area of each band.</param>
/// <param name="Lines">The lines of each band.</param>
/// <param name="Shades">The parts of the areas, each with its light.</param>
/// <param name="IsReduced">Whether rows and columns were left out.</param>
internal sealed record PlottedContour(ImmutableArray<Path> Areas, ImmutableArray<Path> Lines, ImmutableArray<SurfaceShade> Shades, bool IsReduced);

/// <summary>Draws contour charts (T17.13.02, RR-CHR-120, RR-CHR-121), as measured in PowerPoint: a surface seen from above, with light from the upper right.</summary>
internal sealed class ContourFamilyRenderer : SpaceFamilyRenderer
{
    /// <summary>The most cells of a grid (spec 17 section 8.2).</summary>
    internal const int MaxCells = 1_000_000;

    // A cell has two halves, and more parts than that where it is steep.
    private const int MaxPieces = 4 * MaxCells;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return new ThreeDGroupOptions(IsWireframe: group is SurfaceChartGroup { Wireframe: true });
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group is { Options: ThreeDGroupOptions options, SurfaceBands: { Count: > 0 } bands } && SurfaceGrid.Create(context, bands) is { } grid && grid.Reduce(Math.Min(MaxCells, context.Input.Limits.MaxSurfaceCells), MaxPieces)
            ? Create(grid, bands.Count, options.IsWireframe, context.Parameters.Geometry)
            : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedContour contour)
        {
            return;
        }

        bool isWireframe = group.Options is ThreeDGroupOptions { IsWireframe: true };
        scene.DrawShapes(shapes =>
        {
            for (int band = contour.Areas.Length - 1; band >= 0 && !isWireframe; band--)
            {
                // A color takes the light itself. Anything else is one shape, with a gray over its parts.
                if (!IsColor(shapes, group.BandStyles[band]))
                {
                    Paint(shapes, contour.Areas[band], group.BandStyles[band] with { Line = null });
                }
            }

            foreach (SurfaceShade shade in contour.Shades)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                ChartElementStyle style = group.BandStyles[shade.Band];
                if (IsColor(shapes, style))
                {
                    Fill? fill = FaceShading.Shade(style.Fill, shade.Light, shapes.Resolve);
                    Paint(shapes, shade.Path, new ChartElementStyle(fill, new LineProperties(Length.FromPoints(Surface3DFamilyRenderer.SeamWidth)) { Fill = fill }));
                }
                else if (shade.Light.GetOverlay() is var (gray, opacity))
                {
                    Paint(shapes, shade.Path, new ChartElementStyle(Fill.Solid(ColorSpec.FromSrgb(gray, gray, gray).WithTransforms([ColorTransform.Alpha(Ratio.FromFraction(opacity))]))));
                }
            }

            for (int band = contour.Lines.Length - 1; band >= 0; band--)
            {
                Paint(shapes, contour.Lines[band], SpaceLine.Get(group.BandStyles[band]) with { Fill = null, Effects = null });
            }
        });
    }

    private static bool IsColor(ChartScene scene, ChartElementStyle style)
    {
        return style is { Overlay: null, Effects: null } && SolidPainter.IsOpaque(style.Fill, color => scene.Resolve(color).A);
    }

    private static void Paint(ChartScene scene, Path path, ChartElementStyle style)
    {
        if (!path.IsEmpty)
        {
            scene.Paint(path, style);
        }
    }

    private static PlottedContour Create(SurfaceGrid grid, int bands, bool isWireframe, ChartGeometryParameters parameters)
    {
        var shading = new FaceShading(grid.Space.Projection, SceneLightKind.Surface, parameters);
        MarchingTriangles cutter = grid.CreateCutter();
        PathBuilder[] areas = NewPaths();
        PathBuilder[] lines = NewPaths();
        var shades = new Dictionary<(int Band, FaceLight Light), int>();
        var shadePaths = new List<PathBuilder>();
        var pieces = new List<SurfacePiece>();
        for (int row = 0; row + 1 < grid.Rows.Length; row++)
        {
            for (int column = 0; column + 1 < grid.Columns.Length; column++)
            {
                (SurfacePoint[] first, SurfacePoint[] second) = grid.GetCell(row, column);
                AddTriangle(first, 2);
                AddTriangle(second, 0);
            }
        }

        return new PlottedContour([.. areas.Select(static path => path.ToPath())], [.. lines.Select(static path => path.ToPath())], [.. shades.OrderBy(static shade => shade.Value).Select(shade => new SurfaceShade(shade.Key.Band, shade.Key.Light, shadePaths[shade.Value].ToPath()))], grid.IsReduced);

        PathBuilder[] NewPaths()
        {
            return [.. Enumerable.Range(0, bands).Select(static _ => new PathBuilder())];
        }

        void AddTriangle(SurfacePoint[] triangle, int diagonal)
        {
            pieces.Clear();
            cutter.Cut(triangle, diagonal, pieces);
            FaceLight light = isWireframe ? FaceLight.None : GetLight(triangle);
            foreach (SurfacePiece piece in pieces)
            {
                ImmutableArray<bool> isLine = grid.GetLines(piece, isWireframe, piece.Band);
                for (int i = 0; i < piece.Points.Length; i++)
                {
                    if (isLine[i])
                    {
                        _ = lines[piece.Band].MoveTo(ToVector(piece.Points[i])).LineTo(ToVector(piece.Points[(i + 1) % piece.Points.Length]));
                    }
                }

                if (!isWireframe)
                {
                    AddPolygon(areas[piece.Band], piece.Points);
                    if (!shades.TryGetValue((piece.Band, light), out int index))
                    {
                        index = shadePaths.Count;
                        shades.Add((piece.Band, light), index);
                        shadePaths.Add(new PathBuilder());
                    }

                    AddPolygon(shadePaths[index], piece.Points);
                }
            }
        }

        // Whole steps keep the number of shapes small, however many cells there are.
        FaceLight GetLight(SurfacePoint[] triangle)
        {
            ScenePoint[] corners = [.. triangle.Select(grid.ToSpace)];
            FaceLight light = BarSolids.GetNormal(corners) is { } normal ? shading.Get(corners[0], normal.Y < 0 ? normal * -1 : normal) : FaceLight.None;
            return new FaceLight(Math.Round(255 * light.Factor) / 255, Math.Round(255 * light.Highlight) / 255);
        }

        void AddPolygon(PathBuilder path, SurfacePoint[] points)
        {
            _ = path.MoveTo(ToVector(points[0]));
            for (int i = 1; i < points.Length; i++)
            {
                _ = path.LineTo(ToVector(points[i]));
            }

            _ = path.Close();
        }

        Vector2 ToVector(SurfacePoint point)
        {
            ChartPlace place = grid.Space.Projection.Project(grid.ToSpace(point));
            return new Vector2((float)place.X, (float)place.Y);
        }
    }
}
