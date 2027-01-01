// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>lin</c>: children in a row or a column (FR-SMA-171).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: only children with the algorithm <c>sp</c> or <c>conn</c> make space, <c>sp</c>, <c>sibSp</c> and <c>chAlign</c> have
/// no effect, and a flow that is too long shrinks along its direction (<c>fallback</c> <c>1D</c>, the default) or in both (<c>2D</c>).
/// </remarks>
internal static class LinearAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot, DiagramLinearDirection defaultDirection = DiagramLinearDirection.FromLeft)
    {
        FlowDirection direction = Reversal.OfLinear(item, defaultDirection);
        bool isUniform = item.Parameters.GetEnum(ParameterId.Fallback, DiagramFallbackDimension.OneDimensional) == DiagramFallbackDimension.TwoDimensional;

        var lengths = new Lengths(pass.Pool.Numbers(item.Children.Count), pass.Pool.Numbers(0), pass.Pool.Numbers(item.Children.Count));
        return pass.Flow(item, slot, new Placer(pass, item, slot, direction, isUniform, lengths));
    }

    // A row or column without a width that is in a row: its content counts with its full width and shrinks with that row (Windows 16.0.20729, Hierarchy List).
    private static bool IsFree(LayoutPass pass, LayoutItem item, bool isInRow)
    {
        return isInRow && item is { Algorithm: AlgorithmType.Linear, Children.Count: > 0 }
            && (!IsRow(item) || !pass.Solver.HasOwn(item, ConstraintType.Width));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, FlowDirection direction, bool isUniform, double scale, bool probe, Lengths lengths)
    {
        bool isRow = direction.IsRow;
        bool isFree = IsFree(pass, item, slot.IsInRow);
        LayoutSlot room = slot with { IsInRow = slot.IsInRow || (isRow && !isUniform) };
        double scaleX = isRow || isUniform ? scale : 1;
        double scaleY = !isRow || isUniform ? scale : 1;
        List<LayoutBlock> blocks = pass.Pool.Blocks(item.Children.Count);

        double length = 0;
        double thickness = 0;
        double bound = 0;
        double narrowed = 0;

        List<double> grown = lengths.Grown;
        for (int i = 0; i < item.Children.Count; i++)
        {
            LayoutItem child = item.Children[i];
            (double width, double height) = pass.SizeOf(child, slot, scaleX, scaleY, cuts: !isUniform, isRow);
            bool isContainer = child.Children.Count > 0 && !SpaceAlgorithm.IsGap(child) && child.Algorithm != AlgorithmType.Text;
            if (isContainer)
            {
                // A container without a size of its own has all the room, and so has a line in a row whose size comes from a container without one (Windows 16.0.20729).
                bool isLine = child.Algorithm == AlgorithmType.Linear && room.IsInRow;
                width = (isLine ? pass.Solver.HasOwn(child, ConstraintType.Width) : pass.Solver.IsSet(child, ConstraintType.Width)) ? width : slot.Width;
                height = (isLine ? pass.Solver.HasOwn(child, ConstraintType.Height) : pass.Solver.IsSet(child, ConstraintType.Height)) ? height : slot.Height;
            }

            bool isFreeChild = isContainer && IsFree(pass, child, room.IsInRow);
            if (isFree && !isFreeChild)
            {
                (width, height) = Follow(pass, item, child, width, height, scale);
                width = !isRow && !probe ? LimitGrowing(pass, item, child, width) : width;
            }

            // A composite without a thickness is as thick as its content, which only a second layout of the line knows (Windows 16.0.20729).
            bool isOpen = isContainer && child.Algorithm == AlgorithmType.Composite && !pass.Solver.IsSet(child, isRow ? ConstraintType.Height : ConstraintType.Width);
            bool isFilled = isOpen && scale < 1 && !isUniform && lengths.Across[i] > 0;
            if (isFilled)
            {
                (width, height) = isRow ? (width, lengths.Across[i]) : (lengths.Across[i], height);
            }

            if (child.Algorithm == AlgorithmType.Text && pass.Solver.GetDrawnWidth(child, width, height) is var drawn && drawn < width)
            {
                narrowed += isRow ? width - drawn : 0;
                width = drawn;
            }

            if (scale < 1)
            {
                (width, height) = pass.Solver.GetDrawnSize(child, width, height);
            }

            LayoutBlock block;
            double place = lengths.Given.Count > 0 ? lengths.Given[i] * scale : 0;
            bool hugs = isRow && isContainer && HugsContent(pass, child);
            if (hugs)
            {
                block = Hug(pass, child, height, slot, probe);
            }
            else if (scale < 1 && place > 0)
            {
                // The text can have all of its place, and needs less of it when it got smaller.
                width = Math.Min(pass.SizeOf(child, slot, 1, 1).Width, place);
                (child.ScaleX, child.ScaleY) = (item.ScaleX * scaleX, item.ScaleY * scaleY);
                block = pass.Arrange(child, new LayoutSlot(width, height, place, slot.Height, probe));
            }
            else if (scale < 1 && grown[i] > 0)
            {
                (width, height) = isRow ? (grown[i] * scale, height) : (width, grown[i] * scale);
                LayoutSlot smaller = isRow ? new LayoutSlot(width, height, width, slot.Height, probe) : new LayoutSlot(width, height, slot.Width, height, probe);
                block = pass.Arrange(child, child.Algorithm == AlgorithmType.Linear ? pass.Within(child, smaller, room.IsInRow) : smaller);

                // Content that does not fill this box either gives back nothing: the scale is the one of the first layout (Windows 16.0.20729).
                narrowed += child.Algorithm == AlgorithmType.Composite ? Math.Max(0, isRow ? width - block.Width : height - block.Height) : 0;
            }
            else if (isFilled)
            {
                block = pass.Arrange(child, new LayoutSlot(width, height, Math.Max(width, slot.Width), Math.Max(height, slot.Height), probe, room.Unscaled));
            }
            else
            {
                block = pass.ArrangeChild(child, width, height, room, probe);
            }

            if (scale == 1 && !hugs)
            {
                // Content that had to get smaller to fit had all of the room, also where it leaves a part free.
                double squeeze = isRow ? block.Squeeze.Y : block.Squeeze.X;
                double filled = isRow ? block.Height : block.Width;
                lengths.Across[i] = !isOpen ? 0 : squeeze is > 0 and < 1 ? Math.Min(filled / squeeze, isRow ? slot.Height : slot.Width) : filled;

                // A child that shares the length of one that grew has it already and does not grow itself.
                bool grew = isRow
                    ? block.GrewWider || pass.Solver.Store.TryGetShared(child, ConstraintType.Width, out _)
                    : block.GrewHigher || pass.Solver.Store.TryGetShared(child, ConstraintType.Height, out _);
                // A container without a length of its own is as long as what is in it, and shrinks from there.
                grew |= isContainer && !isUniform && !pass.Solver.IsSet(child, isRow ? ConstraintType.Width : ConstraintType.Height);

                // So is a composite whose content does not fill its box: what is in it counts, and not the box (Windows 16.0.20729, Vertical Picture List and Alternating Flow).
                grew |= isContainer && !isUniform && child.Algorithm == AlgorithmType.Composite && (isRow ? block.Width : block.Height) is var used && used > 0 && used < (isRow ? width : height) - LayoutPass.FitTolerance;
                grown[i] = !grew ? 0 : isRow ? block.Width : block.Height;
            }

            blocks.Add(block);
            length += isRow ? block.Width : block.Height;
            // Space that has a shape is as thick as the shape.
            if (!SpaceAlgorithm.IsGap(child) || child is { Algorithm: AlgorithmType.Space, Instance.HasShape: true })
            {
                thickness = Math.Max(thickness, isRow ? block.Height : block.Width);
                bound = Math.Max(bound, isRow ? block.Height : isFreeChild ? 0 : block.Width);
            }
        }

        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;

        if (scale == 1 && isRow && !probe && lengths.Given.Count == 0)
        {
            FindGiven(pass, item, blocks, lengths.Given);
        }

        // Text that got smaller and gave back width still counts with all that it had.
        double counted = lengths.Given.Count == 0 ? length + narrowed : narrowed;
        for (int i = 0; i < lengths.Given.Count; i++)
        {
            counted += lengths.Given[i] > 0 ? lengths.Given[i] * scale : blocks[i].Width;
        }

        // What the line covers has to fit; the sum of the lengths tells how much room is left for text that grows (Windows 16.0.20729, hList9 and hProcess3).
        double covered = GetExtent(blocks, isRow, 0, isReversed: false, lengths.Given, scale).Extent + narrowed;

        // Shrinking the length alone cannot make the row thinner.
        bool fits = ((isFree && isRow) || covered <= boxLength + LayoutPass.FitTolerance) && ((isFree && !isRow) || bound <= boxThickness + LayoutPass.FitTolerance || (scale < 1 && !isUniform));

        // A row that shrinks in both directions does so until what is in it needs no scale of its own.
        fits &= !isUniform || AreWhole(pass, blocks);
        (double first, double extent) = GetExtent(blocks, isRow, direction.IsReversed ? length : 0, direction.IsReversed, given: null, scale);

        // A length of the line that one of its children refers to with op="equ" shrinks with it, and the line is aligned in what is left of it (Windows 16.0.20729).
        double boxWidth = slot.Width * (scaleX < 1 ? pass.Solver.GetLeftPart(item, ConstraintType.Width, blocks, isRow ? grown : null, scale) : 1);
        double boxHeight = slot.Height * (scaleY < 1 ? pass.Solver.GetLeftPart(item, ConstraintType.Height, blocks, isRow ? null : grown, scale) : 1);
        double left = isRow ? Alignment.Horizontal(item, boxWidth, extent) - first : Alignment.Horizontal(item, boxWidth, thickness);
        double top = isRow ? Alignment.Vertical(item, boxHeight, thickness) : Alignment.Vertical(item, boxHeight, extent) - first;
        List<PlacedBlock> placed = pass.Pool.Placed(blocks.Count);
        double position = direction.IsReversed ? (isRow ? left : top) + length : isRow ? left : top;
        foreach (LayoutBlock block in blocks)
        {
            double size = isRow ? block.Width : block.Height;
            position -= direction.IsReversed ? size : 0;
            double across = Alignment.Across(item, isRow, thickness, isRow ? block.Height : block.Width) + (isRow ? top : left);
            placed.Add(isRow ? new PlacedBlock(block, position - block.X, across - block.Y) : new PlacedBlock(block, across - block.X, position - block.Y));
            position += direction.IsReversed ? 0 : size;
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false, probe);
        LayoutBlock whole = isRow
            ? pass.Pool.Block(item, left + first, top, extent, thickness, placed)
            : pass.Pool.Block(item, left, top + first, thickness, extent, placed);
        (whole.Fits, whole.Slack) = (fits, boxLength - counted);
        return whole;
    }

    // The start and the size of all that is in the line. Space with a negative length takes the shapes after it back, so that they can end before others or start in front of the first
    // one: the line is aligned with what it covers and has to fit with it, and not with the sum of the lengths (Windows 16.0.20729, Circle Accent Timeline).
    private static (double First, double Extent) GetExtent(List<LayoutBlock> blocks, bool isRow, double position, bool isReversed, List<double>? given, double scale)
    {
        (double first, double last) = (double.PositiveInfinity, double.NegativeInfinity);
        for (int i = 0; i < blocks.Count; i++)
        {
            double size = given is { Count: > 0 } && given[i] > 0 ? given[i] * scale : isRow ? blocks[i].Width : blocks[i].Height;
            double next = position + (isReversed ? -size : size);
            if (size >= 0)
            {
                (first, last) = (Math.Min(first, Math.Min(position, next)), Math.Max(last, Math.Max(position, next)));
            }

            position = next;
        }

        return last >= first ? (first, last - first) : (0, 0);
    }

    // The width of a child of a free container is the one that it had at first, as small as the row around the container made it.
    private static (double Width, double Height) Follow(LayoutPass pass, LayoutItem item, LayoutItem child, double width, double height, double scale)
    {
        // Neither the scale of a column nor a height that followed a smaller shape changes it (Windows 16.0.20729, Alternating Process).
        bool isFirst = item.ScaleX == 1 && !pass.Solver.Store.TryGetFitted(child, ConstraintType.Height, out _);
        if ((isFirst && scale == 1) || double.IsNaN(child.FullWidth))
        {
            child.FullWidth = width;
            return (width, height);
        }

        double followed = child.FullWidth * item.ScaleX;

        // Before the row got smaller, a height that follows the width has the scale of the column as the other heights do (Windows 16.0.20729).
        return (followed, isFirst ? height : pass.HeightAt(child, followed, height));
    }

    // In the last layout of a column in a row that had no room, a text with a rule for a length of its own begins at the default width and not at a greater one (Windows
    // 16.0.20729, Continuous Arrow Process with one shape).
    private static double LimitGrowing(LayoutPass pass, LayoutItem item, LayoutItem child, double width)
    {
        if (width <= ConstraintSolver.DefaultSize || child.Algorithm != AlgorithmType.Text || (item.ScaleX == 1 && !pass.Solver.Store.TryGetReplaced(item, ConstraintType.Width, out _)))
        {
            return width;
        }

        foreach (Rule rule in child.Instance.Rules)
        {
            if (RuleApplier.IsUsable(rule) && rule is { For: ConstraintRelationship.Self, Type: ConstraintType.Width or ConstraintType.Height })
            {
                return ConstraintSolver.DefaultSize;
            }
        }

        return width;
    }

    // A line in it that has a length of its own shrinks alone, and so does a hierarchy; one without has to be whole (Windows 16.0.20729).
    private static bool IsWhole(LayoutPass pass, LayoutBlock block)
    {
        if (block.IsWhole || block.Item.Algorithm is AlgorithmType.HierarchyRoot or AlgorithmType.HierarchyChild)
        {
            return true;
        }

        if (block.Item.Algorithm != AlgorithmType.Linear || ((block.IsScaled || !block.Fits) && !pass.Solver.HasOwn(block.Item, IsRow(block.Item) ? ConstraintType.Width : ConstraintType.Height)))
        {
            return false;
        }

        foreach (PlacedBlock child in block.Children)
        {
            if (!IsWhole(pass, child.Block))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRow(LayoutItem item)
    {
        return Reversal.OfLinear(item, DiagramLinearDirection.FromLeft).IsRow;
    }

    private static bool AreWhole(LayoutPass pass, List<LayoutBlock> blocks)
    {
        foreach (LayoutBlock block in blocks)
        {
            if (!IsWhole(pass, block))
            {
                return false;
            }
        }

        return true;
    }

    // A composite without a width in a row is as wide as the rows in it, and the row around it shrinks until those rows need no scale of their own (macOS 16.118.1,
    // the probes for Table Hierarchy).
    private static bool HugsContent(LayoutPass pass, LayoutItem child)
    {
        if (child.Algorithm != AlgorithmType.Composite || pass.Solver.IsSet(child, ConstraintType.Width))
        {
            return false;
        }

        foreach (LayoutItem inner in child.Children)
        {
            if (IsRowWithoutWidth(pass, inner))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRowWithoutWidth(LayoutPass pass, LayoutItem item)
    {
        return item is { Algorithm: AlgorithmType.Linear, Children.Count: > 0 } && !pass.Solver.IsSet(item, ConstraintType.Width) && IsRow(item);
    }

    private static LayoutBlock Hug(LayoutPass pass, LayoutItem child, double height, LayoutSlot slot, bool probe)
    {
        LayoutBlock measured = pass.ArrangeChild(child, slot.Width, height, slot with { Unscaled = true }, probe: true);
        double width = 0;
        for (int i = 0; i < measured.Children.Count; i++)
        {
            LayoutBlock inner = measured.Children[i].Block;
            width = IsRowWithoutWidth(pass, inner.Item) ? Math.Max(width, inner.Width) : width;
        }

        return (slot.Unscaled && probe) || width > slot.Width + LayoutPass.FitTolerance
            ? pass.Pool.Block(child, 0, measured.Y, width, measured.Height, measured.Children)
            : pass.Arrange(child, new LayoutSlot(width, height, Math.Max(width, slot.Width), Math.Max(height, slot.Height), probe, slot.Unscaled) { HasNoHeight = !pass.Solver.IsSet(child, ConstraintType.Height) });
    }

    // The widths that children had before smaller text gave a part of them back; nothing when no text did. Where children share a font size, the text that needs the
    // smallest one asked first, and the others only grow for that size: they have the width of that text.
    private static void FindGiven(LayoutPass pass, LayoutItem item, List<LayoutBlock> blocks, List<double> given)
    {
        bool gaveBack = false;
        foreach (LayoutBlock block in blocks)
        {
            gaveBack |= block.GreatestWidth > block.Width + LayoutPass.Tolerance;
        }

        if (!gaveBack)
        {
            return;
        }

        List<ConstraintBinding> groups = pass.Solver.GetGroups(item);
        bool sharesFont = false;
        foreach (ConstraintBinding group in groups)
        {
            sharesFont |= ConstraintSolver.IsFontSize(group.Constraint.Type);
        }

        foreach (LayoutBlock block in blocks)
        {
            given.Add(block.GreatestWidth);
        }

        foreach (ConstraintBinding group in groups)
        {
            if (sharesFont && group.Constraint.Type == ConstraintType.PrimaryFontSize)
            {
                KeepFirst(pass, item, group, blocks, given);
            }
        }

        foreach (ConstraintBinding group in groups)
        {
            if (group.Constraint.Type == ConstraintType.Width)
            {
                ShareGiven(group, blocks, given, sharesFont);
            }
        }
    }

    // The members of a group with equal widths all get the width of the one whose text is the smallest.
    private static void ShareGiven(ConstraintBinding group, List<LayoutBlock> blocks, List<double> given, bool sharesFont)
    {
        double least = double.PositiveInfinity;
        for (int i = 0; sharesFont && i < blocks.Count; i++)
        {
            least = IsMember(i) ? Math.Min(least, blocks[i].PrimaryPt) : least;
        }

        double width = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            width = IsMember(i) && blocks[i].PrimaryPt <= least ? Math.Max(width, given[i]) : width;
        }

        for (int i = 0; i < blocks.Count; i++)
        {
            given[i] = IsMember(i) ? width : given[i];
        }

        bool IsMember(int index)
        {
            return given[index] > 0 && group.Targets.Contains(blocks[index].Item);
        }
    }

    // Among texts that share a font size but no width, only the first one with the smallest text asks for more than it needs (macOS 16.118.1, Spiral Picture).
    private static void KeepFirst(LayoutPass pass, LayoutItem item, ConstraintBinding group, List<LayoutBlock> blocks, List<double> given)
    {
        int first = -1;
        for (int i = 0; i < blocks.Count; i++)
        {
            first = IsMember(i) && (first < 0 || blocks[i].PrimaryPt < blocks[first].PrimaryPt) ? i : first;
        }

        for (int i = 0; i < blocks.Count; i++)
        {
            given[i] = i != first && IsMember(i) ? 0 : given[i];
        }

        bool IsMember(int index)
        {
            return given[index] > 0 && group.Targets.Contains(blocks[index].Item) && !HasSharedWidth(pass, item, blocks[index].Item);
        }
    }

    private static bool HasSharedWidth(LayoutPass pass, LayoutItem item, LayoutItem child)
    {
        foreach (ConstraintBinding group in pass.Solver.GetGroups(item))
        {
            if (group.Constraint.Type == ConstraintType.Width && group.Targets.Contains(child))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What the text of the children did to their lengths, from one layout of the flow to the next.</summary>
    /// <param name="Grown">The lengths of children that their text made longer: a smaller scale shrinks these and does not let them grow again.</param>
    /// <param name="Given">The widths that the children had before smaller text gave a part of them back; it is empty when none did.</param>
    /// <param name="Across">How thick the content of a composite without a thickness of its own was at first, or 0: it is the box of the content when the line shrinks.</param>
    private readonly record struct Lengths(List<double> Grown, List<double> Given, List<double> Across);

    private readonly struct Placer(LayoutPass pass, LayoutItem item, LayoutSlot slot, FlowDirection direction, bool isUniform, Lengths lengths) : IPlacer
    {
        public LayoutBlock Place(double scale, bool probe)
        {
            return LinearAlgorithm.Place(pass, item, slot, direction, isUniform, scale, probe, lengths);
        }
    }
}
