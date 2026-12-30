// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The bevel around the far end of a shape (RR-FMT-037): behind the depth of the shape its outline becomes smaller along the profile of the preset. A camera that looks straight at the
/// front does not see it, a turned one sees the parts that lean towards it.
/// </summary>
internal sealed class BackBevel
{
    // How far a facet goes on below the nearer one that is drawn after it, so that nothing shines through between them.
    private const float Overlap = 0.3f;

    // The same along a curve, as the bands of the front do.
    private const float OverlapOfCurves = 1;

    /// <summary>The most sides whose bevel follows its profile closely; one with more sides gets the fewest steps.</summary>
    private const int ManySides = 512;

    private static readonly Length s_defaultSize = new(76_200);

    private readonly List<Facet> _facets;

    private BackBevel(List<Facet> facets)
    {
        _facets = facets;
    }

    /// <summary>Gets the parts that the camera sees, from the farthest to the nearest.</summary>
    internal IReadOnlyList<Facet> Facets => _facets;

    /// <summary>Gets how far the outline of a shape is raised towards the viewer. The face is where the format says, and the outline is behind it by the height of the bevel.</summary>
    internal static Length? GetOutline(Shape3D? body)
    {
        var height = Length.FromPoints(GetHeight(body?.Top));
        return height is { Emu: not 0 } ? (body!.Z ?? default) - height : body?.Z;
    }

    /// <summary>Gets how far a bevel goes behind the end of the depth in points; 0 when there is none.</summary>
    internal static float GetHeight(Bevel3D? bevel)
    {
        if (bevel is null || !TryGetSize(bevel, out _, out float height))
        {
            return 0;
        }

        double sum = BevelProfiles.GetStep(bevel.Preset ?? BevelPreset.Circle).Height * BevelProfiles.SampleCount;
        double most = 0;
        foreach (double tilt in BevelProfiles.Get(bevel.Preset ?? BevelPreset.Circle))
        {
            sum += DeterministicMath.Tan(tilt * Math.PI / 180);
            most = Math.Max(most, sum);
        }

        return (float)(most * height / BevelProfiles.SampleCount);
    }

    /// <summary>Gets the parts of a bevel that a camera sees.</summary>
    /// <param name="silhouette">The outer and inner edges of the shape.</param>
    /// <param name="view">Where the shape is seen from.</param>
    /// <param name="depth">The depth of the shape in points, where the bevel begins.</param>
    /// <param name="bevel">The bevel.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="flip">Minus 1 for each axis on which the shape is flipped, else 1.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns><see langword="null"/> when nothing of it is seen.</returns>
    internal static BackBevel? Create(Silhouette silhouette, Viewpoint view, float depth, Bevel3D? bevel, MaterialShading shading, Vector2 flip, CancellationToken cancellationToken)
    {
        if (bevel is null || !TryGetSize(bevel, out float width, out float height) || silhouette.SideCount > Silhouette.MaxSides)
        {
            return null;
        }

        (float Inset, float Depth, double Rise, double Run)[] steps = GetSteps(bevel.Preset ?? BevelPreset.Circle, width, height, silhouette.SideCount > ManySides);
        float reach = Math.Min(width, silhouette.GetInradius(cancellationToken));
        var facets = new List<Facet>();
        foreach (Vector2[] loop in silhouette.Loops)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < loop.Length; i++)
            {
                AddSide(facets, loop, i, steps, reach, depth, view, shading, flip);
            }
        }

        // The end of the bevel is the farthest. The order of the outline decides between equal ones.
        int[] order = new int[facets.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => facets[b].Step.CompareTo(facets[a].Step) is not 0 and var step ? step : facets[a].Nearness.CompareTo(facets[b].Nearness) is not 0 and var near ? near : a.CompareTo(b));
        return facets.Count == 0 ? null : new BackBevel([.. Array.ConvertAll(order, index => facets[index])]);
    }

    /// <summary>Draws the parts in the space of the front.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="color">The color of the shape without light.</param>
    internal void Draw(DisplayListBuilder builder, ColorF color)
    {
        var colors = new ColorF[_facets.Count];
        Vector3 sum = default;
        float total = 0;
        var all = new PathBuilder();
        for (int i = 0; i < colors.Length; i++)
        {
            Facet facet = _facets[i];
            colors[i] = facet.Light.Apply(color);
            float area = MathF.Abs(Cross(facet.C - facet.A, facet.D - facet.B));
            sum += new Vector3(colors[i].R, colors[i].G, colors[i].B) * area;
            total += area;
            Append(all, facet, 0, 0);
        }

        if (!(total > 0))
        {
            return;
        }

        // All of them in their mean color first, as the sides of an extrusion.
        sum /= total;
        builder.FillPath(builder.AddPath(all.ToPath()), builder.AddPaint(new SolidPaint(new ColorF(sum.X, sum.Y, sum.Z, 1))));
        int first = 0;
        while (first < colors.Length)
        {
            var run = new PathBuilder();
            int next = first;
            for (; next < colors.Length && colors[next] == colors[first]; next++)
            {
                Append(run, _facets[next], Overlap, _facets[next].IsCurve ? OverlapOfCurves : 0);
            }

            builder.FillPath(builder.AddPath(run.ToPath()), builder.AddPaint(new SolidPaint(colors[first])));
            first = next;
        }
    }

    private static void AddSide(
        List<Facet> facets, Vector2[] loop, int index, ReadOnlySpan<(float Inset, float Depth, double Rise, double Run)> steps, float reach, float depth, Viewpoint view, MaterialShading shading, Vector2 flip)
    {
        Vector2 start = loop[index];
        Vector2 end = loop[(index + 1) % loop.Length];
        var along = Vector2.Normalize(end - start);
        var before = Vector2.Normalize(start - loop[(index + loop.Length - 1) % loop.Length]);
        var after = Vector2.Normalize(loop[(index + 2) % loop.Length] - end);
        Vector2 startMiter = Silhouette.GetMiter(before, along);
        Vector2 endMiter = Silhouette.GetMiter(along, after);
        float closing = Vector2.Dot(startMiter - endMiter, along);
        float last = closing > 0 ? Math.Min(reach, Vector2.Distance(start, end) / closing) : reach;
        bool isCurve = Silhouette.IsSmooth(endMiter);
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

            // The surface looks away from the front: its normal goes back as far as that of the front bevel goes forward.
            Vector2 slope = view.GetSlope((start + end + ((startMiter + endMiter) * inset)) / 2, depth + height);
            double length = Math.Sqrt((rise * rise) + (run * run));
            if ((rise * Vector2.Dot(normal, slope)) - run > 1e-4 * length)
            {
                facets.Add(new Facet(
                    view.See(start + (startMiter * inset), depth + height),
                    view.See(end + (endMiter * inset), depth + height),
                    view.See(end + (endMiter * toInset), depth + toHeight),
                    view.See(start + (startMiter * toInset), depth + toHeight),
                    shading.Shade(normal.X * flip.X * rise / length, normal.Y * flip.Y * rise / length, -run / length),
                    step,
                    view.GetNearness((start + end) / 2),
                    isCurve));
            }

            (inset, height) = (toInset, toHeight);
        }
    }

    /// <summary>Gets the profile of a bevel in few steps, or <see langword="null"/> when there is no bevel.</summary>
    internal static (float Inset, float Depth, double Rise, double Run)[]? GetSteps(Bevel3D? bevel, int sides)
    {
        return bevel is not null && TryGetSize(bevel, out float width, out float height) ? GetSteps(bevel.Preset ?? BevelPreset.Circle, width, height, sides > ManySides) : null;
    }

    /// <summary>Gets the profile in few steps: where each ends, and how far its surface rises and runs.</summary>
    private static (float Inset, float Depth, double Rise, double Run)[] GetSteps(BevelPreset preset, float width, float height, bool isCoarse)
    {
        // Steps of a point or less, in numbers that divide the samples.
        float size = isCoarse ? 0 : Math.Max(width, height);
        int count = size <= 5 ? 5 : size <= 10 ? 10 : size <= 15 ? 15 : 20;
        ReadOnlySpan<double> profile = BevelProfiles.Get(preset);
        (double upright, double place) = BevelProfiles.GetStep(preset);
        int samples = profile.Length / count;
        double run = (double)width / count;
        var steps = new List<(float Inset, float Depth, double Rise, double Run)>(count + 1);
        double total = 0;
        for (int i = 0; i < count; i++)
        {
            double rise = 0;
            foreach (double tilt in profile.Slice(i * samples, samples))
            {
                rise += DeterministicMath.Tan(tilt * Math.PI / 180) * height / profile.Length;
            }

            total += rise;
            steps.Add(((float)(width * (i + 1) / count), (float)total, rise, run));
            if (upright > 0 && (i + 1) >= place * count)
            {
                total += upright * height;
                steps.Add((steps[^1].Inset, (float)total, upright * height, 0));
                upright = 0;
            }
        }

        return [.. steps];
    }

    private static bool TryGetSize(Bevel3D bevel, out float width, out float height)
    {
        width = (bevel.Width ?? s_defaultSize).ToPagePoints();
        height = (bevel.Height ?? s_defaultSize).ToPagePoints();
        return width > 0 && height > 0;
    }

    private static void Append(PathBuilder path, Facet facet, float near, float along)
    {
        Vector2 onStart = Lengthen(facet.A - facet.D, near);
        Vector2 onEnd = Lengthen(facet.B - facet.C, near);
        Vector2 further = Lengthen(facet.B - facet.A, along);
        _ = path.MoveTo(facet.A + onStart).LineTo(facet.B + onEnd + further).LineTo(facet.C + further).LineTo(facet.D).Close();
    }

    private static Vector2 Lengthen(Vector2 way, float length)
    {
        return length > 0 && way.LengthSquared() > 1e-8f ? Vector2.Normalize(way) * length : Vector2.Zero;
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return (a.X * b.Y) - (a.Y * b.X);
    }

    /// <summary>A flat part of the bevel, where the camera shows it.</summary>
    /// <param name="A">Its start on the side of the front.</param>
    /// <param name="B">Its end there.</param>
    /// <param name="C">Its end on the side of the back.</param>
    /// <param name="D">Its start there.</param>
    /// <param name="Light">The light on it.</param>
    /// <param name="Step">The number of the step of the profile, from the outline to the back.</param>
    /// <param name="Nearness">Grows towards the camera.</param>
    /// <param name="IsCurve">Whether the outline goes on smoothly after it.</param>
    internal readonly record struct Facet(Vector2 A, Vector2 B, Vector2 C, Vector2 D, SurfaceLight Light, int Step, float Nearness, bool IsCurve);
}
