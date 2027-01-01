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
/// <para>
/// Measured in PowerPoint 16.0.20729: with <c>alignOff</c> each line starts further along than the one before it, and all lines get the same number of children.
/// <c>begPad</c> and <c>endPad</c> take their length from the lines without a scale. Everything that stands for a transition is a distance, also a container or a
/// shape. With a negative <c>sp</c> the lines overlap. Content of a child without a height may be higher than the frame; then the lines shrink with it.
/// </para>
/// </remarks>
internal static class SnakeAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        // Every layout of the item has the same tiles; what an earlier one left in them is forgotten here.
        item.Tiles ??= [.. item.Children.Where(IsTile).Select(static child => new SnakeTile(child))];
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
            return Place(pass, item, slot, tiles, scale, probe, distances, blocks);
        }

        distances[0] = pass.Solver.Get(item, ConstraintType.Spacing);
        for (int i = 0; i < item.Children.Count; i++)
        {
            LayoutItem child = item.Children[i];
            ConstraintType length = IsOpenGap(child) && !IsRow(item) ? ConstraintType.Height : ConstraintType.Width;
            distances[i + 1] = IsLineGap(child) ? GetOverlap(pass, item, child) : IsGap(child) && (!IsOpenGap(child) || pass.Solver.IsSet(child, length)) ? pass.Solver.Get(child, length) : 0;
        }

        LayoutBlock whole = Place(pass, item, slot, tiles, scale, probe, distances, blocks);
        if (FillTiles(pass, tiles, blocks))
        {
            blocks = pass.Pool.Blocks(item.Children.Count);
            whole = Place(pass, item, slot, tiles, scale, probe, distances, blocks);
        }

        foreach (SnakeTile tile in tiles)
        {
            tile.Measure(pass, slot, blocks);
        }

        foreach (SnakeTile tile in tiles)
        {
            tile.Follow(pass.Solver, tiles);
        }

        return whole;
    }

    // When one op="equ" gives all containers their height, only the first of those with the highest content is squeezed: into the box, or into the height of the highest one before it when that
    // is larger. The others are as high as their content (Windows 16.0.20729).
    private static bool FillTiles(LayoutPass pass, SnakeTile[] tiles, List<LayoutBlock> blocks)
    {
        (int highest, double most, bool isSqueezed) = (-1, 0, false);
        for (int i = 0; i < tiles.Length; i++)
        {
            LayoutBlock block = tiles[i].FindBlock(blocks);
            if (!tiles[i].SharesHeight(pass.Solver, tiles) || block.Squeeze.Y <= 0 || pass.Solver.Get(tiles[i].Item, ConstraintType.Height) <= 0)
            {
                return false;
            }

            double height = tiles[i].GetContentHeight(pass.Solver, block);
            isSqueezed |= block.Squeeze.Y < 1;
            (highest, most) = height > most + LayoutPass.Tolerance ? (i, height) : (highest, most);
        }

        if (!isSqueezed)
        {
            return false;
        }

        double before = 0;
        for (int i = 0; i < tiles.Length; i++)
        {
            LayoutBlock block = tiles[i].FindBlock(blocks);
            double height = tiles[i].GetContentHeight(pass.Solver, block);
            double box = pass.Solver.Get(tiles[i].Item, ConstraintType.Height);
            tiles[i].Fill(pass.Solver, i == highest ? Math.Max(box, before) : height, height / box);
            before = Math.Max(before, height);
        }

        return true;
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, SnakeTile[] tiles, double scale, bool probe, List<double> distances, List<LayoutBlock> blocks)
    {
        double declared = distances[0];
        bool isRow = IsRow(item);
        // The lines leave the room of begPad and endPad free, whatever their scale is (Windows 16.0.20729).
        double boxLength = (isRow ? slot.Width : slot.Height) - Math.Max(0, pass.Solver.Get(item, ConstraintType.BeginPadding)) - Math.Max(0, pass.Solver.Get(item, ConstraintType.EndPadding));
        double boxThickness = isRow ? slot.Height : slot.Width;
        int count = 0;
        int next = 0;
        List<(double Length, double Thickness)> sizes = pass.Pool.Points(item.Children.Count);
        foreach (LayoutItem child in item.Children)
        {
            (double width, double height) = pass.SizeOf(child, slot, scale, scale, cuts: false);
            if (scale < 1 && child.Algorithm == AlgorithmType.Space && IsGap(child))
            {
                // The space in a line shrinks from its full width, whatever became of the shapes that it follows (Windows 16.0.20729, Captioned Pictures).
                width = distances[blocks.Count + 1] * scale;
            }

            if (scale == 1 && IsTile(child))
            {
                // As in a line, a composite without a size has the room of the grid (Windows 16.0.20729).
                width = pass.Solver.IsSet(child, ConstraintType.Width) ? width : slot.Width;
                height = pass.Solver.IsSet(child, ConstraintType.Height) ? height : child.Parameters.GetDouble(ParameterId.AspectRatio, 0) > 0 ? 0 : slot.Height;
            }

            SnakeTile? tile = IsTile(child) ? tiles[next++] : null;
            tile = scale < 1 ? tile : null;
            double drawn = tile?.GetDrawnWidth(pass, slot, tiles, scale, width, height) ?? width;
            LayoutBlock block = pass.ArrangeChild(child, drawn, height, slot, probe);
            blocks.Add(block);
            (width, height) = tile is not null ? (Math.Max(width, block.Width), tile.Filled > 0 ? tile.Filled * scale : tile.FollowsFirst ? block.Height : Math.Max(height, block.Height)) : (block.Width, block.Height);
            sizes.Add(IsOpenGap(child) || (IsLineGap(child) && distances[blocks.Count] < 0) ? (distances[blocks.Count] * scale, 0) : isRow ? (width, height) : (height, width));
            count += IsGap(child) ? 0 : 1;
        }

        List<SnakeLine> lines = Break(pass, item, blocks, sizes, count, boxLength);
        (double boxesLength, double boxesThickness) = Measure(lines, declared * scale);

        // PowerPoint keeps op="equ" up with the smaller sizes; without it the distance is that of the unscaled sizes.
        bool isKept = KeepsSpacing(pass.Solver, item);
        double between = (isKept ? pass.Solver.Get(item, ConstraintType.Spacing) : declared) * scale;
        for (int i = 0; i < blocks.Count; i++)
        {
            if (IsLineGap(blocks[i].Item) && distances[i + 1] < 0)
            {
                sizes[i] = (distances[i + 1], 0);
            }
            else if (!IsOpenGap(blocks[i].Item))
            {
                sizes[i] = isRow ? (blocks[i].Width, blocks[i].Height) : (blocks[i].Height, blocks[i].Width);
            }
        }

        // A length of the grid that one of its children refers to with op="equ" shrinks with it: the lines break again in what is left of it, and are aligned there (Windows 16.0.20729).
        bool shrinks = scale < 1;
        double boxWidth = slot.Width * (shrinks ? GetLeftPart(pass, item, tiles, blocks, ConstraintType.Width) : 1);
        double boxHeight = slot.Height * (shrinks ? GetLeftPart(pass, item, tiles, blocks, ConstraintType.Height) : 1);

        // The boxes decide whether the lines fit, and what is drawn in them how the lines break in the end (Windows 16.0.20729).
        if (item.Tiles!.Any(static tile => tile.IsSqueezedAgain))
        {
            Fill(lines, blocks, sizes);
        }
        else
        {
            lines = Break(pass, item, blocks, sizes, count, boxLength - (isRow ? slot.Width - boxWidth : slot.Height - boxHeight));
        }

        MarkGaps(item, lines, isFirst: scale == 1);

        (double length, double thickness) = Measure(lines, between);

        int stop = shrinks && (boxWidth < slot.Width || boxHeight < slot.Height) ? FindStop(blocks, sizes, lines, between, isRow ? boxWidth : boxHeight, isRow ? boxHeight : boxWidth) : blocks.Count;
        List<PlacedBlock> placed = PlaceLines(pass, item, blocks, sizes, lines, isRow, length, thickness, between, stop);
        if (stop < blocks.Count)
        {
            List<SnakeLine> tried = Break(pass, item, blocks, sizes, count, boxLength * scale / GetLastTry(scale));
            PlaceLeft(item, blocks, sizes, lines, tried, placed, isRow, between, stop, scale);
        }

        double left = Alignment.Horizontal(item, boxWidth, isRow ? length : thickness);

        // Lines that go back over each other by more than their thickness are aligned by all that they cover (Windows 16.0.20729).
        (double first, double last) = isRow ? GetExtent(lines, between) : (0, length);
        double top = Alignment.Vertical(item, boxHeight, last - first) + (Reversal.OfSnake(item).FromBottom ? last - (isRow ? thickness : length) : -first);
        if (stop < blocks.Count)
        {
            (double Left, double Top, double Right, double Bottom) all = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
            foreach (PlacedBlock tile in placed)
            {
                if (!IsGap(tile.Block.Item))
                {
                    (double x, double y) = (tile.X + tile.Block.X, tile.Y + tile.Block.Y);
                    all = (Math.Min(all.Left, x), Math.Min(all.Top, y), Math.Max(all.Right, x + tile.Block.Width), Math.Max(all.Bottom, y + tile.Block.Height));
                }
            }

            (left, top) = (Alignment.Horizontal(item, boxWidth, all.Right - all.Left) - all.Left, Alignment.Vertical(item, boxHeight, all.Bottom - all.Top) - all.Top);
        }

        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = IsLeftBehind(item.Children[i]) ? placed[i] : placed[i].Move(left, top);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false, probe);
        LayoutBlock whole = pass.Pool.Block(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed);
        whole.Fits = boxesLength <= boxLength + LayoutPass.FitTolerance && boxesThickness <= boxThickness + LayoutPass.FitTolerance;

        // Full lines do not end the search: with other breaks a larger scale can fit.
        whole.Slack = boxThickness - boxesThickness;
        return whole;
    }

    // Content that is too large for its container counts with the length that it has before it is squeezed, and the last container decides (Windows 16.0.20729).
    private static double GetLeftPart(LayoutPass pass, LayoutItem item, SnakeTile[] tiles, List<LayoutBlock> blocks, ConstraintType type)
    {
        double left = pass.Solver.GetLeftPart(item, type, blocks);
        if (left >= 1 || tiles.Length == 0)
        {
            return left;
        }

        (double x, double y) = tiles[^1].Fullness;
        return Math.Min(1, left * (type == ConstraintType.Width ? x : y));
    }

    // Finds the last shape that is placed: the first one that goes over the end of the box, or the last one of the first line that goes over its other edge.
    private static int FindStop(List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes, List<SnakeLine> lines, double between, double boxLength, double boxThickness)
    {
        double start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            double end = lines[i].Shift;
            for (int index = lines[i].First; index <= lines[i].Last; index++)
            {
                end += sizes[index].Length;
                if (!IsGap(blocks[index].Item) && end > boxLength + LayoutPass.FitTolerance)
                {
                    return index;
                }
            }

            if (start + lines[i].Thickness > boxThickness + LayoutPass.FitTolerance)
            {
                return lines[i].Last;
            }

            start += lines[i].Thickness + between;
        }

        return blocks.Count;
    }

    private static (double First, double Last) GetExtent(List<SnakeLine> lines, double between)
    {
        (double first, double last, double start) = (0, 0, 0);
        foreach (SnakeLine line in lines)
        {
            (first, last, start) = (Math.Min(first, start), Math.Max(last, start + line.Thickness), start + line.Thickness + between);
        }

        return (first, last);
    }

    private static (double Length, double Thickness) Measure(List<SnakeLine> lines, double between)
    {
        (double length, double thickness) = (0, 0);
        foreach (SnakeLine line in lines)
        {
            (length, thickness) = (Math.Max(length, line.Shift + line.Length), thickness + line.Thickness);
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
        List<SnakeLine> lines = BreakAt(pass, item, blocks, sizes, perLine, boxLength);
        if (perLine > 0 || GetOffset(pass, item) == 0)
        {
            return lines;
        }

        // Lines that start further and further along get the same number of shapes each, as many as the last of them has room for (Windows 16.0.20729).
        for (int shapes = lines.Count > 0 ? lines[0].Count : 0; shapes > 0; shapes--)
        {
            lines = BreakAt(pass, item, blocks, sizes, shapes, boxLength);
            if (Measure(lines, 0).Length <= boxLength + LayoutPass.FitTolerance)
            {
                break;
            }
        }

        return lines;
    }

    private static List<SnakeLine> BreakAt(LayoutPass pass, LayoutItem item, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes, int perLine, double boxLength)
    {
        List<SnakeLine> lines = pass.Pool.Lines(blocks.Count);
        double gap = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            double size = sizes[i].Length;
            if (IsGap(blocks[i].Item))
            {
                gap += size;
                continue;
            }

            if (lines.Count == 0 || (perLine > 0 ? lines[^1].Count >= perLine : lines[^1].Length + gap + size > boxLength + LayoutPass.FitTolerance))
            {
                lines.Add(new SnakeLine(i, 0, 0, 0, 0, GetShift(pass, item, lines, blocks, sizes)));
                gap = 0;
            }

            SnakeLine line = lines[^1];
            lines[^1] = line with { Last = i, Count = line.Count + 1, Length = line.Length + gap + size };
            gap = 0;
        }

        Fill(lines, blocks, sizes);
        return lines;
    }

    // What stands for a transition is the distance of its neighbors, also a container or a shape, and so is a space without a shape (Windows 16.0.20729).
    private static bool IsGap(LayoutItem item)
    {
        return item.Instance.Context.IsTransition || (SpaceAlgorithm.IsGap(item) && !(item.Algorithm == AlgorithmType.Space && item.Instance.HasShape));
    }

    // A composite between two nodes has the length of its constraint, which may be negative, whatever is in it.
    private static bool IsOpenGap(LayoutItem item)
    {
        return item.Algorithm == AlgorithmType.Composite && IsGap(item);
    }

    private static bool IsDrawnGap(LayoutItem item)
    {
        return IsGap(item) && item.Algorithm != AlgorithmType.Connector && item.Instance.HasShape;
    }

    // A shape between two nodes moves with its line into the frame when it stood between two shapes of a line at each scale that was tried. PowerPoint leaves any other one where it was
    // before the lines were aligned (Windows 16.0.20729).
    private static bool IsLeftBehind(LayoutItem child)
    {
        return IsDrawnGap(child) && !child.StandsInLine;
    }

    private static void MarkGaps(LayoutItem item, List<SnakeLine> lines, bool isFirst)
    {
        for (int i = 0; i < item.Children.Count; i++)
        {
            bool isInLine = false;
            foreach (SnakeLine line in lines)
            {
                isInLine |= i > line.First && i < line.Last;
            }

            item.Children[i].StandsInLine = isInLine && (isFirst || item.Children[i].StandsInLine);
        }
    }

    private static bool IsLineGap(LayoutItem item)
    {
        return item.Algorithm == AlgorithmType.Linear && IsGap(item);
    }

    // A line between two nodes with a space of a negative height lets the shapes of a column overlap by all of that height; only whether the lines fit is decided with the scaled
    // one (Windows 16.0.20729, Step Up Process).
    private static double GetOverlap(LayoutPass pass, LayoutItem item, LayoutItem gap)
    {
        return !IsRow(item) && gap.Children is [{ Algorithm: AlgorithmType.Space } space] && pass.Solver.IsSet(space, ConstraintType.Height) ? Math.Min(0, pass.Solver.Get(space, ConstraintType.Height)) : 0;
    }

    private static bool IsRow(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.FlowDirection, DiagramFlowDirection.Row) == DiagramFlowDirection.Row;
    }

    private static bool IsTile(LayoutItem item)
    {
        return item is { Algorithm: AlgorithmType.Composite, Children.Count: > 0 } && !IsGap(item);
    }

    private static double GetOffset(LayoutPass pass, LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.Offset, DiagramOffset.Offset) == DiagramOffset.Center ? 0 : Math.Max(0, pass.Solver.Get(item, ConstraintType.AlignmentOffset));
    }

    // With alignOff each line starts further along than the one before it, by this part of the distance from the first shape to the next one (Windows 16.0.20729).
    private static double GetShift(LayoutPass pass, LayoutItem item, List<SnakeLine> lines, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes)
    {
        double offset = GetOffset(pass, item);
        if (lines.Count == 0 || offset == 0)
        {
            return 0;
        }

        int first = lines[0].First;
        double gap = 0;
        for (int i = first + 1; i < blocks.Count && IsGap(blocks[i].Item); i++)
        {
            gap += sizes[i].Length;
        }

        return lines[^1].Shift + (offset * (sizes[first].Length + gap));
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
                if (IsGap(blocks[j].Item))
                {
                    gap += sizes[j].Length;
                    continue;
                }

                (length, thickness, gap) = (length + (gap + sizes[j].Length), Math.Max(thickness, sizes[j].Thickness), 0);
            }

            lines[i] = line with { Length = length, Thickness = thickness };
        }
    }

    private static List<PlacedBlock> PlaceLines(LayoutPass pass, LayoutItem item, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes, List<SnakeLine> lines, bool isRow, double length, double thickness, double between, int stop)
    {
        // When a shape goes over the edge of what is left of the box, PowerPoint places none after it. What comes after the placing is left out too: the lines are not turned around and not
        // made columns, and the last one is not centered (Windows 16.0.20729).
        bool isStopped = stop < blocks.Count;
        (bool fromRight, bool fromBottom) = isStopped ? (false, false) : Reversal.OfSnake(item);
        bool alternates = item.Parameters.GetEnum(ParameterId.ContinueDirection, DiagramContinueDirection.SameDirection) == DiagramContinueDirection.ReverseDirection;
        bool centersLast = item.Parameters.GetEnum(ParameterId.Offset, DiagramOffset.Offset) == DiagramOffset.Center;
        List<PlacedBlock> placed = pass.Pool.Placed(blocks.Count);
        foreach (LayoutBlock block in blocks)
        {
            // Space shows only through the distance of its neighbors.
            placed.Add(IsGap(block.Item) && !IsDrawnGap(block.Item) ? new PlacedBlock(pass.Pool.Block(block.Item, 0, 0, 0, block.Height), 0, 0) : new PlacedBlock(block, 0, 0));
        }

        double start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            SnakeLine line = lines[i];
            double indent = centersLast && !isStopped && i > 0 && i == lines.Count - 1 ? (length - line.Length) / 2 : line.Shift;
            double offset = 0;
            double gap = 0;
            int end = i + 1 < lines.Count ? lines[i + 1].First : blocks.Count;
            for (int index = line.First; index < end; index++)
            {
                LayoutBlock block = blocks[index];
                if (IsGap(block.Item) && !IsDrawnGap(block.Item))
                {
                    gap += sizes[index].Length;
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
                (double x, double y) = isRow || isStopped ? (along, across) : (across, along);
                x = fromRight ? (isRow ? length : thickness) - x - block.Width : x;
                y = fromBottom ? (isRow ? thickness : length) - y - block.Height : y;
                placed[index] = new PlacedBlock(block, x - block.X, y - block.Y);
            }

            start += line.Thickness + between;
        }

        return placed;
    }

    // PowerPoint halves the range of the scale until it is a 1024th, and below a half a 2048th. An even part is the lower end of a range whose upper end was tried last (Windows 16.0.20729).
    private static double GetLastTry(double scale)
    {
        double parts = scale < 0.5 ? 2048 : 1024;
        double part = Math.Floor((scale * parts) + 1e-6);
        return (part % 2 == 0 ? part + 1 : part) / parts;
    }

    // A shape that is not placed any more keeps the place that it had with the full sizes in the lines of the last scale that was tried, and a container that of the first shape.
    private static void PlaceLeft(LayoutItem item, List<LayoutBlock> blocks, List<(double Length, double Thickness)> sizes, List<SnakeLine> lines, List<SnakeLine> tried, List<PlacedBlock> placed, bool isRow, double between, int stop, double scale)
    {
        bool alternates = item.Parameters.GetEnum(ParameterId.ContinueDirection, DiagramContinueDirection.SameDirection) == DiagramContinueDirection.ReverseDirection;
        double length = Measure(tried, between).Length;
        double start = 0;
        for (int i = 0; i < tried.Count; i++)
        {
            SnakeLine line = tried[i];
            double offset = line.Shift;
            for (int index = line.First; index <= line.Last; index++)
            {
                LayoutBlock block = blocks[index];
                double size = isRow ? block.Height : block.Width;
                if (index > stop && !IsGap(block.Item))
                {
                    double along = alternates && i % 2 == 1 ? length - offset - sizes[index].Length : offset;
                    double across = start + Alignment.Across(item, isRow, line.Thickness, size);
                    (double x, double y) = isRow ? (along / scale, across / scale) : (across / scale, along / scale);
                    if (block.Item.Children.Count > 0)
                    {
                        (x, y) = (0, Alignment.Across(item, isRow, item.Tiles is [{ Filled: > 0 }, ..] ? lines[0].Thickness : line.Thickness, size));
                    }

                    placed[index] = new PlacedBlock(block, x - block.X, y - block.Y);
                }

                offset += sizes[index].Length;
            }

            start += line.Thickness + between;
        }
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
/// <param name="Shift">How far along it starts.</param>
internal readonly record struct SnakeLine(int First, int Last, int Count, double Length, double Thickness, double Shift);

/// <summary>
/// A container in the lines. When the lines have to shrink, its size becomes that of its content without a scale: the places in it follow the smaller box, and
/// the sizes in it keep to what they were in the declared box.
/// </summary>
internal sealed class SnakeTile(LayoutItem item)
{
    private readonly List<(LayoutItem Item, ConstraintType Type, double Value, bool IsOwn)> _sizes = [];
    private (double Width, double Height)? _whole;
    private bool _isShrunk;
    private double _squeeze = 1;

    /// <summary>Gets the container.</summary>
    internal LayoutItem Item => item;

    /// <summary>Gets how much of its box the content takes before it is squeezed.</summary>
    internal (double X, double Y) Fullness { get; private set; } = (1, 1);

    /// <summary>Gets the height that counts for the lines when the container is as high as its content, or 0.</summary>
    internal double Filled { get; private set; }

    /// <summary>Gets a value indicating whether it has the height of the first tile. Whether the lines fit is decided with its own content then.</summary>
    internal bool FollowsFirst { get; private set; }

    /// <summary>Gets a value indicating whether the content is squeezed again each time it is laid out.</summary>
    internal bool IsSqueezedAgain => _squeeze < 1;

    internal void Reset(ConstraintSolver solver)
    {
        if (_isShrunk)
        {
            solver.Store.Replace(item, ConstraintType.Width, null);
            solver.Store.Replace(item, ConstraintType.Height, null);
            _isShrunk = false;
        }

        foreach ((LayoutItem child, ConstraintType type, _, _) in _sizes)
        {
            solver.Store.Fix(child, type, null);
        }

        _sizes.Clear();
        _whole = null;
        _squeeze = 1;
        Filled = 0;
        FollowsFirst = false;
    }

    internal LayoutBlock FindBlock(List<LayoutBlock> blocks)
    {
        return blocks[item.Parent!.Children.IndexOf(item)];
    }

    /// <summary>Gets the height that the content needs; squeezed content can fill only a part of the box.</summary>
    internal double GetContentHeight(ConstraintSolver solver, LayoutBlock block)
    {
        return block.Squeeze.Y < 1 ? solver.Get(item, ConstraintType.Height) / block.Squeeze.Y : block.Height;
    }

    /// <summary>Whether one <c>op="equ"</c> above the containers gives all of them their height.</summary>
    internal bool SharesHeight(ConstraintSolver solver, SnakeTile[] tiles)
    {
        return !(item.Parameters.GetDouble(ParameterId.AspectRatio, 0) > 0) && FindFirst(solver, tiles, ConstraintType.Height) == tiles[0];
    }

    /// <summary>Makes the container as high as its content.</summary>
    internal void Fill(ConstraintSolver solver, double height, double fullness)
    {
        _isShrunk = true;
        Filled = height;
        Fullness = (1, fullness);
        solver.Store.Replace(item, ConstraintType.Height, height);
    }

    internal void Measure(LayoutPass pass, LayoutSlot slot, List<LayoutBlock> blocks)
    {
        LayoutBlock block = FindBlock(blocks);
        if (block is not { Width: > 0, Height: > 0 })
        {
            return;
        }

        double ratio = item.Parameters.GetDouble(ParameterId.AspectRatio, 0);
        _whole = (block.Width, block.Height);
        Fullness = Filled > 0 ? Fullness : (block.Squeeze.X > 0 ? 1 / block.Squeeze.X : 1, block.Squeeze.Y > 0 ? 1 / block.Squeeze.Y : 1);
        if (ratio > 0 && Math.Min(block.Squeeze.X, block.Squeeze.Y) is < 1 and var squeeze)
        {
            bool isHeightEqual = SnakeAlgorithm.KeepsSpacing(pass.Solver, item.Parent!) && pass.Solver.Store.FindAssignment(item.Parent!, ConstraintType.Spacing)?.Constraint.ReferenceType == ConstraintType.Height;
            if (squeeze <= 0 || block.Squeeze.Y >= 1 || !isHeightEqual)
            {
                // Content that was larger than the box is laid out again from the constraints, in a box of the size that it got (Windows 16.0.20729).
                return;
            }

            // A distance of the lines with op="equ" to the height of the tile keeps what became of the content: its full size counts for the lines, and it is squeezed for the full
            // box and again for the smaller one. PowerPoint squeezes it once to three times, not always as often in each tile; this is near when little is too much (macOS
            // 16.118.1 and Windows 16.0.20729, Picture Strips in a flat frame).
            _whole = (block.Width / block.Squeeze.X, block.Height / block.Squeeze.Y);
            _squeeze = squeeze * squeeze;
        }

        (double width, double height) = pass.SizeOf(item, slot, 1, 1, cuts: false);
        (width, height) = FrameFitter.FitAspect(width, height, ratio);
        pass.Solver.Give(item, pass.Solver.IsSet(item, ConstraintType.Width) ? width : 0, pass.Solver.IsSet(item, ConstraintType.Height) ? height : 0);
        foreach (LayoutItem child in item.Children)
        {
            foreach (ConstraintType type in (ReadOnlySpan<ConstraintType>)[ConstraintType.Width, ConstraintType.Height])
            {
                // Without an aspect ratio, content that had to get smaller is fitted into the smaller box once more, and its sizes follow that box (Windows 16.0.20729).
                bool isFittedAgain = !(ratio > 0) && (type == ConstraintType.Width ? block.Squeeze.X : block.Squeeze.Y) < 1;
                if (!isFittedAgain && !pass.Solver.IsSet(child, type))
                {
                    // What has its size from its edges or from the rest of the box keeps the one that it got in the declared box too (Windows 16.0.20729).
                    _sizes.Add((child, type, CompositeAlgorithm.GetSize(pass, child, type == ConstraintType.Width ? width : height, type), true));
                }
                else if (!isFittedAgain)
                {
                    // What an item around the tile declares is scaled when it is used.
                    bool isOwn = pass.Solver.Store.FindAssignment(child, type) is not { } assignment || assignment.Declarer.Depth >= item.Depth;
                    _sizes.Add((child, type, pass.Solver.Get(child, type), isOwn));
                }
            }
        }

        pass.Solver.Give(item, double.NaN, double.NaN);
    }

    /// <summary>Takes the height of the content of the first tile when one <c>op="equ"</c> above them gives them their height (Windows 16.0.20729).</summary>
    internal void Follow(ConstraintSolver solver, SnakeTile[] tiles)
    {
        if (_whole is { } own && FindFirst(solver, tiles, ConstraintType.Height) is { _whole: { } first } leader && leader != this)
        {
            _whole = (own.Width, first.Height);
            FollowsFirst = true;
        }
    }

    /// <summary>Gets the width that it is drawn with in lines that shrank: that of the first tile when one <c>op="equ"</c> above them gives them their width (Windows 16.0.20729).</summary>
    internal double GetDrawnWidth(LayoutPass pass, LayoutSlot slot, SnakeTile[] tiles, double scale, double width, double height)
    {
        if (FindFirst(pass.Solver, tiles, ConstraintType.Width) is { } leader && leader != this)
        {
            (double firstWidth, double firstHeight) = pass.SizeOf(leader.Item, slot, scale, scale, cuts: false);
            return Math.Min(width, pass.Solver.GetDrawnWidth(leader.Item, firstWidth, firstHeight));
        }

        return pass.Solver.GetDrawnWidth(item, width, height);
    }

    private SnakeTile? FindFirst(ConstraintSolver solver, SnakeTile[] tiles, ConstraintType type)
    {
        if (solver.Store.FindAssignment(item, type) is not { Constraint.Operator: BoolOperator.Equal } size || size.Declarer == item)
        {
            return null;
        }

        foreach (SnakeTile tile in tiles)
        {
            if (solver.Store.FindAssignment(tile.Item, type) == size)
            {
                return tile;
            }
        }

        return null;
    }

    internal void Shrink(ConstraintSolver solver, double scale)
    {
        if (_whole is not { } whole)
        {
            return;
        }

        _isShrunk = true;
        solver.Store.Replace(item, ConstraintType.Width, whole.Width);
        solver.Store.Replace(item, ConstraintType.Height, whole.Height);
        foreach ((LayoutItem child, ConstraintType type, double value, bool isOwn) in _sizes)
        {
            solver.Store.Fix(child, type, isOwn ? value * scale * _squeeze : value);
        }
    }
}
