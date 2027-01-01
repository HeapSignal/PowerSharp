// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A part of a surface in one band.</summary>
/// <param name="Band">The band.</param>
/// <param name="Points">The corners.</param>
/// <param name="Lines">The sides that are lines of the grid or between two bands.</param>
/// <param name="Normal">The normal of its triangle.</param>
internal readonly record struct PlottedSurfacePiece(int Band, ArraySegment<ScenePoint> Points, ArraySegment<bool> Lines, ScenePoint Normal);

/// <summary>A surface from the back to the front.</summary>
internal sealed record PlottedSurface(ChartSpace Space, ImmutableArray<PlottedSurfacePiece> Pieces, bool IsReduced);

/// <summary>Draws 3D surface charts (T17.15.04, RR-CHR-122).</summary>
internal sealed class Surface3DFamilyRenderer : SpaceFamilyRenderer
{
    /// <summary>The most cells that are drawn. Each is a shape of its own, and more of them than this are smaller than what can be seen.</summary>
    internal const int MaxCells = 40_000;

    // A cell has two halves, and more parts than that where it is steep.
    private const int MaxPieces = 4 * MaxCells;

    // The width of the edges that close the gaps between two pieces.
    internal const double SeamWidth = 0.3;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return new ThreeDGroupOptions(IsWireframe: group is SurfaceChartGroup { Wireframe: true });
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.SurfaceBands is not { Count: > 0 } bands || SurfaceGrid.Create(context, bands) is not { } grid || !grid.Reduce(Math.Min(MaxCells, context.Input.Limits.MaxSurfaceCells), MaxPieces))
        {
            return null;
        }

        ChartSpace space = grid.Space;
        int width = grid.Columns.Length - 1;
        var cells = new SceneCell[(grid.Rows.Length - 1) * width];
        for (int i = 0; i < cells.Length; i++)
        {
            (int row, int column) = (i / width, i % width);
            (SurfacePoint near, SurfacePoint far) = (grid.GetPoint(row, column), grid.GetPoint(row + 1, column + 1));
            cells[i] = new SceneCell(Math.Min(near.X, far.X), Math.Max(near.X, far.X), 0, space.Box.Height, Math.Min(near.Y, far.Y), Math.Max(near.Y, far.Y));
        }

        MarchingTriangles cutter = grid.CreateCutter();
        var pieces = new PieceSink(grid, context.Group.Options is ThreeDGroupOptions { IsWireframe: true });
        Span<SurfacePoint> corners = stackalloc SurfacePoint[6];
        foreach (int cell in FaceOrdering.GetOrder(cells, space.Projection))
        {
            grid.GetCell(cell / width, cell % width, corners);
            Span<SurfacePoint> first = corners[..3];
            Span<SurfacePoint> second = corners[3..];
            bool isFirstNear = GetDepth(first) < GetDepth(second);
            Add(isFirstNear ? second : first, isFirstNear ? 0 : 2);
            Add(isFirstNear ? first : second, isFirstNear ? 2 : 0);
        }

        return new PlottedSurface(space, pieces.ToImmutable(), grid.IsReduced);

        double GetDepth(ReadOnlySpan<SurfacePoint> triangle)
        {
            double sum = 0;
            foreach (SurfacePoint point in triangle)
            {
                sum += space.Projection.GetDepth(grid.ToSpace(point));
            }

            return sum;
        }

        void Add(ReadOnlySpan<SurfacePoint> triangle, int diagonal)
        {
            if (BarSolids.GetNormal(grid.ToSpace(triangle[0]), grid.ToSpace(triangle[1]), grid.ToSpace(triangle[2])) is { } normal)
            {
                pieces.Normal = normal;
                cutter.Cut(triangle, diagonal, ref pieces);
            }
        }
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedSurface surface)
        {
            return;
        }

        bool isWireframe = group.Options is ThreeDGroupOptions { IsWireframe: true };
        var shading = new FaceShading(surface.Space.Projection, SceneLightKind.Surface, scene.Parameters.Geometry);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, surface.Space.Projection, shading);
            var path = new PathBuilder();
            var lines = new PathBuilder();
            var fills = new Dictionary<(int Band, FaceLight Light), ChartElementStyle>();
            var plainFills = new Dictionary<(int Band, Rgb24 Color), ChartElementStyle>();
            var edges = new ChartElementStyle?[group.BandStyles.Length];
            (int Band, FaceLight Light)? last = null;
            ChartElementStyle? style = null;
            foreach (PlottedSurfacePiece piece in surface.Pieces)
            {
                ChartElementStyle band = group.BandStyles[piece.Band];
                if (!isWireframe)
                {
                    // Neighbors with one color are one shape.
                    FaceLight light = painter.GetLight(piece.Points[0], piece.Normal);
                    if (last != (piece.Band, light))
                    {
                        Flush();
                        last = (piece.Band, light);
                        style = GetFill(piece.Band, band, light);
                    }

                    Add(path, painter, piece.Points);
                }

                if (band.Line is { Fill: not (null or NoFill) } && piece.Lines.AsSpan().Contains(true))
                {
                    Flush();
                    last = null;
                    for (int i = 0; i < piece.Points.Count; i++)
                    {
                        if (piece.Lines[i])
                        {
                            _ = lines.MoveTo(painter.ToVector(piece.Points[i])).LineTo(painter.ToVector(piece.Points[(i + 1) % piece.Points.Count]));
                        }
                    }

                    shapes.Paint(lines.ToPath(), edges[piece.Band] ??= SpaceLine.Get(band) with { Fill = null, Effects = null });
                    _ = lines.Clear();
                }
            }

            Flush();

            // Most triangles have a light of their own, but many of them the same color in the end.
            ChartElementStyle GetFill(int index, ChartElementStyle band, FaceLight light)
            {
                if (band.Fill is SolidFill plain && shapes.Resolve(plain.Color) is { A: >= 1 } color)
                {
                    Rgb24 lit = FaceShading.Shade(color, light);
                    if (!plainFills.TryGetValue((index, lit), out ChartElementStyle? known))
                    {
                        plainFills.Add((index, lit), known = Create(new SolidFill(ColorSpec.FromSrgb(lit))));
                    }

                    return known;
                }

                if (!fills.TryGetValue((index, light), out ChartElementStyle? made))
                {
                    fills.Add((index, light), made = Create(FaceShading.Shade(band.Fill, light, shapes.Resolve)));
                }

                return made;
            }

            ChartElementStyle Create(Fill? fill)
            {
                return new ChartElementStyle(fill, fill is SolidFill solid && shapes.Resolve(solid.Color).A >= 1 ? new LineProperties(Length.FromPoints(SeamWidth)) { Fill = fill } : null);
            }

            void Flush()
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                if (last is not null)
                {
                    shapes.Paint(path.ToPath(), style!);
                    _ = path.Clear();
                }
            }
        });
    }

    private static void Add(PathBuilder path, SolidPainter painter, ReadOnlySpan<ScenePoint> points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 place = painter.ToVector(points[i]);
            _ = i == 0 ? path.MoveTo(place) : path.LineTo(place);
        }

        _ = path.Close();
    }

    /// <summary>Collects the pieces. Their corners are parts of a few arrays, because a steep surface has many thousand pieces.</summary>
    private struct PieceSink(SurfaceGrid grid, bool isWireframe) : ISurfacePieceSink
    {
        // Small enough for the heap of short-lived objects.
        private const int ChunkLength = 2048;

        private readonly ImmutableArray<PlottedSurfacePiece>.Builder _pieces = ImmutableArray.CreateBuilder<PlottedSurfacePiece>(grid.PieceCount);
        private ScenePoint[] _points = [];
        private bool[] _lines = [];
        private int _used;

        /// <summary>Gets or sets the normal of the triangle that is cut.</summary>
        internal ScenePoint Normal { get; set; }

        public void Add(int band, ReadOnlySpan<SurfacePoint> points, int diagonal)
        {
            if (_points.Length - _used < points.Length)
            {
                int length = Math.Max(ChunkLength, points.Length);
                (_points, _lines, _used) = (new ScenePoint[length], new bool[length], 0);
            }

            for (int i = 0; i < points.Length; i++)
            {
                _points[_used + i] = grid.ToSpace(points[i]);
                _lines[_used + i] = grid.IsLine(points, i, diagonal, isWireframe, band);
            }

            _pieces.Add(new PlottedSurfacePiece(band, new ArraySegment<ScenePoint>(_points, _used, points.Length), new ArraySegment<bool>(_lines, _used, points.Length), Normal));
            _used += points.Length;
        }

        internal readonly ImmutableArray<PlottedSurfacePiece> ToImmutable()
        {
            return _pieces.DrainToImmutable();
        }
    }
}

/// <summary>
/// The points of a surface or a contour chart: X along the categories, Y along the series, and the value as its share of the axis, so that logarithmic and
/// reversed axes are as any other.
/// </summary>
internal sealed class SurfaceGrid
{
    private readonly PlottedGroup _group;
    private readonly SurfaceBands _bands;
    private readonly double[] _bounds;
    private readonly double[] _x;
    private readonly GroupAxes _axes;
    private readonly bool _isReversed;
    private readonly bool _areRowsReversed;

    private SurfaceGrid(ChartFamilyContext context, SurfaceBands bands, GroupAxes axes, int columns)
    {
        _group = context.Group;
        _bands = bands;
        _axes = axes;
        Space = context.Layout.Space!;
        _isReversed = axes.ValueAt(bands.Maximum) > axes.ValueAt(bands.Minimum);
        _areRowsReversed = SpaceFamilyRenderer.AreRowsReversed(context);
        _x = [.. Enumerable.Range(0, columns).Select(column => axes.CategoryAt(column))];
        _bounds = [.. Enumerable.Range(0, bands.Count + 1).Select(i => GetShare(bands.GetBound(i)))];
        Rows = [.. Enumerable.Range(0, context.Group.Series.Length)];
        Columns = [.. Enumerable.Range(0, columns)];
    }

    internal ChartSpace Space { get; }

    /// <summary>Gets the series that are used.</summary>
    internal int[] Rows { get; private set; }

    /// <summary>Gets the categories that are used.</summary>
    internal int[] Columns { get; private set; }

    /// <summary>Gets a value indicating whether points were left out.</summary>
    internal bool IsReduced { get; private set; }

    /// <summary>Gets the most pieces that the cells have.</summary>
    internal int PieceCount { get; private set; }

    /// <summary>Creates the grid, which needs two series and two categories.</summary>
    internal static SurfaceGrid? Create(ChartFamilyContext context, SurfaceBands bands)
    {
        ArgumentNullException.ThrowIfNull(context);
        int columns = context.Group.Series.Select(static series => series.Values.Length).DefaultIfEmpty().Max();
        return context.Group.Series.Length < 2 || columns < 2 || context.Layout.Space is not { } space || GroupAxes.Create(space.Flatten(context)) is not { } axes || !double.IsFinite(axes.ValueAt(bands.Minimum))
            ? null
            : new SurfaceGrid(context, bands, axes, columns);
    }

    /// <summary>Takes every second, third or later row and column until there are not more cells and pieces than allowed.</summary>
    internal bool Reduce(int maxCells, int maxPieces)
    {
        MarchingTriangles cutter = CreateCutter();
        (int rows, int columns) = (Rows.Length, Columns.Length);
        for (int step = 1; ; step++)
        {
            (Rows, Columns, IsReduced) = (Take(rows, step), Take(columns, step), step > 1);
            if (((long)Rows.Length - 1) * (Columns.Length - 1) <= maxCells && CountPieces() is var pieces && pieces <= maxPieces)
            {
                PieceCount = (int)pieces;
                return true;
            }

            if (step >= Math.Max(rows, columns))
            {
                return false;
            }
        }

        long CountPieces()
        {
            long count = 0;
            Span<SurfacePoint> corners = stackalloc SurfacePoint[6];
            for (int row = 0; row + 1 < Rows.Length; row++)
            {
                for (int column = 0; column + 1 < Columns.Length; column++)
                {
                    GetCell(row, column, corners);
                    count += cutter.CountPieces(corners[..3]) + cutter.CountPieces(corners[3..]);
                }
            }

            return count;
        }
    }

    /// <summary>Gets what cuts triangles at the bounds of the bands.</summary>
    internal MarchingTriangles CreateCutter()
    {
        return new MarchingTriangles(_bounds[1..^1]);
    }

    internal (SurfacePoint[] First, SurfacePoint[] Second) GetCell(int row, int column)
    {
        return MarchingTriangles.Split(GetPoint(row, column), GetPoint(row, column + 1), GetPoint(row + 1, column + 1), GetPoint(row + 1, column));
    }

    /// <summary>Gets the corners of the two triangles of a cell, one after the other.</summary>
    internal void GetCell(int row, int column, Span<SurfacePoint> corners)
    {
        MarchingTriangles.Split(GetPoint(row, column), GetPoint(row, column + 1), GetPoint(row + 1, column + 1), GetPoint(row + 1, column), corners);
    }

    /// <summary>Gets a point of the grid. A blank is 0.</summary>
    internal SurfacePoint GetPoint(int row, int column)
    {
        ReadOnlySpan<double> values = _group.Series[Rows[row]].Values.Span;
        double value = Columns[column] < values.Length ? values[Columns[column]] : 0;
        double x = _x[Columns[column]];
        return new SurfacePoint(double.IsFinite(x) ? x : 0, SpaceRows.GetMiddle(Space, Rows[row], _areRowsReversed), GetShare(double.IsFinite(value) ? value : 0));
    }

    internal ScenePoint ToSpace(SurfacePoint point)
    {
        return new ScenePoint(point.X, (_isReversed ? 1 - point.Value : point.Value) * Space.Box.Height, point.Y);
    }

    /// <summary>
    /// Tells which sides of a piece are lines. The common side of the halves of a cell is none. In a wireframe the line between two bands belongs to the lower
    /// one only.
    /// </summary>
    internal ImmutableArray<bool> GetLines(SurfacePiece piece, bool isWireframe, int band)
    {
        ImmutableArray<bool>.Builder lines = ImmutableArray.CreateBuilder<bool>(piece.Points.Length);
        for (int i = 0; i < piece.Points.Length; i++)
        {
            lines.Add(IsLine(piece.Points, i, piece.Diagonal, isWireframe, band));
        }

        return lines.MoveToImmutable();
    }

    /// <summary>Tells whether the side of a piece that starts at a corner is a line.</summary>
    internal bool IsLine(ReadOnlySpan<SurfacePoint> points, int index, int diagonal, bool isWireframe, int band)
    {
        if (index == diagonal)
        {
            return false;
        }

        double low = band <= 0 ? double.NaN : _bounds[Math.Min(band, _bounds.Length - 1)];
        SurfacePoint from = points[index];
        SurfacePoint to = points[index + 1 == points.Length ? 0 : index + 1];
        return !(isWireframe && from.Value == low && to.Value == low && from.X != to.X && from.Y != to.Y);
    }

    private double GetShare(double value)
    {
        // Nothing below 0 has a place on a logarithmic axis.
        double place = _axes.ValueAt(value);
        if (double.IsNaN(place))
        {
            return 0;
        }

        // A point beyond the end of the axis is drawn at its end.
        double share = 1 - (place / Space.Box.Height);
        return Math.Clamp(_isReversed ? 1 - share : share, 0, 1);
    }

    // Every step-th index and the last one.
    private static int[] Take(int count, int step)
    {
        return [.. Enumerable.Range(0, (count + step - 2) / step).Select(index => index * step), count - 1];
    }
}
