// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// What a file has as the geometry of a shape with a sketched line (T10.13.03, SR-FMT-055). PowerPoint stores the bent outline as the geometry of the shape and names the one without bends beside the
/// line. The model has the one without bends (<see cref="Shape.DeclaredGeometry"/>); this record keeps the bent one, which is drawn and written as long as the shape has the sketch, the geometry and the
/// size that it was made for.
/// </summary>
/// <param name="Drawn">The geometry of the shape in the file, or <see langword="null"/> when it declares none.</param>
/// <param name="Outline">The geometry without bends; the same object as <paramref name="Drawn"/> when the file has no other.</param>
/// <param name="Sketch">The sketch in the file.</param>
/// <param name="Extent">The size of the shape in the file, or <see langword="null"/> when it declares none.</param>
internal sealed record SketchedGeometry(ShapeGeometry? Drawn, ShapeGeometry? Outline, LineSketch Sketch, Size2D? Extent)
{
    private const double EmuPerPoint = Length.EmuPerPoint;

    /// <summary>Gets a value indicating whether the file has a bent outline.</summary>
    internal bool IsBent => !ReferenceEquals(Drawn, Outline);

    /// <summary>Gets the line style that a shape declares, or <see langword="null"/>.</summary>
    /// <param name="shape">The shape.</param>
    internal static LineSketch? GetSketch(Shape shape)
    {
        ShapeFormat? format = shape switch
        {
            VectorShape autoShape => autoShape.FormatOrNull,
            Connector connector => connector.FormatOrNull,
            PictureShape picture => picture.FormatOrNull,
            _ => null,
        };
        return format?.Line?.Sketch;
    }

    /// <summary>Gets the record of a shape whose geometry is written as it is declared, or <see langword="null"/> when its line has no sketch.</summary>
    /// <param name="shape">The shape.</param>
    internal static SketchedGeometry? AsDeclared(Shape shape)
    {
        return GetSketch(shape) is { } sketch ? new SketchedGeometry(shape.DeclaredGeometry, shape.DeclaredGeometry, sketch, shape.DeclaredTransform?.Extent) : null;
    }

    /// <summary>Tells whether a shape still is as it was read. A shape without bends in its file may have another size, because nothing of the file depends on it.</summary>
    /// <param name="shape">The shape that the record belongs to.</param>
    internal bool IsCurrent(Shape shape)
    {
        return Equals(Outline, shape.DeclaredGeometry)
            && GetSketch(shape) == Sketch
            && (!IsBent || shape.DeclaredTransform?.Extent == Extent);
    }

    /// <summary>Gets the geometry that a shape is drawn with: the bent one of its file while that applies, otherwise the effective one.</summary>
    /// <param name="shape">The shape.</param>
    internal static ShapeGeometry GetDrawn(Shape shape)
    {
        return FindBent(shape) ?? EffectiveGeometryResolver.Default.Get(shape).Value;
    }

    /// <summary>Gets the bent outline that the file has for a shape, or <see langword="null"/> when it has none or when it applies no more.</summary>
    /// <param name="shape">The shape.</param>
    internal static ShapeGeometry? FindBent(Shape shape)
    {
        Shape owner = shape;
        if (shape.DeclaredGeometry is null)
        {
            if (shape.Placeholder is null)
            {
                return null;
            }

            foreach (Shape level in shape.GetPlaceholderChain())
            {
                if (level.DeclaredGeometry is not null)
                {
                    owner = level;
                    break;
                }
            }
        }

        return owner.SketchedGeometry is { IsBent: true } sketched && sketched.IsCurrent(owner) ? sketched.Drawn : null;
    }

    /// <summary>Gets the bent outline that a file has to have as the geometry of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The geometry, or <see langword="null"/> when the shape is written with the geometry that it declares.</returns>
    internal static CustomGeometry? GetWritten(Shape shape)
    {
        if (GetSketch(shape) is not { Type: not SketchedLineStyle.None } sketch)
        {
            return null;
        }

        if (shape.SketchedGeometry is { } sketched && sketched.IsCurrent(shape))
        {
            return sketched.IsBent ? sketched.Drawn as CustomGeometry : null;
        }

        // A connector has no custom geometry; PowerPoint bends the line itself when it draws the shape again.
        return shape is Connector ? null : Bend(shape.CurrentGeometry, shape.GetEffectiveFrame().Value.Extent, sketch, shape.Id);
    }

    /// <summary>Bends a geometry as its sketched line is drawn.</summary>
    /// <param name="geometry">The geometry without bends.</param>
    /// <param name="size">The size of the shape.</param>
    /// <param name="sketch">The style of the line.</param>
    /// <param name="shapeId">The seed of a style without one.</param>
    /// <returns>The bent geometry, or <see langword="null"/> when there is nothing to bend.</returns>
    internal static CustomGeometry? Bend(ShapeGeometry geometry, Size2D size, LineSketch sketch, uint shapeId)
    {
        if (SketchProfiles.Get(sketch) is not { } profile
            || (size.Width.Emu <= 0 && size.Height.Emu <= 0)
            || Math.Max(size.Width.Emu, size.Height.Emu) > GeometryValue.MaxLiteralMagnitude
            || geometry is PresetGeometry { Preset: PresetShape.Unknown } or CustomGeometry { ExceedsLimit: true })
        {
            return null;
        }

        Size2D whole = GetOutlineSize(geometry, size);
        IReadOnlyList<EvaluatedPath> outline = GeometryEvaluator.Evaluate(geometry, whole.Width, whole.Height).Paths;
        if (outline.Count == 0)
        {
            return null;
        }

        var paths = new List<OutlinePath>(2 * outline.Count);
        foreach (EvaluatedPath path in outline)
        {
            // The line takes the first numbers and the fill the next ones, so the two leave each other here and there, as those of PowerPoint do.
            var noise = new SketchNoise(sketch.Seed ?? shapeId);
            if (path.Fill != PathFillMode.None && path.Stroke)
            {
                paths.Add(new OutlinePath(whole.Width.Emu, whole.Height.Emu, PathFillMode.None, true, path.ExtrusionOk, Walk(path, noise)));
                paths.Add(new OutlinePath(whole.Width.Emu, whole.Height.Emu, path.Fill, false, path.ExtrusionOk, Walk(path, noise)));
            }
            else
            {
                paths.Add(new OutlinePath(whole.Width.Emu, whole.Height.Emu, path.Fill, path.Stroke, path.ExtrusionOk, Walk(path, noise)));
            }
        }

        return geometry is CustomGeometry custom
            ? custom with { Handles = [], Paths = paths }
            : Scale(PresetToCustomConverter.Convert((PresetGeometry)geometry, whole.Width, whole.Height), whole) with { Paths = paths };

        List<PathCommand> Walk(EvaluatedPath path, SketchNoise noise)
        {
            var bent = new BentCommands([]);
            var walk = new SketchWalk<BentCommands>(bent, profile, noise);
            foreach (EvaluatedSegment s in path.Segments)
            {
                switch (s.Kind)
                {
                    case SegmentKind.MoveTo:
                        walk.Move(Point(s.X1, s.Y1));
                        break;
                    case SegmentKind.LineTo:
                        walk.Line(Point(s.X1, s.Y1));
                        break;
                    case SegmentKind.QuadTo:
                        walk.Quad(Point(s.X1, s.Y1), Point(s.X2, s.Y2));
                        break;
                    case SegmentKind.CubicTo:
                        walk.Curve(Point(s.X1, s.Y1), Point(s.X2, s.Y2), Point(s.X3, s.Y3));
                        break;
                    default:
                        walk.Close();
                        break;
                }
            }

            return bent.Commands;
        }
    }

    private static Vector2 Point(double x, double y)
    {
        return new Vector2((float)(x / EmuPerPoint), (float)(y / EmuPerPoint));
    }

    /// <summary>
    /// Gets the size that the outline of a shape is computed for. PowerPoint computes a preset without width or height as one that is as wide as high, and presses it flat then: the frame of a flat
    /// frame keeps its thickness (RR-SHP-007), and the bends of its sides across it vanish. A straight line is not pressed: one without height still has its bends.
    /// </summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="size">The size of the shape.</param>
    internal static Size2D GetOutlineSize(ShapeGeometry geometry, Size2D size)
    {
        return geometry is PresetGeometry { Preset: not (PresetShape.Line or PresetShape.LineInverse or PresetShape.StraightConnector1) } && size.Width.Emu == 0 != (size.Height.Emu == 0)
            ? new Size2D(size.Width + size.Height, size.Width + size.Height)
            : size;
    }

    // The sites and the text rectangle as guides that follow the size of the shape, as the paths do; literals would stay where they are when somebody resizes it.
    private static CustomGeometry Scale(CustomGeometry geometry, Size2D size)
    {
        var guides = new List<GeometryGuide>((2 * geometry.ConnectionSites.Count) + 4);
        var sites = new List<ConnectionSite>(geometry.ConnectionSites.Count);
        for (int i = 0; i < geometry.ConnectionSites.Count; i++)
        {
            ConnectionSite site = geometry.ConnectionSites[i];
            string number = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            sites.Add(site with { Position = new GeometryPoint(X("connsiteX" + number, site.Position.X), Y("connsiteY" + number, site.Position.Y)) });
        }

        GeometryTextRect? text = geometry.TextRect is { } rect
            ? new GeometryTextRect(X("textLeft", rect.Left), Y("textTop", rect.Top), X("textRight", rect.Right), Y("textBottom", rect.Bottom))
            : null;
        return geometry with { Guides = guides, ConnectionSites = sites, TextRect = text };

        GeometryValue X(string name, GeometryValue value)
        {
            return Follow(name, value, "w", size.Width);
        }

        GeometryValue Y(string name, GeometryValue value)
        {
            return Follow(name, value, "h", size.Height);
        }

        GeometryValue Follow(string name, GeometryValue value, string side, Length length)
        {
            guides.Add(new GeometryGuide(name, new GuideFormula(GuideOperator.MultiplyDivide, value, GeometryValue.Guide(side), GeometryValue.Of(length.Emu))));
            return GeometryValue.Guide(name);
        }
    }

    // Collects the bent outline as commands with whole EMU.
    private readonly struct BentCommands(List<PathCommand> commands) : ISketchPath
    {
        internal List<PathCommand> Commands { get; } = commands;

        public void MoveTo(Vector2 point)
        {
            Commands.Add(new MoveToCommand(ToEmu(point)));
        }

        public void LineTo(Vector2 end)
        {
            Commands.Add(new LineToCommand(ToEmu(end)));
        }

        public void CubicTo(Vector2 control1, Vector2 control2, Vector2 end)
        {
            Commands.Add(new CubicBezierToCommand(ToEmu(control1), ToEmu(control2), ToEmu(end)));
        }

        public void Close()
        {
            Commands.Add(new CloseCommand());
        }

        private static GeometryPoint ToEmu(Vector2 point)
        {
            return new GeometryPoint(ToEmu(point.X), ToEmu(point.Y));
        }

        private static GeometryValue ToEmu(float value)
        {
            double emu = Math.Round(value * EmuPerPoint, MidpointRounding.AwayFromZero);
            return GeometryValue.Of(double.IsFinite(emu) ? (long)Math.Clamp(emu, -(double)GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude) : 0);
        }
    }
}
