// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Applies the camera of the 3D formatting of a shape to everything that the shape draws, its text and its two-dimensional effects included
/// (FR-SCN-185, FR-SCN-187, spec 24 section 6.8.1).
/// </summary>
/// <remarks>
/// The view is a matrix that follows the matrix of the shape, so that the parts of the shape are drawn as those of any other. The shape is mirrored first, then seen
/// by the camera, and turned in the plane of the slide last, as the light rig turns with a shape but stays when it is flipped (spec 10 section 6.15).
/// </remarks>
internal static class AffineCameraProjector
{
    // A camera that looks straight at the shape leaves it as it is; the rotations of files are rounded.
    private const float Tolerance = 1e-5f;

    // The share of its area that the front keeps in the view; below it the sides would have to become endless in the space of the shape.
    private const float LeastShare = 0.01f;

    private const float LeastDepth = 0.01f;

    /// <summary>Gets what the camera of a shape makes of the place of the shape.</summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="transform">The matrix from the box of the shape to the page.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <returns>A matrix from the page to the page, or <see langword="null"/> when the shape has no camera or one that changes nothing.</returns>
    internal static Matrix3x2? GetProjection(Shape shape, EffectiveShapeFormat format, Matrix3x2 transform, SizeF size)
    {
        return GetProjection(shape, format.Scene3D.Value, GetSeen(format, size)?.Z, transform, size);
    }

    /// <summary>Gets what a camera makes of the place of a shape or of its text.</summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="scene">The scene with the camera, or <see langword="null"/>.</param>
    /// <param name="z">How far the front is raised towards the viewer.</param>
    /// <param name="transform">The matrix from the box of the shape to the page.</param>
    /// <param name="size">The size of the box in points.</param>
    internal static Matrix3x2? GetProjection(Shape shape, Scene3D? scene, Length? z, Matrix3x2 transform, SizeF size)
    {
        if (scene is null || IsPlain(scene.Camera))
        {
            return null;
        }

        float height = z is { } raised ? (float)raised.ToPoints() : 0;
        Matrix3x2 view = CameraTransform.Create(scene.Camera).GetAffine(size, height);
        Matrix3x2 mirror = GetMirror(shape, size);
        if (IsIdentity(view, size) || !Matrix3x2.Invert(transform, out Matrix3x2 toBox))
        {
            return null;
        }

        return toBox * mirror * view * mirror * transform;
    }

    /// <summary>Gets the matrix that flips the box of a shape as the shape is flipped.</summary>
    internal static Matrix3x2 GetMirror(Shape shape, SizeF size)
    {
        ShapePlacement? frame = shape.GetEffectiveFrame().Value;
        var mirror = new Matrix3x2(1, 0, 0, 1, 0, 0);
        if (frame?.FlipHorizontal == true)
        {
            mirror *= new Matrix3x2(-1, 0, 0, 1, size.Width, 0);
        }

        if (frame?.FlipVertical == true)
        {
            mirror *= new Matrix3x2(1, 0, 0, -1, 0, size.Height);
        }

        return mirror;
    }

    /// <summary>
    /// Gets the 3D format of a shape as its camera sees it. Behind a shape that is turned by more than a quarter the far end stands in place of the front: it is nearer to the viewer by the depth,
    /// and the bevels change places.
    /// </summary>
    internal static Shape3D? GetSeen(EffectiveShapeFormat format, SizeF size)
    {
        Shape3D? body = format.Shape3D.Value;
        if (body is null || format.Scene3D.Value is not { } scene || IsPlain(scene.Camera))
        {
            return body;
        }

        // The face is where the format says, and the outline is behind it by the height of the bevel.
        var height = Length.FromPoints(BackBevel.GetHeight(body.Top));
        Length? outline = height is { Emu: not 0 } ? (body.Z ?? default) - height : body.Z;
        return IsBehind(scene, body, size)
            ? body with { Z = GetExtrusion(body) is { Emu: not 0 } depth ? (outline ?? default) - depth : outline, Top = body.Bottom, Bottom = body.Top }
            : body with { Z = outline };
    }

    /// <summary>
    /// Gets where the back of an extruded shape is seen, as the way there from its front in the space of the shape, before the camera projects it. For a perspective camera it is that of the
    /// middle of the shape.
    /// </summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <returns><see langword="null"/> when there is no extrusion, when the front hides it, or when the camera looks along the front.</returns>
    internal static Vector2? GetDepth(Shape shape, EffectiveShapeFormat format, SizeF size)
    {
        return GetWay(shape, format, size, format.Shape3D.Value?.ExtrusionHeight?.ToPoints() ?? 0);
    }

    /// <summary>Gets the way to the farthest point of the body of a shape, which is behind the extrusion by the height of the bevel there; else as <see cref="GetDepth(Shape, EffectiveShapeFormat, SizeF)"/>.</summary>
    internal static Vector2? GetExtent(Shape shape, EffectiveShapeFormat format, SizeF size)
    {
        return format.Shape3D.Value is null || format.Scene3D.Value is null ? null
            : GetWay(shape, format, size, Math.Max(format.Shape3D.Value.ExtrusionHeight?.ToPoints() ?? 0, 0) + BackBevel.GetHeight(GetSeen(format, size)?.Bottom));
    }

    /// <summary>Gets where the body of a shape is seen from.</summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <param name="isExact">Whether the map of a perspective camera brings the front to the page, and not the parallel view that is closest to it.</param>
    /// <returns><see langword="null"/> when the camera looks along the front, or straight at it from everywhere.</returns>
    internal static Viewpoint? GetViewpoint(Shape shape, EffectiveShapeFormat format, SizeF size, bool isExact)
    {
        float depth = Math.Max((float)(format.Shape3D.Value?.ExtrusionHeight?.ToPoints() ?? 0), 0);
        if (depth <= 0)
        {
            // Only a bevel is behind the front.
            depth = 1;
        }

        if (!isExact || !IsFitted(format.Scene3D.Value!.Camera))
        {
            return GetWay(shape, format, size, depth) is { } way ? Viewpoint.Parallel(way, depth) : null;
        }

        var camera = CameraTransform.Create(format.Scene3D.Value.Camera);
        float height = GetSeen(format, size)?.Z is { } z ? (float)z.ToPoints() : 0;
        if (!(Math.Abs(camera.GetAffine(size, height).GetDeterminant()) > LeastShare * camera.Zoom * camera.Zoom))
        {
            return null;
        }

        Vector3 eye = camera.GetEye(size);
        var middle = new Vector2(size.Width / 2, size.Height / 2);
        float distance = Math.Abs(eye.Z - height);
        return distance > LeastDepth ? Viewpoint.Perspective(new Vector2(eye.X, eye.Y) + middle, distance).Mirror(GetFlip(shape), new Vector2(size.Width, size.Height)) : null;
    }

    /// <summary>Gets where the back of an extrusion is seen when the box is not flipped, see <see cref="GetDepth(Shape, EffectiveShapeFormat, SizeF)"/>.</summary>
    /// <param name="scene">The scene with the camera.</param>
    /// <param name="body">The 3D format with the extrusion.</param>
    /// <param name="size">The size in points of the box that the camera looks at.</param>
    /// <param name="middle">Where the middle of the extruded shape is, from the middle of that box.</param>
    /// <returns><see langword="null"/> also when the camera does not see the front.</returns>
    internal static Vector2? GetDepth(Scene3D? scene, Shape3D? body, SizeF size, Vector2 middle = default)
    {
        return scene is null || body?.ExtrusionHeight is not { Emu: > 0 } extrusion ? null : GetWay(CameraTransform.Create(scene.Camera), size, body.Z is { } z ? (float)z.ToPoints() : 0, (float)extrusion.ToPoints(), middle);
    }

    private static Vector2? GetWay(Shape shape, EffectiveShapeFormat format, SizeF size, double length)
    {
        if (!(length > 0) || format.Scene3D.Value is not { } scene || format.Shape3D.Value is not { } body)
        {
            return null;
        }

        float height = GetSeen(format, size)?.Z is { } z ? (float)z.ToPoints() : 0;
        return GetWay(CameraTransform.Create(scene.Camera), size, height, IsBehind(scene, body, size) ? -(float)length : (float)length, default) is { } way ? way * GetFlip(shape) : null;
    }

    // The length is negative for a camera that sees the shape from behind.
    private static Vector2? GetWay(CameraTransform camera, SizeF size, float height, float length, Vector2 middle)
    {
        Matrix3x2 view = camera.GetAffine(size, height);
        float share = length < 0 ? -view.GetDeterminant() : view.GetDeterminant();
        if (!(share > LeastShare * camera.Zoom * camera.Zoom) || !Matrix3x2.Invert(view, out Matrix3x2 back))
        {
            return null;
        }

        Vector2 seen = camera.Project(new Vector3(middle, height - length), size) - camera.Project(new Vector3(middle, height), size);
        var depth = Vector2.TransformNormal(seen, back);
        return depth.Length() > LeastDepth ? depth : null;
    }

    internal static bool IsBehind(Scene3D scene, Shape3D body, SizeF size)
    {
        return !IsPlain(scene.Camera) && CameraTransform.Create(scene.Camera).GetAffine(size, body.Z is { } z ? (float)z.ToPoints() : 0).GetDeterminant() < 0;
    }

    private static Length GetExtrusion(Shape3D body)
    {
        return body.ExtrusionHeight is { Emu: > 0 } depth ? depth : default;
    }

    private static Vector2 GetFlip(Shape shape)
    {
        ShapePlacement? frame = shape.GetEffectiveFrame().Value;
        return new Vector2(frame?.FlipHorizontal == true ? -1 : 1, frame?.FlipVertical == true ? -1 : 1);
    }

    /// <summary>Tells whether the view of a camera is only fitted, because lines that are parallel in it are not on the slide.</summary>
    internal static bool IsFitted(Camera3D camera)
    {
        return !IsPlain(camera) && CameraTransform.Create(camera).IsPerspective;
    }

    /// <summary>Gets the box around what a rectangle becomes.</summary>
    internal static RectangleF Project(RectangleF box, Matrix3x2 projection)
    {
        var a = Vector2.Transform(new Vector2(box.Left, box.Top), projection);
        var b = Vector2.Transform(new Vector2(box.Right, box.Top), projection);
        var c = Vector2.Transform(new Vector2(box.Left, box.Bottom), projection);
        var d = Vector2.Transform(new Vector2(box.Right, box.Bottom), projection);
        var least = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var most = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        return RectangleF.FromEdges(least.X, least.Y, most.X, most.Y);
    }

    /// <summary>Tells whether a camera is that of nearly every theme and new shape, which changes nothing.</summary>
    internal static bool IsPlain(Camera3D camera)
    {
        return camera.Preset is PresetCamera.OrthographicFront or PresetCamera.Unknown
            && (camera.Rotation is not { } rotation || rotation == default)
            && (camera.Zoom is not { } zoom || zoom.Units == Primitives.Ratio.UnitsPerWhole);
    }

    private static bool IsIdentity(Matrix3x2 view, SizeF size)
    {
        float move = Tolerance * Math.Max(Math.Max(size.Width, size.Height), 1);
        return Math.Abs(view.M11 - 1) < Tolerance && Math.Abs(view.M12) < Tolerance && Math.Abs(view.M21) < Tolerance && Math.Abs(view.M22 - 1) < Tolerance
            && Math.Abs(view.M31) < move && Math.Abs(view.M32) < move;
    }
}
