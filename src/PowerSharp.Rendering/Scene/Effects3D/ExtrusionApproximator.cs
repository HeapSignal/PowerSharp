// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The sides of an extruded shape behind its front (FR-SCN-186, spec 24 section 6.8.2): one quad between every side of the flattened outline and its copy at the back, as far as it faces the camera.
/// </summary>
/// <remarks>
/// The quads are drawn in the space of the shape, below the matrix of its camera, so that they join the front whatever the camera does. A camera that looks straight at the shape sees no
/// sides, and one that sees the shape from behind or along its front draws none; the caller reports those.
/// </remarks>
internal static class ExtrusionApproximator
{
    // The color of the sides of a shape whose fill has none, as a picture.
    private static readonly ColorF s_neutral = new(0.5f, 0.5f, 0.5f, 1);

    // How far a side of a curve goes on along the next ones: more than a pixel at 72 dpi, so that the smooth edge between two of them lies on one of them and not on the mean color below.
    private const float Overlap = 1;

    /// <summary>Draws the sides, and the bevel behind them.</summary>
    /// <param name="element">The element.</param>
    /// <param name="silhouette">Its outer and inner edges.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="plain">The one color of the fill, or <see langword="null"/>.</param>
    /// <param name="bevel">The bevel of the end that is away from the viewer, or <see langword="null"/>.</param>
    /// <returns>Whether something was drawn.</returns>
    internal static bool Draw(ElementContext element, Silhouette silhouette, MaterialShading shading, ColorF? plain, Bevel3D? bevel)
    {
        if (GetViewpoint(element) is not { } view || silhouette.SideCount > Silhouette.MaxSides || !(shading.Facing.Opacity > 0))
        {
            return false;
        }

        Shape3D body = GetBody(element)!;
        float depth = body.ExtrusionHeight is { Emu: > 0 } extrusion ? (float)extrusion.ToPoints() : 0;
        Vector2 flip = ThreeDEmitter.GetFlip(element);
        List<Side> sides = depth > 0 ? GetSides(silhouette, view) : [];
        var back = BackBevel.Create(silhouette, view, depth, bevel, shading, flip, element.Page.CancellationToken);
        if (sides.Count == 0 && back is null)
        {
            return false;
        }

        // A bevel has the color of the fill, as that of the front.
        ColorF fill = plain ?? GetColor(element);
        ColorF color = body.ExtrusionColor is { } declared ? element.Page.Colors.Resolve(declared) : fill;
        using BuilderScope transform = element.Builder.Transform(element.Transform);
        using var layer = EmissionScope.Open(element.Builder);
        if (shading.Facing.Opacity < 1)
        {
            element.Builder.PushLayer(new LayerParams(shading.Facing.Opacity, isolated: true));
        }

        back?.Draw(element.Builder, fill);
        DrawSides(element.Builder, sides, view, depth, shading, _ => color, flip);
        return true;
    }

    /// <summary>Draws sides in the space that they are in.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="sides">The sides, from the farthest to the nearest.</param>
    /// <param name="depth">The way from the front to the back.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="colorOf">Gets the color of a side without light.</param>
    /// <param name="flip">Minus 1 for each axis on which the space is flipped, else 1.</param>
    internal static void Draw(DisplayListBuilder builder, List<Side> sides, Vector2 depth, MaterialShading shading, Func<Side, ColorF> colorOf, Vector2 flip)
    {
        using var layer = EmissionScope.Open(builder);
        if (shading.Facing.Opacity < 1)
        {
            builder.PushLayer(new LayerParams(shading.Facing.Opacity, isolated: true));
        }

        DrawSides(builder, sides, Viewpoint.Parallel(depth, 1), 1, shading, colorOf, flip);
    }

    private static void DrawSides(DisplayListBuilder builder, List<Side> sides, Viewpoint view, float depth, MaterialShading shading, Func<Side, ColorF> colorOf, Vector2 flip)
    {
        var colors = new ColorF[sides.Count];
        Vector3 sum = default;
        float total = 0;
        for (int i = 0; i < colors.Length; i++)
        {
            Side side = sides[i];
            colors[i] = shading.Shade(side.Normal.X * flip.X, side.Normal.Y * flip.Y, 0).Apply(colorOf(side));
            float length = Vector2.Distance(side.Start, side.End);
            sum += new Vector3(colors[i].R, colors[i].G, colors[i].B) * length;
            total += length;
        }

        if (sides.Count > 1)
        {
            // All of them in their mean color first, so that nothing shines through where two of them meet.
            var all = new PathBuilder();
            sides.ForEach(side => Append(all, side, view, depth));
            sum /= total;
            builder.FillPath(builder.AddPath(all.ToPath()), builder.AddPaint(new SolidPaint(new ColorF(sum.X, sum.Y, sum.Z, 1))));
        }

        int first = 0;
        while (first < colors.Length)
        {
            var run = new PathBuilder();
            int next = first;
            for (; next < colors.Length && colors[next] == colors[first]; next++)
            {
                Append(run, sides[next], view, depth);
                Vector2 joint = sides[next].End;
                foreach (Vector2 point in sides[next].Overlap)
                {
                    Append(run, sides[next] with { Start = joint, End = point }, view, depth);
                    joint = point;
                }
            }

            builder.FillPath(builder.AddPath(run.ToPath()), builder.AddPaint(new SolidPaint(colors[first])));
            first = next;
        }
    }

    /// <summary>Gets the way from the front of an element to the farthest point behind it in the space of the shape; <see langword="null"/> when the front hides it.</summary>
    internal static Vector2? GetExtent(ElementContext element)
    {
        if (element.Diagram is not null)
        {
            return GetDepth(element) is { } depth && GetBody(element)!.ExtrusionHeight is { } extrusion ? depth * (1 + (BackBevel.GetHeight(GetBody(element)!.Bottom) / (float)extrusion.ToPoints())) : null;
        }

        return element.Shape is VectorShape or Connector or PictureShape ? AffineCameraProjector.GetExtent(element.Shape, element.Format, element.Size) : null;
    }

    /// <summary>Gets the 3D format of an element as its camera sees it, see <see cref="AffineCameraProjector.GetSeen"/>.</summary>
    internal static Shape3D? GetBody(ElementContext element)
    {
        return element.Diagram is null ? AffineCameraProjector.GetSeen(element.Format, element.Size) : element.Format.Shape3D.Value;
    }

    internal static Viewpoint? GetViewpoint(ElementContext element)
    {
        if (element.Diagram is not null)
        {
            return element.IsSeenExactly && GetBody(element)?.ExtrusionHeight is { Emu: > 0 } && element.Diagram.GetViewpoint(element.DiagramHeight, element.Transform) is { } eye ? eye
                : GetDepth(element) is { } depth ? Viewpoint.Parallel(depth, (float)GetBody(element)!.ExtrusionHeight!.Value.ToPoints()) : null;
        }

        return element.Shape is VectorShape or Connector or PictureShape ? AffineCameraProjector.GetViewpoint(element.Shape, element.Format, element.Size, element.IsSeenExactly) : null;
    }

    // Where the back of a shape of a diagram is seen.
    private static Vector2? GetDepth(ElementContext element)
    {
        return element.Diagram!.GetDepth(element.Format.Shape3D.Value, element.Transform, element.Size) is { } depth && Matrix3x2.Invert(element.Transform, out Matrix3x2 toBox) ? Vector2.TransformNormal(depth, toBox) : null;
    }

    /// <summary>Gets the sides that face the camera, from the farthest to the nearest.</summary>
    internal static List<Side> GetSides(Silhouette silhouette, Vector2 depth)
    {
        return GetSides(silhouette, Viewpoint.Parallel(depth, 1));
    }

    /// <summary>Gets the sides that a viewer sees, from the farthest to the nearest.</summary>
    internal static List<Side> GetSides(Silhouette silhouette, Viewpoint view)
    {
        var sides = new List<Side>();
        foreach (Vector2[] loop in silhouette.Loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 start = loop[i];
                Vector2 end = loop[(i + 1) % loop.Length];
                var along = Vector2.Normalize(end - start);

                // The shape is on the right of its sides, and the front covers the sides that look away from the back.
                var normal = new Vector2(along.Y, -along.X);
                if (view.Sees(start, normal))
                {
                    sides.Add(new Side(start, end, normal, view.GetNearness((start + end) / 2)) { Overlap = GetOverlap(loop, i, view) });
                }
            }
        }

        return Sort(sides);
    }

    /// <summary>Gets the points after the end of a side that its overlap goes through, as far as the outline is a curve and faces the camera.</summary>
    private static Vector2[] GetOverlap(Vector2[] loop, int side, Viewpoint view)
    {
        var points = new List<Vector2>();
        float left = Overlap;
        Vector2 from = loop[side];
        Vector2 joint = loop[(side + 1) % loop.Length];
        for (int i = 2; left > 0 && i <= loop.Length; i++)
        {
            Vector2 to = loop[(side + i) % loop.Length];
            var along = Vector2.Normalize(to - joint);
            if (!Silhouette.IsSmooth(Silhouette.GetMiter(Vector2.Normalize(joint - from), along)) || !view.Sees(joint, new Vector2(along.Y, -along.X)))
            {
                break;
            }

            float length = Vector2.Distance(joint, to);
            points.Add(length <= left ? to : joint + (along * left));
            left -= length;
            (from, joint) = (joint, to);
        }

        return [.. points];
    }

    /// <summary>Puts sides into the order from the farthest to the nearest.</summary>
    internal static List<Side> Sort(List<Side> sides)
    {
        // Of two points that are seen at one place, the one farther along the way to the back is nearer to the camera. The order of the outline decides between equal ones.
        int[] order = new int[sides.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => sides[a].Nearness.CompareTo(sides[b].Nearness) is not 0 and var compared ? compared : a.CompareTo(b));
        return [.. Array.ConvertAll(order, index => sides[index])];
    }

    private static void Append(PathBuilder path, Side side, Viewpoint view, float depth)
    {
        _ = path.MoveTo(side.Start).LineTo(side.End).LineTo(view.See(side.End, depth)).LineTo(view.See(side.Start, depth)).Close();
    }

    /// <summary>Gets one color for a fill: the mean of the stops of a gradient, and the foreground of a pattern.</summary>
    private static ColorF GetColor(ElementContext element)
    {
        Fill? fill = element.Shape is PictureShape ? null : element.Format.Fill.Value;
        return GetColor(element.Page, element.Shape is Connector || fill is NoFill ? element.Line.Fill : fill);
    }

    /// <summary>Gets the color of the sides behind a fill.</summary>
    internal static ColorF GetColor(PageBuildState page, Fill? fill)
    {
        switch (fill)
        {
            case SolidFill solid:
                return Opaque(page.Colors.Resolve(solid.Color));
            case PatternFill { Foreground: { } foreground }:
                return Opaque(page.Colors.Resolve(foreground));
            case GradientFill { Stops.Count: > 0 } gradient:
                Vector3 sum = default;
                foreach (Formatting.GradientStop stop in gradient.Stops)
                {
                    ColorF color = page.Colors.Resolve(stop.Color);
                    sum += new Vector3(color.R, color.G, color.B);
                }

                sum /= gradient.Stops.Count;
                return new ColorF(sum.X, sum.Y, sum.Z, 1);
            default:
                return s_neutral;
        }

        static ColorF Opaque(ColorF color)
        {
            return new ColorF(color.R, color.G, color.B, 1);
        }
    }

    /// <summary>A side of the outline that the camera sees.</summary>
    /// <param name="Start">Where it begins, on the front.</param>
    /// <param name="End">Where it ends, on the front.</param>
    /// <param name="Normal">The unit normal, away from the shape.</param>
    /// <param name="Nearness">Grows towards the camera.</param>
    internal readonly record struct Side(Vector2 Start, Vector2 End, Vector2 Normal, float Nearness)
    {
        private readonly Vector2[]? _overlap;

        /// <summary>Gets the points along the outline, after the end, up to which the side is drawn too.</summary>
        internal Vector2[] Overlap
        {
            get => _overlap ?? [];
            init => _overlap = value;
        }

        /// <summary>Tells whether two sides are at one place.</summary>
        public bool Equals(Side other)
        {
            return (Start, End, Normal, Nearness) == (other.Start, other.End, other.Normal, other.Nearness);
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            return HashCode.Combine(Start, End, Normal, Nearness);
        }
    }
}
