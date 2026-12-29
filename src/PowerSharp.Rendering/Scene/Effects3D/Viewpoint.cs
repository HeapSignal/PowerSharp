// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Where the body behind the front of a shape is seen from, in the space of the front: a point behind the front is drawn where the line from it to the viewer meets the front (RR-FMT-037).
/// </summary>
/// <remarks>
/// The matrix or the map of the camera then brings the front with everything behind it to its place. A parallel camera moves all points of one depth by the same way; with a perspective
/// one they come closer to the point of the front that is opposite the eye.
/// </remarks>
internal readonly record struct Viewpoint
{
    private readonly Vector2 _point;
    private readonly float _depth;
    private readonly float _height;

    private Viewpoint(Vector2 point, float depth, float height)
    {
        _point = point;
        _depth = depth;
        _height = height;
    }

    /// <summary>Gets a value indicating whether a perspective camera looks at the body.</summary>
    internal bool IsPerspective => _height > 0;

    /// <summary>Sees the body with a parallel camera.</summary>
    /// <param name="way">The way that a point goes which is <paramref name="depth"/> points behind the front.</param>
    /// <param name="depth">A depth above 0.</param>
    internal static Viewpoint Parallel(Vector2 way, float depth)
    {
        return new Viewpoint(way, depth, 0);
    }

    /// <summary>Sees the body from a point.</summary>
    /// <param name="eye">The point of the front that is opposite the eye.</param>
    /// <param name="height">The distance of the eye from the front, above 0.</param>
    internal static Viewpoint Perspective(Vector2 eye, float height)
    {
        return new Viewpoint(eye, 1, height);
    }

    /// <summary>Gets where a point is drawn that lies behind a point of the front.</summary>
    internal Vector2 See(Vector2 point, float depth)
    {
        return IsPerspective ? point + ((_point - point) * (depth / (_height + depth)))
            : depth == _depth ? point + _point
            : point + (_point * (depth / _depth));
    }

    /// <summary>Gets the direction to the viewer from a point behind the front: how far it goes along the front for each point towards the viewer.</summary>
    internal Vector2 GetSlope(Vector2 point, float depth)
    {
        return IsPerspective ? (_point - point) / (_height + depth) : _point / _depth;
    }

    /// <summary>Tells whether the viewer sees a side that goes straight back from the front.</summary>
    /// <param name="start">Its start on the front.</param>
    /// <param name="normal">Its unit normal, away from the shape.</param>
    internal bool Sees(Vector2 start, Vector2 normal)
    {
        const float Least = 1e-4f;
        Vector2 way = IsPerspective ? _point - start : _point;
        return Vector2.Dot(normal, way) > Least * way.Length();
    }

    /// <summary>Gets a number that grows from the farthest to the nearest side. Of two points that are seen at one place, the one farther along the way to the back is nearer to the camera.</summary>
    internal float GetNearness(Vector2 point)
    {
        return IsPerspective ? -Vector2.Distance(_point, point) : Vector2.Dot(point, _point);
    }

    /// <summary>Mirrors the space of the front.</summary>
    /// <param name="flip">Minus 1 for each axis that is mirrored, else 1.</param>
    /// <param name="size">The size of the box in the middle of which the mirrors are.</param>
    internal Viewpoint Mirror(Vector2 flip, Vector2 size)
    {
        return IsPerspective ? new Viewpoint((_point * flip) + (Vector2.Max(-flip, Vector2.Zero) * size), _depth, _height) : new Viewpoint(_point * flip, _depth, 0);
    }
}
