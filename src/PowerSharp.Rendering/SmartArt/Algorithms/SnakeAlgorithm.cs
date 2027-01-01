// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>snake</c>: children in rows or columns that wrap (FR-SMA-172).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: with <c>bkpt</c> <c>endCnv</c> children go on to the next line when the line is full, at the largest scale at which all
/// lines fit; <c>bal</c> puts the root of the number of children into each line, rounded up; <c>fixed</c> puts <c>bkPtFixedVal</c>. <c>sp</c> is the distance of
/// the lines, and children with <c>sp</c> or <c>conn</c> the distance in a line, where they do not end it. A child that is a container takes part in the scaling
/// with the size that its content had without a scale, also for the constraints that refer to it: when the content did not fill it, the smaller box counts for the
/// lines and for the places in the child, but not for the sizes in it. Whether the lines fit is decided with the distance <c>sp</c> of the unscaled sizes
/// (macOS 16.118.1).
/// </remarks>
internal static class SnakeAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        // Every layout of the item has the same tiles; what an earlier one left in them is forgotten here.
        item.Tiles ??= [.. item.Children.Where(static child => child.Algorithm == AlgorithmType.Composite && child.Children.Count > 0).Select(static child => new SnakeTile(child))];
        foreach (SnakeTile tile in item.Tiles)
        {
            tile.Reset(pass.Solver);
        }

        return pass.Flow(item, slot, new Placer(pass, item, slot, item.Tiles, pass.Pool.Numbers(item.Children.Count + 1)));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, SnakeTile[] tiles, List<double> distances, double scale, bool probe)
    {
        List<LayoutBlock> blocks = pass.Pool.Blocks(item.Children.Count);
        foreach (SnakeTile tile in tiles)
        {
            if (scale < 1)
            {
                tile.Shrink(pass.Solver, scale);
            }
            else
            {
                tile.Reset(pass.Solver);
            }
        }

        if (scale < 1)
        {
            return Place(pass, item, slot, scale, probe, distances, blocks);
        }

        distances[0] = pass.Solver.Get(item, ConstraintType.Spacing);
        for (int i = 0; i < item.Children.Count; i++)
        {
            distances[i + 1] = SpaceAlgorithm.IsGap(item.Children[i]) ? pass.Solver.Get(item.Children[i], ConstraintType.Width) : 0;
        }

        LayoutBlock whole = Place(pass, item, slot, scale, probe, distances, blocks);
        foreach (SnakeTile tile in tiles)
        {
            tile.Measure(pass, slot, blocks);
        }

        return whole;
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, double scale, bool probe, List<double> distances, List<LayoutBlock> blocks)
    {
        double declared = distances[0];
        bool isRow = item.Parameters.GetEnum(ParameterId.FlowDirection, DiagramFlowDirection.Row) == DiagramFlowDirection.Row;
        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;
        int count = 0;
        List<(double Length, double Thickness)> sizes = pass.Pool.Points(item.Children.Count);
        foreach (LayoutItem child in item.Children)
        {
            (double width, double height) = pass.SizeOf(child, slot, scale, scale, cuts: false);
            if (scale < 1 && SpaceAlgorithm.IsGap(child))
            {
                // The space in a line shrinks from its full width, whatever became of the shapes that it follows (Windows 16.0.20729, Captioned Pictures).
                width = distances[blocks.Count + 1] * scale;
            }

            LayoutBlock block = pass.ArrangeChild(child, width, height, slot, probe);
            blocks.Add(block);
            bool countsBox = scale < 1 && child.Algorithm == AlgorithmType.Composite && child.Children.Count > 0;
            (width, height) = countsBox ? (Math.Max(width, block.Width), Math.Max(height, block.Height)) : (block.Width, block.Height);
            sizes.Add(isRow ? (width, height) : (height, width));
            count += SpaceAlgorithm.IsGap(child) ? 0 : 1;
        }

        List<SnakeLine> lines = Break(pass, item, blocks, sizes, count, boxLength);
        (double boxesLength, double boxesThickness) = Measure(lines, Math.Max(0, declared) * scale);

        // PowerPoint keeps op="equ" up with the smaller sizes; without it the distance is that of the unscaled sizes.
        bool isKept = KeepsSpacing(pass.Solver, item);
        double between = Math.Max(0, isKept ? pass.Solver.Get(item, ConstraintType.Spacing) : declared) * scale;
        for (int i = 0; i < blocks.Count; i++)
        {
            sizes[i] = isRow ? (blocks[i].Width, blocks[i].Height) : (blocks[i].Height, blocks[i].Width);
        }

        Fill(lines, blocks, sizes);

        (double length, double thickness) = Measure(lines, between);

        List<PlacedBlock> placed = PlaceLines(pass, item, blocks, lines, isRow, length, thickness, between);
        double left = Alignment.Horizontal(item, slot.Width, isRow ? length : thickness);
        double top = Alignment.Vertical(item, slot.Height, isRow ? thickness : length);
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(left, top);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false, probe);
        LayoutBlock whole = pass.Pool.Block(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed);
        whole.Fits = boxesLength <= boxLength + LayoutPass.FitTolerance && boxesThickness <= boxThickness + LayoutPass.FitTolerance;

        // Full lines do not end the search: with other breaks a larger scale can fit.
        whole.Slack = boxThickness - boxesThickness;
        return whole;
    }

    private static (double Length, double Thickness) Measure(List<SnakeLine> lines, double between)
    {
        (double length, double thickness) = (0, 0);
        foreach (SnakeLine line in lines)
        {
            (length, thickness) = (Math.Max(length, line.Length), thickness + line.Thickness);
        }

        return (length, (Math.Max(0, lines.Count - 1) * between) + thickness);
    }

    private static List<SnakeLine> Break(LayoutPass pass, LayoutItem item, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes, int count, double boxLength)
    {
        int perLine = item.Parameters.GetEnum(ParameterId.Breakpoint, DiagramBreakpoint.EndOfCanvas) switch
        {
            DiagramBreakpoint.Balanced => Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count))),
            DiagramBreakpoint.Fixed => Math.Max(1, item.Parameters.GetInteger(ParameterId.BreakpointFixedValue, 2)),
            _ => 0,
        };
        List<SnakeLine> lines = pass.Pool.Lines(blocks.Count);
        double gap = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            double size = sizes[i].Length;
            if (SpaceAlgorithm.IsGap(blocks[i].Item))
            {
                gap += size;
                continue;
            }

            if (lines.Count == 0 || (perLine > 0 ? lines[^1].Count >= perLine : lines[^1].Length + gap + size > boxLength + LayoutPass.FitTolerance))
            {
                lines.Add(new SnakeLine(i, 0, 0, 0, 0));
                gap = 0;
            }

            SnakeLine line = lines[^1];
            lines[^1] = line with { Last = i, Count = line.Count + 1, Length = line.Length + gap + size };
            gap = 0;
        }

        Fill(lines, blocks, sizes);
        return lines;
    }

    // The length and the thickness of each line from the sizes of its shapes and of the space between them.
    private static void Fill(List<SnakeLine> lines, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            SnakeLine line = lines[i];
            (double length, double thickness, double gap) = (0, double.NegativeInfinity, 0);
            for (int j = line.First; j <= line.Last; j++)
            {
                if (SpaceAlgorithm.IsGap(blocks[j].Item))
                {
                    gap += sizes[j].Length;
                    continue;
                }

                (length, thickness, gap) = (length + (gap + sizes[j].Length), Math.Max(thickness, sizes[j].Thickness), 0);
            }

            lines[i] = line with { Length = length, Thickness = thickness };
        }
    }

    private static List<PlacedBlock> PlaceLines(LayoutPass pass, LayoutItem item, List<LayoutBlock> blocks, List<SnakeLine> lines, bool isRow, double length, double thickness, double between)
    {
        (bool fromRight, bool fromBottom) = Reversal.OfSnake(item);
        bool alternates = item.Parameters.GetEnum(ParameterId.ContinueDirection, DiagramContinueDirection.SameDirection) == DiagramContinueDirection.ReverseDirection;
        bool centersLast = item.Parameters.GetEnum(ParameterId.Offset, DiagramOffset.Offset) == DiagramOffset.Center;
        List<PlacedBlock> placed = pass.Pool.Placed(blocks.Count);
        foreach (LayoutBlock block in blocks)
        {
            // Space shows only through the distance of its neighbors.
            placed.Add(SpaceAlgorithm.IsGap(block.Item) ? new PlacedBlock(pass.Pool.Block(block.Item, 0, 0, 0, block.Height), 0, 0) : new PlacedBlock(block, 0, 0));
        }

        double start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            SnakeLine line = lines[i];
            double indent = centersLast && i > 0 && i == lines.Count - 1 ? (length - line.Length) / 2 : 0;
            double offset = 0;
            double gap = 0;
            for (int index = line.First; index <= line.Last; index++)
            {
                LayoutBlock block = blocks[index];
                if (SpaceAlgorithm.IsGap(block.Item))
                {
                    gap += isRow ? block.Width : block.Height;
                    continue;
                }

                offset += gap;
                gap = 0;
                double along = indent + offset;
                offset += isRow ? block.Width : block.Height;
                if (alternates && i % 2 == 1)
                {
                    along = length - along - (isRow ? block.Width : block.Height);
                }

                double across = start + Alignment.Across(item, isRow, line.Thickness, isRow ? block.Height : block.Width);
                (double x, double y) = isRow ? (along, across) : (across, along);
                x = fromRight ? (isRow ? length : thickness) - x - block.Width : x;
                y = fromBottom ? (isRow ? thickness : length) - y - block.Height : y;
                placed[index] = new PlacedBlock(block, x - block.X, y - block.Y);
            }

            start += line.Thickness + between;
        }

        return placed;
    }

    // The distance of the lines stays equal to another length in every step of the search.
    internal static bool KeepsSpacing(ConstraintSolver solver, LayoutItem item)
    {
        return solver.Store.FindAssignment(item, ConstraintType.Spacing)?.Constraint.Operator == BoolOperator.Equal;
    }

    private readonly struct Placer(LayoutPass pass, LayoutItem item, LayoutSlot slot, SnakeTile[] tiles, List<double> distances) : IPlacer
    {
        public LayoutBlock Place(double scale, bool probe)
        {
            return SnakeAlgorithm.Place(pass, item, slot, tiles, distances, scale, probe);
        }
    }
}

/// <summary>A line of shapes with the space between them.</summary>
/// <param name="First">The index of its first shape among the children.</param>
/// <param name="Last">The index of its last shape.</param>
/// <param name="Count">The number of its shapes, without the space.</param>
/// <param name="Length">Its length.</param>
/// <param name="Thickness">The thickness of its thickest shape.</param>
internal readonly record struct SnakeLine(int First, int Last, int Count, double Length, double Thickness);

/// <summary>
/// A container in the lines. When the lines have to shrink, its size becomes that of its content without a scale: the places in it follow the smaller box, and
/// the sizes in it keep to what they were in the declared box.
/// </summary>
internal sealed class SnakeTile(LayoutItem item)
{
    private readonly List<(LayoutItem Item, ConstraintType Type, double Value, bool IsFixed)> _sizes = [];
    private (double Width, double Height)? _whole;
    private double _squeeze = 1;

    internal void Reset(ConstraintSolver solver)
    {
        solver.Store.Replace(item, ConstraintType.Width, null);
        solver.Store.Replace(item, ConstraintType.Height, null);
        foreach ((LayoutItem child, ConstraintType type, _, _) in _sizes)
        {
            solver.Store.Fix(child, type, null);
        }

        _sizes.Clear();
        _whole = null;
    }

    internal void Measure(LayoutPass pass, LayoutSlot slot, List<LayoutBlock> blocks)
    {
        LayoutBlock block = blocks[item.Parent!.Children.IndexOf(item)];
        if (block is not { Width: > 0, Height: > 0 })
        {
            return;
        }

        double ratio = item.Parameters.GetDouble(ParameterId.AspectRatio, 0);
        _whole = (block.Width, block.Height);
        _squeeze = 1;
        if (ratio > 0 && Math.Min(block.Squeeze.X, block.Squeeze.Y) is > 0 and < 1 and var squeeze)
        {
            // The content was larger than the box with the aspect ratio: what it covers after it got smaller counts for the lines, and its sizes stay as small as they are (Windows 16.0.20729).
            _squeeze = squeeze;
            if (SnakeAlgorithm.KeepsSpacing(pass.Solver, item.Parent))
            {
                // Every step of PowerPoint's search changes the boxes then, and the next ones too, so they are not even alike in one picture. The full size of the content, squeezed twice,
                // comes close to the result (Picture Strips).
                _whole = (block.Width / block.Squeeze.X, block.Height / block.Squeeze.Y);
                _squeeze = squeeze * squeeze;
            }
        }

        (double width, double height) = pass.SizeOf(item, slot, 1, 1, cuts: false);
        (width, height) = FrameFitter.FitAspect(width, height, ratio);
        pass.Solver.Give(item, width, height);
        foreach (LayoutItem child in item.Children)
        {
            foreach (ConstraintType type in (ReadOnlySpan<ConstraintType>)[ConstraintType.Width, ConstraintType.Height])
            {
                // Without an aspect ratio, content that had to get smaller is fitted into the smaller box once more, and its sizes follow that box (Windows 16.0.20729).
                bool isFittedAgain = !(ratio > 0) && (type == ConstraintType.Width ? block.Squeeze.X : block.Squeeze.Y) < 1;
                if (!isFittedAgain && pass.Solver.IsSet(child, type))
                {
                    _sizes.Add((child, type, pass.Solver.Get(child, type), child.Algorithm == AlgorithmType.Text && pass.Solver.Store.FindAssignment(child, type)?.Constraint.ReferenceType == ConstraintType.None));
                }
            }
        }

        pass.Solver.Give(item, double.NaN, double.NaN);
    }

    internal void Shrink(ConstraintSolver solver, double scale)
    {
        if (_whole is not { } whole)
        {
            return;
        }

        solver.Store.Replace(item, ConstraintType.Width, whole.Width);
        solver.Store.Replace(item, ConstraintType.Height, whole.Height);
        foreach ((LayoutItem child, ConstraintType type, double value, bool isFixed) in _sizes)
        {
            // A length of a text in millimeters stays as it is (Windows 16.0.20729, Icon Circle Label List and Meet the Team).
            solver.Store.Fix(child, type, isFixed ? value : value * scale * _squeeze);
        }
    }
}
