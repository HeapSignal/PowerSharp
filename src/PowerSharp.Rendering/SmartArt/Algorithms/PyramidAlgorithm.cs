// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>pyra</c>: levels on top of each other that get wider toward the base (FR-SMA-174).</summary>
/// <remarks>
/// The levels are measured in PowerPoint 16.0 build 20625: the pyramid is as wide as its box without the part of the accents (<c>pyraAcctRatio</c>, 0.33 by
/// default), also when there are none; levels with a height of their own make it smaller in the same proportion; <c>linDir</c> <c>fromT</c> turns it upside down.
/// PowerPoint does not take a definition of ours that names its accents, so their places are those of its own Basic Pyramid (PowerPoint for macOS 16.118): the
/// background begins at the narrow corner of its level and follows its slope, and the text begins at the wide corner.
/// </remarks>
internal static class PyramidAlgorithm
{
    // The text of a level has 65 % of its width, and all of it in the level with the point (Windows 16.0.20729).
    private const double LevelTextInset = 0.175;

    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        return pass.Flow(item, slot, new Placer(pass, item, slot, item.Pyramid ??= new PyramidParts([.. item.Children.Where(static child => !SpaceAlgorithm.IsGap(child) || child is { Algorithm: AlgorithmType.Space, Instance.HasShape: true })], PyramidAccents.Of(item))));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, PyramidParts parts, bool probe)
    {
        LayoutItem[] levels = parts.Levels;
        List<double> heights = pass.Pool.Numbers(levels.Length);
        double sum = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            // A container without a height has that of the pyramid (Windows 16.0.20729, Basic Pyramid with one level).
            heights[i] = levels[i].Algorithm == AlgorithmType.Space && !pass.Solver.IsSet(levels[i], ConstraintType.Height) ? ConstraintSolver.DefaultSize
                : levels[i].Children.Count > 0 && !pass.Solver.IsSet(levels[i], ConstraintType.Height) ? slot.Height
                : Math.Max(0, pass.Solver.Get(levels[i], ConstraintType.Height));
            sum += heights[i];
        }

        double shrink = sum > slot.Height ? slot.Height / sum : 1;
        double height = sum * shrink;
        double ratio = Math.Clamp(pass.Solver.Get(item, ConstraintType.PyramidAccentRatio), 0, 1);
        double whole = slot.Height > 0 ? slot.Width * height / slot.Height : 0;
        double width = whole * (1 - ratio);

        // The point is at the top unless the levels run down from it.
        bool pointsDown = item.Parameters.GetEnum(ParameterId.LinearDirection, DiagramLinearDirection.FromBottom) == DiagramLinearDirection.FromTop;
        bool firstAtTop = item.Parameters.GetEnum(ParameterId.TextDirection, DiagramTextDirection.FromTop) == DiagramTextDirection.FromTop;
        PyramidAccents accents = parts.Accents;
        bool hasAccents = accents.IsUsed && ratio > 0;
        double pyramidLeft = hasAccents && accents.IsBefore ? whole - width : 0;
        double left = Alignment.Horizontal(item, slot.Width, hasAccents ? whole : width);
        double top = Alignment.Vertical(item, slot.Height, height);
        List<PlacedBlock> placed = pass.Pool.Placed(levels.Length);
        for (int i = 0; i < levels.Length; i++)
        {
            placed.Add(default);
        }

        double from = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            // Without accents the level of a container still has its part of the pyramid (Windows 16.0.20729, Basic Pyramid).
            int index = firstAtTop ? i : levels.Length - 1 - i;
            double size = heights[index] * shrink;
            double near = height > 0 ? from / height : 0;
            double far = height > 0 ? (from + size) / height : 0;
            double levelWidth = width * (pointsDown ? 1 - near : far);
            double inset = width * (far - near) / 2;
            double x = pyramidLeft + ((width - levelWidth) / 2);
            double shorter = Math.Min(levelWidth, size);
            bool hasParts = hasAccents || levels[index].Children.Any(accents.IsLevel);
            var level = new Level(levelWidth, size, shorter > 0 ? inset / shorter : 0, pointsDown, pointsDown ? i == levels.Length - 1 : i == 0);
            placed[index] = new PlacedBlock(ArrangeLevel(pass, levels[index], slot, level, probe, hasParts ? accents : null, hasAccents ? x : 0, hasAccents ? whole : levelWidth, inset), left + (hasAccents ? 0 : x), top + from)
            {
                Rotation = pointsDown && !hasParts && levels[index].Algorithm is AlgorithmType.Text or AlgorithmType.Space ? 180 : 0,
            };
            from += size;
        }

        return pass.Pool.Block(item, left, top, hasAccents ? whole : width, height, placed);
    }

    private static LayoutBlock ArrangeLevel(LayoutPass pass, LayoutItem child, LayoutSlot slot, Level level, bool probe, PyramidAccents? accents, double x, double whole, double inset)
    {
        if (accents is null)
        {
            // Only a shape that is a level itself gets the slope. What is in a container has the places that the container gives it.
            return child.Algorithm is AlgorithmType.Text or AlgorithmType.Space
                ? ArrangeShape(pass, child, level, probe)
                : pass.ArrangeChild(child, level.Width, level.Height, slot with { Width = level.Width, Height = level.Height }, probe);
        }

        List<PlacedBlock> blocks = pass.Pool.Placed(child.Children.Count);
        foreach (LayoutItem part in child.Children)
        {
            bool isBackground = part.Name == accents.Background;
            if (isBackground || part.Name == accents.Text)
            {
                // A stack of texts begins at the base of the pyramid.
                double ratio = pass.Solver.Get(child.Parent!, ConstraintType.PyramidAccentRatio);
                double corner = isBackground ? inset : 0;
                double edge = accents.IsStacked && !isBackground ? whole * (accents.IsBefore ? ratio : 1 - ratio) : accents.IsBefore ? x + corner : x + level.Width - corner;
                double start = accents.IsBefore ? 0 : Math.Min(edge, whole);
                double width = accents.IsBefore ? Math.Max(0, edge) : whole - start;
                part.TextInset = isBackground ? null : 0;
                LayoutBlock block = pass.ArrangeChild(part, width, level.Height, slot with { Width = width, Height = level.Height }, probe);
                blocks.Add(new PlacedBlock(isBackground ? Slope(pass, block, inset, level, accents.IsBefore) : block, start, 0) { Rotation = isBackground && IsTurned(part, level) ? 180 : 0 });
            }
            else if (part.Name == accents.Level || string.IsNullOrEmpty(accents.Level))
            {
                blocks.Add(new PlacedBlock(ArrangeShape(pass, part, level, probe), x, 0) { Rotation = level.PointsDown && part.Algorithm is AlgorithmType.Text or AlgorithmType.Space ? 180 : 0 });
            }
            else
            {
                part.TextInset = part.Algorithm != AlgorithmType.Text ? null : level.HasPoint ? 0 : LevelTextInset;
                blocks.Add(new PlacedBlock(pass.ArrangeChild(part, level.Width, level.Height, slot with { Width = level.Width, Height = level.Height }, probe), x, 0));
            }
        }

        return pass.Pool.Block(child, 0, 0, whole, level.Height, blocks);
    }

    // The background of an accent lies along the slope of its level. In a pyramid whose point is at the top it is turned by half a circle.
    private static LayoutBlock Slope(LayoutPass pass, LayoutBlock block, double inset, Level level, bool isBefore)
    {
        if (block.Item.Instance.Shape?.Type != "nonIsoscelesTrapezoid")
        {
            return block;
        }

        double shorter = Math.Min(block.Width, block.Height);
        double slope = shorter > 0 ? inset / shorter : 0;
        List<double> adjustments = pass.Pool.Numbers(2);
        adjustments[level.PointsDown != isBefore ? 0 : 1] = slope;
        LayoutBlock sloped = pass.Pool.Block(block.Item, block.X, block.Y, block.Width, block.Height, block.Children);
        sloped.Adjustments = adjustments;
        return sloped;
    }

    private static bool IsTurned(LayoutItem background, Level level)
    {
        return !level.PointsDown && background.Instance.Shape?.Type == "nonIsoscelesTrapezoid";
    }

    // The shape of a level: a trapezoid gets the slope of the pyramid.
    private static LayoutBlock ArrangeShape(LayoutPass pass, LayoutItem item, Level level, bool probe)
    {
        bool isSloped = item.Instance.Shape?.Type == "trapezoid";
        List<double> adjustments = pass.Pool.Numbers(1);
        adjustments[0] = level.Slope;
        if (isSloped && item.Sloped?.Adjustment != level.Slope)
        {
            // The text has to fit into the trapezoid that is drawn, not into the one of the definition (Windows 16.0.20729).
            item.Sloped = (level.Slope, OutputGeometry.Get(item, adjustments));
        }

        LayoutBlock block = pass.Arrange(item, new LayoutSlot(level.Width, level.Height, level.Width, level.Height, probe));
        if (!isSloped)
        {
            return block;
        }

        LayoutBlock trapezoid = pass.Pool.Block(item, 0, 0, block.Width, block.Height, block.Children);
        (trapezoid.OverflowPt, trapezoid.PrimaryPt, trapezoid.SecondaryPt, trapezoid.Adjustments) = (block.OverflowPt, block.PrimaryPt, block.SecondaryPt, adjustments);
        return trapezoid;
    }

    private readonly record struct Level(double Width, double Height, double Slope, bool PointsDown, bool HasPoint);

    private readonly struct Placer(LayoutPass pass, LayoutItem item, LayoutSlot slot, PyramidParts parts) : IPlacer
    {
        public LayoutBlock Place(double scale, bool probe)
        {
            return PyramidAlgorithm.Place(pass, item, slot, parts, probe);
        }
    }
}

/// <summary>What a pyramid consists of, which no scale changes.</summary>
/// <param name="Levels">Its levels in the order of the presentation tree.</param>
/// <param name="Accents">The names of the shapes beside a level.</param>
internal sealed record PyramidParts(LayoutItem[] Levels, PyramidAccents Accents);

internal sealed record PyramidAccents(string? Level, string? Background, string? Text, bool IsBefore, bool IsStacked, bool IsUsed)
{
    /// <summary>Tells whether a part is the shape of a level.</summary>
    internal bool IsLevel(LayoutItem part)
    {
        return !string.IsNullOrEmpty(Level) && string.Equals(part.Name, Level, StringComparison.Ordinal);
    }

    internal static PyramidAccents Of(LayoutItem item)
    {
        string? level = Name(ParameterId.PyramidLevelNode);
        string? background = Name(ParameterId.PyramidAccentBackgroundNode);
        string? text = Name(ParameterId.PyramidAccentTextNode);
        return new PyramidAccents(
            level,
            background,
            text,
            item.Parameters.GetEnum(ParameterId.PyramidAccentPosition, DiagramPyramidAccentPosition.Before) == DiagramPyramidAccentPosition.Before,
            item.Parameters.GetEnum(ParameterId.PyramidAccentTextMargin, DiagramPyramidAccentTextMargin.Step) == DiagramPyramidAccentTextMargin.Stack,
            item.Children.Any(child => child.Children.Any(part => IsNamed(part, background) || IsNamed(part, text))));

        string? Name(ParameterId id)
        {
            return item.Parameters.TryGetValue(id, out string? name) ? name : null;
        }

        static bool IsNamed(LayoutItem part, string? name)
        {
            return !string.IsNullOrEmpty(name) && string.Equals(part.Name, name, StringComparison.Ordinal);
        }
    }
}
