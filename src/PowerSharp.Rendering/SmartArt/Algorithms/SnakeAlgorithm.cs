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
    private static readonly ConstraintType[] s_sizes = [ConstraintType.Width, ConstraintType.Height];

    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        var tiles = new List<Tile>();
        foreach (LayoutItem child in item.Children)
        {
            if (child.Algorithm == AlgorithmType.Composite && child.Children.Count > 0)
            {
                tiles.Add(new Tile(child));
            }
        }

        // What an earlier layout of the same item left behind.
        tiles.ForEach(tile => tile.Reset(pass.Solver));
        double between = 0;
        return pass.Flow(item, slot, (scale, probe) =>
        {
            if (scale < 1)
            {
                tiles.ForEach(tile => tile.Shrink(pass.Solver, scale));
                return Place(pass, item, slot, scale, probe, between, out _);
            }

            tiles.ForEach(tile => tile.Reset(pass.Solver));
            between = pass.Solver.Get(item, ConstraintType.Spacing);
            LayoutBlock whole = Place(pass, item, slot, scale, probe, between, out LayoutBlock[] blocks);
            tiles.ForEach(tile => tile.Measure(pass, slot, blocks));
            return whole;
        });
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, double scale, bool probe, double declared, out LayoutBlock[] blocks)
    {
        bool isRow = item.Parameters.GetEnum(ParameterId.FlowDirection, DiagramFlowDirection.Row) == DiagramFlowDirection.Row;
        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;
        int count = 0;
        blocks = new LayoutBlock[item.Children.Count];
        var sizes = new (double Length, double Thickness)[blocks.Length];
        for (int i = 0; i < blocks.Length; i++)
        {
            LayoutItem child = item.Children[i];
            (double width, double height) = pass.SizeOf(child, slot, scale, scale, cuts: false);
            LayoutBlock block = blocks[i] = pass.ArrangeChild(child, width, height, slot, probe);
            bool countsBox = scale < 1 && child.Algorithm == AlgorithmType.Composite && child.Children.Count > 0;
            (width, height) = countsBox ? (Math.Max(width, block.Width), Math.Max(height, block.Height)) : (block.Width, block.Height);
            sizes[i] = isRow ? (width, height) : (height, width);
            count += SpaceAlgorithm.IsGap(child) ? 0 : 1;
        }

        List<Line> lines = Break(item, blocks, sizes, count, boxLength);
        (double boxesLength, double boxesThickness) = Measure(lines, Math.Max(0, declared) * scale);

        // PowerPoint keeps op="equ" up with the smaller sizes; without it the distance is that of the unscaled sizes.
        bool isKept = pass.Solver.Store.FindAssignment(item, ConstraintType.Spacing)?.Constraint.Operator == BoolOperator.Equal;
        double between = Math.Max(0, isKept ? pass.Solver.Get(item, ConstraintType.Spacing) : declared) * scale;
        for (int i = 0; i < blocks.Length; i++)
        {
            sizes[i] = isRow ? (blocks[i].Width, blocks[i].Height) : (blocks[i].Height, blocks[i].Width);
        }

        foreach (Line line in lines)
        {
            line.Fill(sizes);
        }

        (double length, double thickness) = Measure(lines, between);

        List<PlacedBlock> placed = PlaceLines(item, blocks, lines, isRow, length, thickness, between);
        double left = Alignment.Horizontal(item, slot.Width, isRow ? length : thickness);
        double top = Alignment.Vertical(item, slot.Height, isRow ? thickness : length);
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(left, top);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false);
        return new LayoutBlock(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed)
        {
            Fits = boxesLength <= boxLength + LayoutPass.FitTolerance && boxesThickness <= boxThickness + LayoutPass.FitTolerance,

            // Full lines do not end the search: with other breaks a larger scale can fit.
            Slack = boxThickness - boxesThickness,
        };
    }

    private static (double Length, double Thickness) Measure(List<Line> lines, double between)
    {
        return (lines.Count == 0 ? 0 : lines.Max(static line => line.Length), (Math.Max(0, lines.Count - 1) * between) + lines.Sum(static line => line.Thickness));
    }

    private static List<Line> Break(LayoutItem item, LayoutBlock[] blocks, (double Length, double Thickness)[] sizes, int count, double boxLength)
    {
        int perLine = item.Parameters.GetEnum(ParameterId.Breakpoint, DiagramBreakpoint.EndOfCanvas) switch
        {
            DiagramBreakpoint.Balanced => Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count))),
            DiagramBreakpoint.Fixed => Math.Max(1, item.Parameters.GetInteger(ParameterId.BreakpointFixedValue, 2)),
            _ => 0,
        };
        var lines = new List<Line>();
        Line? line = null;
        double gap = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            double size = sizes[i].Length;
            if (SpaceAlgorithm.IsGap(blocks[i].Item))
            {
                gap += size;
                continue;
            }

            bool isFull = line is not null && (perLine > 0 ? line.Children.Count >= perLine : line.Length + gap + size > boxLength + LayoutPass.FitTolerance);
            if (line is null || isFull)
            {
                lines.Add(line = new Line());
                gap = 0;
            }

            line.Children.Add((i, gap));
            line.Length += gap + size;
            gap = 0;
        }

        foreach (Line filled in lines)
        {
            filled.Fill(sizes);
        }

        return lines;
    }

    private static List<PlacedBlock> PlaceLines(LayoutItem item, LayoutBlock[] blocks, List<Line> lines, bool isRow, double length, double thickness, double between)
    {
        (bool fromRight, bool fromBottom) = Reversal.OfSnake(item);
        bool alternates = item.Parameters.GetEnum(ParameterId.ContinueDirection, DiagramContinueDirection.SameDirection) == DiagramContinueDirection.ReverseDirection;
        bool centersLast = item.Parameters.GetEnum(ParameterId.Offset, DiagramOffset.Offset) == DiagramOffset.Center;
        var placed = new PlacedBlock?[blocks.Length];
        double start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            Line line = lines[i];
            double indent = centersLast && i > 0 && i == lines.Count - 1 ? (length - line.Length) / 2 : 0;
            double offset = 0;
            foreach ((int index, double gap) in line.Children)
            {
                LayoutBlock block = blocks[index];
                offset += gap;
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

        var result = new List<PlacedBlock>(blocks.Length);
        for (int i = 0; i < blocks.Length; i++)
        {
            // Space shows only through the distance of its neighbors.
            result.Add(placed[i] ?? new PlacedBlock(new LayoutBlock(blocks[i].Item, 0, 0, 0, isRow ? blocks[i].Height : blocks[i].Width), 0, 0));
        }

        return result;
    }

    /// <summary>
    /// A container in the lines. When the lines have to shrink, its size becomes that of its content without a scale: the places in it follow the smaller box, and
    /// the sizes in it keep to what they were in the declared box.
    /// </summary>
    private sealed class Tile(LayoutItem item)
    {
        private readonly List<(LayoutItem Item, ConstraintType Type, double Value)> _sizes = [];
        private (double Width, double Height)? _whole;
        private double _squeeze = 1;

        internal void Reset(ConstraintSolver solver)
        {
            solver.Store.Replace(item, ConstraintType.Width, null);
            solver.Store.Replace(item, ConstraintType.Height, null);
            foreach ((LayoutItem child, ConstraintType type, _) in _sizes)
            {
                solver.Store.Fix(child, type, null);
            }

            _sizes.Clear();
            _whole = null;
        }

        internal void Measure(LayoutPass pass, LayoutSlot slot, LayoutBlock[] blocks)
        {
            LayoutBlock block = Array.Find(blocks, block => block.Item == item)!;
            if (block is not { Width: > 0, Height: > 0 })
            {
                return;
            }

            double ratio = item.Parameters.GetDouble(ParameterId.AspectRatio, 0);
            _whole = (block.Width, block.Height);
            _squeeze = 1;
            if (ratio > 0 && Math.Min(block.Squeeze.X, block.Squeeze.Y) is > 0 and < 1 and var squeeze)
            {
                // The content was larger than the box with the aspect ratio. Its full size counts for the lines, and it is squeezed for the full box and again for the smaller one.
                _whole = (block.Width / block.Squeeze.X, block.Height / block.Squeeze.Y);
                _squeeze = squeeze * squeeze;
            }

            (double width, double height) = pass.SizeOf(item, slot, 1, 1, cuts: false);
            (width, height) = FrameFitter.FitAspect(width, height, ratio);
            pass.Solver.Give(item, width, height);
            foreach (LayoutItem child in item.Children)
            {
                foreach (ConstraintType type in s_sizes)
                {
                    if (pass.Solver.IsSet(child, type))
                    {
                        _sizes.Add((child, type, pass.Solver.Get(child, type)));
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
            foreach ((LayoutItem child, ConstraintType type, double value) in _sizes)
            {
                solver.Store.Fix(child, type, value * scale * _squeeze);
            }
        }
    }

    private sealed class Line
    {
        /// <summary>Gets the children with the space before each.</summary>
        internal List<(int Index, double Gap)> Children { get; } = [];

        internal double Length { get; set; }

        internal double Thickness { get; private set; }

        /// <summary>Adds up the sizes of the children.</summary>
        internal void Fill((double Length, double Thickness)[] sizes)
        {
            Length = Children.Sum(child => child.Gap + sizes[child.Index].Length);
            Thickness = Children.Max(child => sizes[child.Index].Thickness);
        }
    }
}
