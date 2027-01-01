// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// A quick look at outlines that do not touch each other or themselves, which most letters and shapes are: it answers for them what the winding numbers of
/// <see cref="SweepLine"/> tell, without the subdivision.
/// </summary>
/// <remarks>
/// The outlines are snapped to the grid of the subdivision. When no two edges meet but where one follows the other, each outline is a simple polygon, and the
/// winding numbers are those outside and inside of each polygon. Snap rounding moves no vertex across an edge, so it can close a region and never makes one
/// with another winding number: what is found here holds for the edges that the subdivision would give.
/// </remarks>
internal static class DisjointOutlines
{
    // The pairs of edges that are compared for each edge of the input, in the mean, before the subdivision is the better way.
    private const int MaxPairsPerEdge = 64;

    private const int MaxKept = 16 * 1024;

    [ThreadStatic]
    private static Workspace? s_workspace;

    /// <summary>Tells whether outlines certainly have no winding number but -1, 0 and 1.</summary>
    /// <param name="points">The flattened points.</param>
    /// <param name="subpaths">The subpaths, each a closed polygon.</param>
    /// <param name="gridStep">The step of the grid of the subdivision; positive and finite.</param>
    /// <returns><see langword="false"/> when edges meet, when outlines lie in each other in the same direction, or when it would take too long to find out.</returns>
    public static bool WindOnce(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, float gridStep)
    {
        Workspace space = s_workspace ?? new Workspace();
        s_workspace = null;
        space.Reset(points.Length, subpaths.Length);
        bool result = Snap(space, points, subpaths, gridStep) && AreApart(space) && WindingsAreSingle(space);
        if (Math.Max(points.Length, subpaths.Length) <= MaxKept)
        {
            s_workspace = space;
        }

        return result;
    }

    // Snaps the points and leaves out those that fall on the one before. An outline that has no area has edges on each other, so it is not for this class.
    private static bool Snap(Workspace space, ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, float gridStep)
    {
        double step = gridStep;
        GridPoint[] vertices = space.Vertices;
        int count = 0;
        foreach (FlatSubpath subpath in subpaths)
        {
            int start = count;
            foreach (Vector2 point in points.Slice(subpath.Start, subpath.Count))
            {
                double x = Math.Round(point.X / step, MidpointRounding.ToEven);
                double y = Math.Round(point.Y / step, MidpointRounding.ToEven);
                if (!(Math.Abs(x) <= SweepLine.MaxGridCoordinate) || !(Math.Abs(y) <= SweepLine.MaxGridCoordinate))
                {
                    return false;
                }

                var vertex = new GridPoint((int)x, (int)y);
                if (count == start || vertex != vertices[count - 1])
                {
                    vertices[count++] = vertex;
                }
            }

            while (count - start > 1 && vertices[count - 1] == vertices[start])
            {
                count--;
            }

            if (count - start < 2)
            {
                // A point has no edge.
                count = start;
                continue;
            }

            if (count - start == 2)
            {
                return false;
            }

            space.Rings[space.RingCount++] = CreateRing(vertices, start, count);
        }

        space.VertexCount = count;
        return true;
    }

    private static Ring CreateRing(GridPoint[] vertices, int start, int end)
    {
        int first = start;
        int right = vertices[start].X;
        int bottom = vertices[start].Y;
        int top = bottom;
        for (int i = start + 1; i < end; i++)
        {
            GridPoint vertex = vertices[i];
            if (vertex.X < vertices[first].X || (vertex.X == vertices[first].X && vertex.Y < vertices[first].Y))
            {
                first = i;
            }

            right = Math.Max(right, vertex.X);
            bottom = Math.Min(bottom, vertex.Y);
            top = Math.Max(top, vertex.Y);
        }

        return new Ring(start, end, first, right, bottom, top);
    }

    // Compares every edge with those whose ranges in x meet its own.
    private static bool AreApart(Workspace space)
    {
        int count = space.VertexCount;
        Span<Edge> edges = space.Edges.AsSpan(0, count);
        Span<ulong> order = space.Order.AsSpan(0, count);
        ReadOnlySpan<GridPoint> vertices = space.Vertices;
        foreach (Ring ring in space.Rings.AsSpan(0, space.RingCount))
        {
            for (int i = ring.Start; i < ring.End; i++)
            {
                GridPoint p = vertices[i];
                GridPoint q = vertices[i + 1 == ring.End ? ring.Start : i + 1];
                bool forward = p.X != q.X ? p.X < q.X : p.Y < q.Y;
                edges[i] = forward ? new Edge(p, q, i, ring.Start, ring.End) : new Edge(q, p, i, ring.Start, ring.End);
                order[i] = ((ulong)((uint)edges[i].From.X ^ 0x8000_0000u) << 32) | (uint)i;
            }
        }

        order.Sort();
        Span<Edge> active = space.Active.AsSpan(0, count);
        int activeCount = 0;
        long pairs = ((long)count * MaxPairsPerEdge) + 1024;
        foreach (ulong key in order)
        {
            ref readonly Edge edge = ref edges[(int)(uint)key];
            int low = Math.Min(edge.From.Y, edge.To.Y);
            int high = Math.Max(edge.From.Y, edge.To.Y);
            pairs -= activeCount;
            if (pairs < 0)
            {
                return false;
            }

            int kept = 0;
            for (int i = 0; i < activeCount; i++)
            {
                ref readonly Edge other = ref active[i];
                if (other.To.X < edge.From.X)
                {
                    continue;
                }

                if (Math.Min(other.From.Y, other.To.Y) <= high && Math.Max(other.From.Y, other.To.Y) >= low && Meet(edge, other))
                {
                    return false;
                }

                if (kept != i)
                {
                    active[kept] = other;
                }

                kept++;
            }

            active[kept] = edge;
            activeCount = kept + 1;
        }

        return true;
    }

    // Whether two edges have a point in common, other than the one where one of them follows the other.
    private static bool Meet(in Edge a, in Edge b)
    {
        if (a.RingStart == b.RingStart)
        {
            int distance = Math.Abs(a.Index - b.Index);
            if (distance == 1 || distance == a.RingEnd - a.RingStart - 1)
            {
                // They share one vertex. On one line they go on from it, or lie on each other.
                long cross = (((long)a.To.X - a.From.X) * ((long)b.To.Y - b.From.Y)) - (((long)a.To.Y - a.From.Y) * ((long)b.To.X - b.From.X));
                return cross == 0 && a.To != b.From && b.To != a.From;
            }
        }

        return !IsOnOneSide(a, b) && !IsOnOneSide(b, a);
    }

    // Whether an edge lies on one side of the line through another one, without touching it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOnOneSide(in Edge line, in Edge edge)
    {
        long from = Side(line.From, line.To, edge.From);
        long to = Side(line.From, line.To, edge.To);
        return (from > 0 && to > 0) || (from < 0 && to < 0);
    }

    // At most 2^61 in magnitude.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Side(GridPoint from, GridPoint to, GridPoint point)
    {
        return (((long)to.X - from.X) * ((long)point.Y - from.Y)) - (((long)to.Y - from.Y) * ((long)point.X - from.X));
    }

    // The polygons are simple and apart, so the winding number outside of one is that of its leftmost vertex in the others, and inside there is one turn more.
    private static bool WindingsAreSingle(Workspace space)
    {
        Span<Ring> rings = space.Rings.AsSpan(0, space.RingCount);
        ReadOnlySpan<GridPoint> vertices = space.Vertices;
        rings.Sort((a, b) => space.Vertices[a.First].X.CompareTo(space.Vertices[b.First].X));
        Span<int> active = space.ActiveRings.AsSpan(0, rings.Length);
        int activeCount = 0;
        long steps = ((long)space.VertexCount * MaxPairsPerEdge) + 1024;
        for (int r = 0; r < rings.Length; r++)
        {
            ref readonly Ring ring = ref rings[r];
            GridPoint first = vertices[ring.First];
            GridPoint previous = vertices[ring.First == ring.Start ? ring.End - 1 : ring.First - 1];
            GridPoint next = vertices[ring.First + 1 == ring.End ? ring.Start : ring.First + 1];
            int outside = 0;
            int kept = 0;
            steps -= activeCount;
            for (int i = 0; i < activeCount; i++)
            {
                ref readonly Ring other = ref rings[active[i]];
                if (other.Right <= first.X)
                {
                    continue;
                }

                active[kept++] = active[i];
                if (other.Bottom < first.Y && other.Top > first.Y)
                {
                    steps -= other.End - other.Start;
                    outside += Winding(vertices[other.Start..other.End], first);
                }
            }

            if (steps < 0)
            {
                return false;
            }

            active[kept] = r;
            activeCount = kept + 1;
            int inside = outside + (Side(previous, first, next) > 0 ? 1 : -1);
            if (outside is < -1 or > 1 || inside is < -1 or > 1)
            {
                return false;
            }
        }

        return true;
    }

    private static int Winding(ReadOnlySpan<GridPoint> polygon, GridPoint point)
    {
        int winding = 0;
        GridPoint from = polygon[^1];
        foreach (GridPoint to in polygon)
        {
            if (from.Y <= point.Y != to.Y <= point.Y)
            {
                long side = Side(from, to, point);
                if (to.Y > from.Y)
                {
                    winding += side > 0 ? 1 : 0;
                }
                else
                {
                    winding -= side < 0 ? 1 : 0;
                }
            }

            from = to;
        }

        return winding;
    }

    // An edge with its ends in the order of x, then y; its place among all edges and that of its ring.
    private readonly record struct Edge(GridPoint From, GridPoint To, int Index, int RingStart, int RingEnd);

    // The vertices of an outline, its leftmost vertex (the lowest of those), and its box.
    private readonly record struct Ring(int Start, int End, int First, int Right, int Bottom, int Top);

    private sealed class Workspace
    {
        public GridPoint[] Vertices { get; private set; } = [];

        public Edge[] Edges { get; private set; } = [];

        public Edge[] Active { get; private set; } = [];

        public ulong[] Order { get; private set; } = [];

        public Ring[] Rings { get; private set; } = [];

        public int[] ActiveRings { get; private set; } = [];

        public int VertexCount { get; set; }

        public int RingCount { get; set; }

        public void Reset(int points, int subpaths)
        {
            VertexCount = 0;
            RingCount = 0;
            if (Vertices.Length < points)
            {
                int size = Math.Max(points, Math.Min(2 * Vertices.Length, MaxKept));
                Vertices = new GridPoint[size];
                Edges = new Edge[size];
                Active = new Edge[size];
                Order = new ulong[size];
            }

            if (Rings.Length < subpaths)
            {
                int size = Math.Max(subpaths, Math.Min(2 * Rings.Length, MaxKept));
                Rings = new Ring[size];
                ActiveRings = new int[size];
            }
        }
    }
}
