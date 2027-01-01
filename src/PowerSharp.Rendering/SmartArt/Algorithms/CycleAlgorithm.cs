// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>cycle</c>: children on a circle or a part of it (FR-SMA-173).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: the circle is the largest whose children fit the box, but not larger than the box itself when it is whole, and
/// <c>diam</c> only makes it smaller; with a rule for it the circle is as large as its children need it. Children shrink until no two of their boxes overlap, turned or not. The rectangle around the children is aligned, not the circle.
/// Measured in PowerPoint for macOS 16.118: neighbors on the circle keep <c>sibSp</c>, which shrinks with them, between their outlines on the line between their
/// centers, and an <c>sp</c> item has a place on the circle like any other child. <c>sp</c> is the same between the child in the center and those on the circle.
/// With a child in the center the circle may be larger than the narrower side of the box. A child that a rule made wider keeps that width at every scale.
/// </remarks>
internal static class CycleAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        // The width and what the text asked for, for each child.
        List<double> widths = pass.Pool.Numbers(item.Children.Count * 2);
        WideContent.Settle(pass, item, slot, item.Parameters.GetEnum(ParameterId.CenterShapeMapping, DiagramCenterShapeMapping.None) == DiagramCenterShapeMapping.FirstNode ? 1 : 0);
        return pass.Flow(item, slot, new Placer(pass, item, slot, widths));
    }

    /// <summary>Gets the angle of a child in degrees, clockwise from the top.</summary>
    /// <param name="index">The index of the child on the circle.</param>
    /// <param name="count">The number of children on the circle.</param>
    /// <param name="start">The angle of the first child.</param>
    /// <param name="span">The angle that the children fill. A whole circle has a step after the last child too.</param>
    internal static double GetAngle(double index, int count, double start, double span)
    {
        int steps = Math.Abs(span) >= 360 ? count : Math.Max(1, count - 1);
        return start + (index * span / steps);
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, double scale, bool probe, List<double> widths)
    {
        bool hasCenter = item.Parameters.GetEnum(ParameterId.CenterShapeMapping, DiagramCenterShapeMapping.None) == DiagramCenterShapeMapping.FirstNode;
        bool turns = item.Parameters.GetEnum(ParameterId.RotationPath, DiagramRotationPath.None) == DiagramRotationPath.AlongPath;
        double start = item.Parameters.GetDouble(ParameterId.StartAngle, 0);
        start = double.IsFinite(start) ? start % 360 : 0;
        double span = Reversal.OfCycle(item);

        int around = hasCenter ? -1 : 0;
        foreach (LayoutItem child in item.Children)
        {
            around += child.Algorithm == AlgorithmType.Connector ? 0 : 1;
        }

        LayoutBlock? center = null;
        List<LayoutBlock> ring = pass.Pool.Blocks(item.Children.Count);
        for (int index = 0; index < item.Children.Count; index++)
        {
            LayoutItem child = item.Children[index];
            if (child.Algorithm == AlgorithmType.Connector)
            {
                continue;
            }

            (double width, double height) = pass.SizeOf(child, slot, scale, scale, cuts: false);
            if (child is { Algorithm: AlgorithmType.Composite, Children.Count: > 0 })
            {
                // A composite without a size of its own has all the room, and its content keeps its size (Windows 16.0.20729, Radial List).
                width = pass.Solver.IsSet(child, ConstraintType.Width) ? width : slot.Width;
                height = pass.Solver.IsSet(child, ConstraintType.Height) ? height : slot.Height;
            }

            child.PathTurn = turns && (!hasCenter || center is not null) ? GetAngle(ring.Count, around, start, span) : 0;
            LayoutBlock block = ArrangeChild(pass, child, width, height, slot, scale, probe, CollectionsMarshal.AsSpan(widths).Slice(index * 2, 2));
            if (hasCenter && center is null)
            {
                center = block;
            }
            else
            {
                ring.Add(block);
            }
        }

        List<(double X, double Y)> points = pass.Pool.Points(ring.Count + 1);
        for (int i = 0; i < ring.Count; i++)
        {
            points.Add(PointAt(GetAngle(i, ring.Count, start, span)));
        }

        List<(double Width, double Height)> connectors = SizeConnectors(pass, item, ring, slot, scale);
        double radius = FindRadius(pass, slot, ring, points, center, Math.Abs(span) >= 360, connectors);
        // Text that asked for more width than its shape got shrinks the space between the shapes, not the shapes (macOS 16.118.1, Diverging Radial).
        double given = 1;
        for (int i = 0; i < widths.Count; i += 2)
        {
            given = widths[i + 1] > 0 ? Math.Min(given, widths[i] / widths[i + 1]) : given;
        }

        double spacing = given * (pass.Solver.IsSet(item, ConstraintType.SiblingSpacing) ? pass.Solver.Get(item, ConstraintType.SiblingSpacing) * scale : 0);
        double centerSpacing = given * (center is not null && pass.Solver.IsSet(item, ConstraintType.Spacing) ? pass.Solver.Get(item, ConstraintType.Spacing) * scale : 0);

        if (pass.Solver.IsSet(item, ConstraintType.Diameter))
        {
            double diameter = Math.Max(0, pass.Solver.Get(item, ConstraintType.Diameter));
            radius = Math.Min(radius, Math.Max(diameter, Math.Min(GetGreatestDiameter(pass, item), 2 * GetLeastRadius(ring, points, center, Math.Abs(span) >= 360, spacing, centerSpacing))) / 2);
        }

        bool fits = radius >= 0;
        radius = Math.Max(0, radius);
        List<PlacedBlock> placed = pass.Pool.Placed(item.Children.Count);
        if (center is not null)
        {
            placed.Add(CenterAt(center, 0, 0));
        }

        for (int i = 0; i < ring.Count; i++)
        {
            double angle = GetAngle(i, ring.Count, start, span);
            placed.Add(CenterAt(ring[i], points[i].X * radius, points[i].Y * radius) with
            {
                Rotation = turns ? angle : 0,
                RadialShift = GetRadialShift(ring[i].Item, i, ring.Count, start, span, radius),
            });
        }

        // Shapes with a negative distance overlap by at most that much.
        fits = fits && !HasOverlap(pass, placed, center is null ? 0 : 1, spacing < 0, centerSpacing < 0) && (centerSpacing == 0 || HasCenterSpacing(placed, centerSpacing)) && (spacing >= 0 || radius >= GetAlternateRadius(ring, points, Math.Abs(span) >= 360) - LayoutPass.Tolerance) && (spacing == 0 || HasSpacing(placed, center is null ? 0 : 1, Math.Abs(span) >= 360, spacing));
        BlockBounds bounds = AddConnectors(BlockBounds.OfContent(placed), placed, center is null ? 0 : 1, connectors);
        double moveX = Alignment.Horizontal(item, slot.Width, bounds.Width) - bounds.Left;
        double moveY = Alignment.Vertical(item, slot.Height, bounds.Height) - bounds.Top;
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(moveX, moveY);
        }

        pass.Solver.Ring = (item, radius * 2);
        ConnectorAlgorithm.Add(pass, item, placed, isRing: true, probe, (moveX, moveY), slot, scale);
        pass.Solver.Ring = null;
        LayoutBlock whole = pass.Pool.Block(item, bounds.Left + moveX, bounds.Top + moveY, bounds.Width, bounds.Height, placed);
        whole.Fits = fits;
        return whole;
    }

    // The width that a text got from its rules is that of its shape at every scale, and text does not ask for more when the circle shrinks.
    private static LayoutBlock ArrangeChild(LayoutPass pass, LayoutItem child, double width, double height, LayoutSlot slot, double scale, bool probe, Span<double> widths)
    {
        if (!child.GrowsWider)
        {
            return pass.ArrangeChild(child, width, height, slot, probe);
        }

        // Nothing is known of a child whose text asked for no width yet.
        bool isKnown = widths[1] > 0;
        if (isKnown && widths[0] * scale > width)
        {
            width = widths[0] * scale;
            height = pass.HeightAt(child, width, height);
        }

        LayoutBlock block = pass.Arrange(child, new LayoutSlot(width, height, scale == 1 ? Math.Max(width, slot.Width) : width, Math.Max(height, slot.Height), Unscaled: slot.Unscaled, WidthsAreFree: scale == 1));
        bool hasShared = pass.Solver.Store.TryGetShared(child, ConstraintType.Width, out _);
        if (scale == 1 && (block.GrewWider || isKnown || hasShared))
        {
            widths[0] = Math.Max(widths[0], block.Width);
            widths[1] = Math.Max(widths[1], Math.Max(block.AskedWidth, block.Width));
            block.GrewWider = true;
        }

        return block;
    }

    // The largest radius at which the children fit the box, or a negative number when they do not fit at all.
    private static double FindRadius(LayoutPass pass, LayoutSlot slot, List<LayoutBlock> ring, List<(double X, double Y)> points, LayoutBlock? center, bool isWhole, List<(double Width, double Height)> connectors)
    {
        double radius = isWhole && ring.Count > 1 && center is null ? Math.Min(slot.Width, slot.Height) / 2 : double.PositiveInfinity;
        if (center is not null)
        {
            Limit(0, slot.Width - center.Width);
            Limit(0, slot.Height - center.Height);
        }

        for (int i = 0; i < ring.Count; i++)
        {
            for (int j = 0; j < ring.Count && pass.Solver.Count(); j++)
            {
                // From the left edge of one to the right edge of the other, where the connector after it may reach farther.
                Limit(points[i].X - points[j].X, slot.Width - (Math.Max(ring[i].Width, connectors[i].Width) + ((ring[j].Width - ring[i].Width) / 2)));
                Limit(points[i].Y - points[j].Y, slot.Height - (Math.Max(ring[i].Height, connectors[i].Height) + ((ring[j].Height - ring[i].Height) / 2)));
            }

            if (center is not null)
            {
                Limit(Math.Abs(points[i].X), slot.Width - ((ring[i].Width + center.Width) / 2));
                Limit(Math.Abs(points[i].Y), slot.Height - ((ring[i].Height + center.Height) / 2));
            }
        }

        return double.IsPositiveInfinity(radius) ? 0 : radius;

        void Limit(double distance, double available)
        {
            if (available < -LayoutPass.Tolerance)
            {
                radius = -1;
            }
            else if (distance > 1e-9)
            {
                radius = Math.Min(radius, Math.Max(0, available) / distance);
            }
        }
    }

    // A rule for the diameter lets the circle grow up to its value, and only as far as the children need it (Windows 16.0.20729).
    private static double GetGreatestDiameter(LayoutPass pass, LayoutItem item)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (rule.Type == ConstraintType.Diameter && rule.For is ConstraintRelationship.Self && RuleApplier.IsUsable(rule))
            {
                double goal = RuleApplier.GetGoal(pass.Solver, item, rule);
                return double.IsNaN(goal) ? 0 : Math.Max(0, goal);
            }
        }

        return 0;
    }

    // The smallest radius at which the children keep their distances.
    private static double GetLeastRadius(List<LayoutBlock> ring, List<(double X, double Y)> points, LayoutBlock? center, bool isWhole, double spacing, double centerSpacing)
    {
        double radius = spacing < 0 ? GetAlternateRadius(ring, points, isWhole) : 0;
        for (int i = 0; i < ring.Count; i++)
        {
            if (center is not null)
            {
                radius = Math.Max(radius, Reach(ring[i], points[i].X, points[i].Y) + Reach(center, points[i].X, points[i].Y) + centerSpacing);
            }

            for (int j = i + 1; j < ring.Count; j++)
            {
                bool areNeighbors = j == i + 1 || (isWhole && i == 0 && j == ring.Count - 1);
                if (areNeighbors || spacing >= 0)
                {
                    radius = Math.Max(radius, GetRadiusFor(points, i, j, GetTouch(ring, points, i, j) + (areNeighbors ? spacing : 0)));
                }
            }
        }

        return radius;
    }

    // A negative distance lets neighbors overlap, but never a child and the one after the next, even when a circle of three makes those neighbors too (Windows 16.0.20729).
    private static double GetAlternateRadius(List<LayoutBlock> ring, List<(double X, double Y)> points, bool isWhole)
    {
        double radius = 0;
        int count = ring.Count;
        for (int i = 0; count > 2 && i < (isWhole ? count : count - 2); i++)
        {
            int other = (i + 2) % count;
            radius = Math.Max(radius, GetRadiusFor(points, i, other, GetTouch(ring, points, i, other)));
        }

        return radius;
    }

    // The distance between the centers of two children that touch.
    private static double GetTouch(List<LayoutBlock> ring, List<(double X, double Y)> points, int one, int other)
    {
        (double x, double y) = (points[other].X - points[one].X, points[other].Y - points[one].Y);
        double length = Math.Sqrt((x * x) + (y * y));
        return length > 1e-9 ? length * (Reach(ring[one], x, y) + Reach(ring[other], x, y)) : 0;
    }

    private static double GetRadiusFor(List<(double X, double Y)> points, int one, int other, double distance)
    {
        (double x, double y) = (points[other].X - points[one].X, points[other].Y - points[one].Y);
        double length = Math.Sqrt((x * x) + (y * y));
        return length > 1e-9 ? distance / length : 0;
    }

    // Whether two shapes overlap that have no distance of their own that allows it.
    private static bool HasOverlap(LayoutPass pass, List<PlacedBlock> placed, int first, bool ringMay, bool centerMay)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            if (i < first ? centerMay : ringMay)
            {
                continue;
            }

            for (int j = i + 1; j < placed.Count && pass.Solver.Count(); j++)
            {
                if (Math.Abs(placed[i].CenterX - placed[j].CenterX) < ((placed[i].Block.Width + placed[j].Block.Width) / 2) - LayoutPass.Tolerance
                    && Math.Abs(placed[i].CenterY - placed[j].CenterY) < ((placed[i].Block.Height + placed[j].Block.Height) / 2) - LayoutPass.Tolerance
                    && !(IsEllipse(placed[i].Block) && IsEllipse(placed[j].Block) && IsApart(placed[i], placed[j], 0)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether the neighbors on the circle are far enough from each other, measured along the line between their centers.
    private static bool HasSpacing(List<PlacedBlock> placed, int first, bool isWhole, double spacing)
    {
        int count = placed.Count - first;
        for (int i = 0; count > 1 && i < (isWhole ? count : count - 1); i++)
        {
            if (!IsApart(placed[first + i], placed[first + ((i + 1) % count)], spacing))
            {
                return false;
            }
        }

        return true;
    }

    // Whether every child on the circle is far enough from the one in the center.
    private static bool HasCenterSpacing(List<PlacedBlock> placed, double spacing)
    {
        for (int i = 1; i < placed.Count; i++)
        {
            if (!IsApart(placed[0], placed[i], spacing))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsApart(PlacedBlock one, PlacedBlock other, double spacing)
    {
        (double x, double y) = (other.CenterX - one.CenterX, other.CenterY - one.CenterY);
        double distance = Math.Sqrt((x * x) + (y * y));
        return distance > 0 && distance * (1 - Reach(one.Block, x, y) - Reach(other.Block, x, y)) >= spacing - LayoutPass.Tolerance;
    }

    // The corners of the boxes of two ellipses may overlap.
    private static bool IsEllipse(LayoutBlock block)
    {
        return block.Item.Instance.Shape?.Type == "ellipse";
    }

    // The part of a line from the center of a shape that is in the shape.
    private static double Reach(LayoutBlock block, double x, double y)
    {
        double across = block.Width > 0 ? Math.Abs(x) * 2 / block.Width : double.PositiveInfinity;
        double down = block.Height > 0 ? Math.Abs(y) * 2 / block.Height : double.PositiveInfinity;
        double size = IsEllipse(block) ? Math.Sqrt((across * across) + (down * down)) : Math.Max(across, down);
        return size > 0 ? 1 / size : 0;
    }

    // A connector with a size takes room on the circle as if it stood at the corner of the shape before it, wherever it is drawn (Windows 16.0.20729).
    private static List<(double Width, double Height)> SizeConnectors(LayoutPass pass, LayoutItem item, List<LayoutBlock> ring, LayoutSlot slot, double scale)
    {
        List<(double Width, double Height)> sizes = pass.Pool.Points(ring.Count);
        int next = 0;
        for (int i = 0; i < item.Children.Count; i++)
        {
            LayoutItem child = item.Children[i];
            if (next < ring.Count && child == ring[next].Item)
            {
                sizes.Add((0, 0));
                next++;
            }
            else if (next > 0 && child.Algorithm == AlgorithmType.Connector)
            {
                (double width, double height) = SizeOfConnector(pass, child, slot, scale);
                sizes[next - 1] = (Math.Max(sizes[next - 1].Width, width), Math.Max(sizes[next - 1].Height, height));
            }
        }

        return sizes;
    }

    private static BlockBounds AddConnectors(BlockBounds bounds, List<PlacedBlock> placed, int first, List<(double Width, double Height)> connectors)
    {
        for (int i = 0; i < connectors.Count; i++)
        {
            var box = BlockBounds.Of(placed[first + i]);
            bounds = new BlockBounds(bounds.Left, bounds.Top, Math.Max(bounds.Right, box.Left + connectors[i].Width), Math.Max(bounds.Bottom, box.Top + connectors[i].Height));
        }

        return bounds;
    }

    // A connector shrinks with the shapes.
    internal static (double Width, double Height) SizeOfConnector(LayoutPass pass, LayoutItem connector, LayoutSlot slot, double scale)
    {
        bool hasSize = pass.Solver.IsSet(connector, ConstraintType.Width) || pass.Solver.IsSet(connector, ConstraintType.Height);
        return hasSize ? pass.SizeOf(connector, slot, scale, scale) : default;
    }

    // custRadScaleRad scales the radius, and custRadScaleInc moves along the circle by a part of the angle between two children.
    private static (double X, double Y) GetRadialShift(LayoutItem child, int index, int count, double start, double span, double radius)
    {
        if (child.Custom is not { } custom || (custom.RadialScale is null && custom.RadialIncrement is null))
        {
            return default;
        }

        (double fromX, double fromY) = PointAt(GetAngle(index, count, start, span));
        (double toX, double toY) = PointAt(GetAngle(index + LayoutUnits.FromCustomFactor(custom.RadialIncrement ?? 0), count, start, span));
        double scale = LayoutUnits.FromCustomFactor(custom.RadialScale ?? 100_000);
        return (radius * ((toX * scale) - fromX), radius * ((toY * scale) - fromY));
    }

    private static PlacedBlock CenterAt(LayoutBlock block, double x, double y)
    {
        return new PlacedBlock(block, x - (block.Width / 2) - block.X, y - (block.Height / 2) - block.Y);
    }

    private static (double X, double Y) PointAt(double degrees)
    {
        (double sine, double cosine) = DeterministicMath.SinCosDegrees(degrees);
        return (sine, -cosine);
    }

    private readonly struct Placer(LayoutPass pass, LayoutItem item, LayoutSlot slot, List<double> widths) : IPlacer
    {
        public LayoutBlock Place(double scale, bool probe)
        {
            return CycleAlgorithm.Place(pass, item, slot, scale, probe, widths);
        }
    }
}
