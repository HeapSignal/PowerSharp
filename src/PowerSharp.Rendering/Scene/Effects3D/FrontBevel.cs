// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The top bevel of a shape that a turned camera sees (RR-FMT-037): the outline rises along the profile of the preset towards the viewer, up to the face, which is seen beside the outline. A camera
/// that looks straight at the shape sees the flat bands of <see cref="BevelShader"/>.
/// </summary>
internal sealed class FrontBevel
{
    // How far a facet goes on below the one that is drawn after it.
    private const float Overlap = 0.3f;

    private readonly List<Facet> _behind = [];
    private readonly List<Facet> _before = [];
    private readonly Path _face;
    private readonly SurfaceLight _facing;

    private FrontBevel(Path face, SurfaceLight facing)
    {
        (_face, _facing) = (face, facing);
    }

    /// <summary>Gets the parts of a bevel that a camera sees.</summary>
    /// <param name="silhouette">The outer and inner edges of the shape.</param>
    /// <param name="view">Where the shape is seen from.</param>
    /// <param name="bevel">The bevel.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="flip">Minus 1 for each axis on which the shape is flipped, else 1.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns><see langword="null"/> when there is no bevel.</returns>
    internal static FrontBevel? Create(Silhouette silhouette, Viewpoint view, Bevel3D? bevel, MaterialShading shading, Vector2 flip, CancellationToken cancellationToken)
    {
        if (BackBevel.GetSteps(bevel, silhouette.SideCount) is not { } steps || silhouette.SideCount > Silhouette.MaxSides)
        {
            return null;
        }

        float reach = Math.Min(steps[^1].Inset, silhouette.GetInradius(cancellationToken));
        var face = new PathBuilder();
        var facets = new List<(Facet Facet, bool IsBehind)>();
        foreach (Vector2[] loop in silhouette.Loops)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 inner = AddSide(facets, loop, i, steps, reach, view, shading, flip);
                _ = i == 0 ? face.MoveTo(inner) : face.LineTo(inner);
            }

            _ = face.Close();
        }

        var result = new FrontBevel(face.ToPath(), shading.Facing);
        foreach ((Facet facet, bool isBehind) in facets)
        {
            (isBehind ? result._behind : result._before).Add(facet);
        }

        result._behind.Sort(Compare);
        result._before.Sort(Compare);
        return result;
    }

    // The order of the outline decides between facets that are equally near.
    private static int Compare(Facet a, Facet b)
    {
        return a.Nearness.CompareTo(b.Nearness) is not 0 and var near ? near : a.Order.CompareTo(b.Order);
    }

    /// <summary>Draws the bevel and the face in the space of the outline.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="color">Gets the color of the surface for a light on it.</param>
    /// <param name="line">The same for the line, or <see langword="null"/>.</param>
    /// <param name="lineWidth">The width of the line inside of the silhouette.</param>
    internal void Draw(DisplayListBuilder builder, Func<SurfaceLight, ColorF> color, Func<SurfaceLight, ColorF>? line, float lineWidth)
    {
        // Something of the color of the face is below, so that nothing shines through where two parts meet.
        PaintId front = builder.AddPaint(new SolidPaint(color(_facing)));
        var all = new PathBuilder();
        _behind.ForEach(facet => Append(all, facet, 0));
        _before.ForEach(facet => Append(all, facet, 0));
        var below = all.ToPath();
        if (!below.IsEmpty)
        {
            builder.FillPath(builder.AddPath(below), front);
        }

        Draw(builder, _behind);
        builder.FillPath(builder.AddPath(_face), front);
        Draw(builder, _before);

        void Draw(DisplayListBuilder target, List<Facet> facets)
        {
            int first = 0;
            while (first < facets.Count)
            {
                ColorF shown = GetColor(facets[first]);
                var run = new PathBuilder();
                int next = first;
                for (; next < facets.Count && GetColor(facets[next]) == shown; next++)
                {
                    Append(run, facets[next], Overlap);
                }

                target.FillPath(target.AddPath(run.ToPath()), target.AddPaint(new SolidPaint(shown)));
                first = next;
            }
        }

        ColorF GetColor(in Facet facet)
        {
            return line is not null && facet.Inset < lineWidth ? line(facet.Light) : color(facet.Light);
        }
    }

    // Returns where the face begins at the start of the side.
    private static Vector2 AddSide(
        List<(Facet Facet, bool IsBehind)> facets, Vector2[] loop, int index, ReadOnlySpan<(float Inset, float Depth, double Rise, double Run)> steps, float reach, Viewpoint view, MaterialShading shading, Vector2 flip)
    {
        Vector2 start = loop[index];
        Vector2 end = loop[(index + 1) % loop.Length];
        var along = Vector2.Normalize(end - start);
        Vector2 startMiter = Silhouette.GetMiter(Vector2.Normalize(start - loop[(index + loop.Length - 1) % loop.Length]), along);
        Vector2 endMiter = Silhouette.GetMiter(along, Vector2.Normalize(loop[(index + 2) % loop.Length] - end));
        float closing = Vector2.Dot(startMiter - endMiter, along);
        float last = closing > 0 ? Math.Min(reach, Vector2.Distance(start, end) / closing) : reach;
        var normal = new Vector2(along.Y, -along.X);
        (float inset, float height) = (0, 0);
        for (int step = 0; step < steps.Length && inset < last; step++)
        {
            (float toInset, float toHeight, double rise, double run) = steps[step];
            if (toInset > last)
            {
                toHeight = height + ((toHeight - height) * (last - inset) / (toInset - inset));
                toInset = last;
            }

            Vector2 middle = (start + end + ((startMiter + endMiter) * ((inset + toInset) / 2))) / 2;
            float side = Vector2.Dot(normal, view.GetSlope(middle, -height));
            double length = Math.Sqrt((rise * rise) + (run * run));
            if ((rise * side) + run > 1e-4 * length)
            {
                var facet = new Facet(
                    view.See(start + (startMiter * inset), -height),
                    view.See(end + (endMiter * inset), -height),
                    view.See(end + (endMiter * toInset), -toHeight),
                    view.See(start + (startMiter * toInset), -toHeight),
                    shading.Shade(normal.X * flip.X * rise / length, normal.Y * flip.Y * rise / length, run / length),
                    (inset + toInset) / 2,
                    view.GetNearness(middle),
                    facets.Count,
                    side < 0);
                facets.Add((facet, side < 0));
            }

            (inset, height) = (toInset, toHeight);
        }

        return view.See(start + (startMiter * inset), -height);
    }

    // The side that is drawn first goes on below the next one: inwards behind the face, outwards before it.
    private static void Append(PathBuilder path, in Facet facet, float overlap)
    {
        Vector2 onStart = Lengthen(facet.D - facet.A, overlap);
        Vector2 onEnd = Lengthen(facet.C - facet.B, overlap);
        _ = facet.GoesInwards
            ? path.MoveTo(facet.A).LineTo(facet.B).LineTo(facet.C + onEnd).LineTo(facet.D + onStart).Close()
            : path.MoveTo(facet.A - onStart).LineTo(facet.B - onEnd).LineTo(facet.C).LineTo(facet.D).Close();
    }

    private static Vector2 Lengthen(Vector2 way, float length)
    {
        return length > 0 && way.LengthSquared() > 1e-8f ? Vector2.Normalize(way) * length : Vector2.Zero;
    }

    /// <summary>A flat part of the bevel, where the camera shows it: from A to B on the side of the outline, from D to C on that of the face.</summary>
    private readonly record struct Facet(Vector2 A, Vector2 B, Vector2 C, Vector2 D, SurfaceLight Light, float Inset, float Nearness, int Order, bool GoesInwards);
}
