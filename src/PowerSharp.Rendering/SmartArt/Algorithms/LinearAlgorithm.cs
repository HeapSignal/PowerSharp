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

        var lengths = new Lengths(item.Children.Count);
        return pass.Flow(item, slot, (scale, probe) => Place(pass, item, slot, direction, isUniform, scale, probe, lengths));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, FlowDirection direction, bool isUniform, double scale, bool probe, Lengths lengths)
    {
        bool isRow = direction.IsRow;
        double scaleX = isRow || isUniform ? scale : 1;
        double scaleY = !isRow || isUniform ? scale : 1;
        var blocks = new LayoutBlock[item.Children.Count];
        double length = 0;
        double thickness = 0;

        double[] grown = lengths.Grown;
        for (int i = 0; i < blocks.Length; i++)
        {
            LayoutItem child = item.Children[i];
            (double width, double height) = pass.SizeOf(child, slot, scaleX, scaleY, cuts: !isUniform);
            bool isContainer = child.Children.Count > 0 && !SpaceAlgorithm.IsGap(child) && child.Algorithm != AlgorithmType.Text;
            if (isContainer)
            {
                // A container without a size of its own has all the room.
                width = pass.Solver.IsSet(child, ConstraintType.Width) ? width : slot.Width;
                height = pass.Solver.IsSet(child, ConstraintType.Height) ? height : slot.Height;
            }

            LayoutBlock block;
            double place = lengths.Given.Length > 0 ? lengths.Given[i] * scale : 0;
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
                block = pass.Arrange(child, isRow ? new LayoutSlot(width, height, width, slot.Height, probe) : new LayoutSlot(width, height, slot.Width, height, probe));
            }
            else
            {
                block = pass.ArrangeChild(child, width, height, slot, probe);
            }

            if (scale == 1 && !hugs)
            {
                // A child that shares the length of one that grew has it already and does not grow itself.
                bool grew = isRow
                    ? block.GrewWider || pass.Solver.Store.TryGetShared(child, ConstraintType.Width, out _)
                    : block.GrewHigher || pass.Solver.Store.TryGetShared(child, ConstraintType.Height, out _);
                // A container without a length of its own is as long as what is in it, and shrinks from there.
                grew |= isContainer && !isUniform && !pass.Solver.IsSet(child, isRow ? ConstraintType.Width : ConstraintType.Height);

                // So is a composite whose content does not fill its box: what is in it counts, and not the box (Windows 16.0.20729, Vertical Picture List and Alternating Flow).
                grew |= isContainer && !isUniform && child.Algorithm == AlgorithmType.Composite && (isRow ? block.Width : block.Height) is var filled && filled > 0 && filled < (isRow ? width : height) - LayoutPass.FitTolerance;
                grown[i] = !grew ? 0 : isRow ? block.Width : block.Height;
            }

            blocks[i] = block;
            length += isRow ? block.Width : block.Height;
            // Space that has a shape is as thick as the shape.
            if (!SpaceAlgorithm.IsGap(child) || child is { Algorithm: AlgorithmType.Space, Instance.HasShape: true })
            {
                thickness = Math.Max(thickness, isRow ? block.Height : block.Width);
            }
        }

        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;

        if (scale == 1 && isRow && !probe && lengths.Given.Length == 0)
        {
            lengths.Given = FindGiven(pass, item, blocks);
        }

        // Text that got smaller and gave back width still counts with all that it had.
        double counted = lengths.Given.Length == 0 ? length : blocks.Select((block, i) => lengths.Given[i] > 0 ? lengths.Given[i] * scale : block.Width).Sum();

        // Shrinking the length alone cannot make the row thinner.
        bool fits = counted <= boxLength + LayoutPass.FitTolerance && (thickness <= boxThickness + LayoutPass.FitTolerance || (scale < 1 && !isUniform));

        // A row that shrinks in both directions does so until what is in it needs no scale of its own.
        fits &= !isUniform || blocks.All(static block => block.IsWhole);
        double left = isRow ? Alignment.Horizontal(item, slot.Width, length) : Alignment.Horizontal(item, slot.Width, thickness);
        double top = isRow ? Alignment.Vertical(item, slot.Height, thickness) : Alignment.Vertical(item, slot.Height, length);
        var placed = new List<PlacedBlock>(blocks.Length);
        double position = direction.IsReversed ? (isRow ? left : top) + length : isRow ? left : top;
        foreach (LayoutBlock block in blocks)
        {
            double size = isRow ? block.Width : block.Height;
            position -= direction.IsReversed ? size : 0;
            double across = Alignment.Across(item, isRow, thickness, isRow ? block.Height : block.Width) + (isRow ? top : left);
            placed.Add(isRow ? new PlacedBlock(block, position - block.X, across - block.Y) : new PlacedBlock(block, across - block.X, position - block.Y));
            position += direction.IsReversed ? 0 : size;
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false);
        return new LayoutBlock(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed) { Fits = fits, Slack = boxLength - counted };
    }

    // A composite without a width in a row is as wide as the rows in it, and the row around it shrinks until those rows need no scale of their own (macOS 16.118.1,
    // the probes for Table Hierarchy).
    private static bool HugsContent(LayoutPass pass, LayoutItem child)
    {
        return child.Algorithm == AlgorithmType.Composite && !pass.Solver.IsSet(child, ConstraintType.Width) && child.Children.Any(inner => IsRowWithoutWidth(pass, inner));
    }

    private static bool IsRowWithoutWidth(LayoutPass pass, LayoutItem item)
    {
        return item is { Algorithm: AlgorithmType.Linear, Children.Count: > 0 } && !pass.Solver.IsSet(item, ConstraintType.Width) && Reversal.OfLinear(item, DiagramLinearDirection.FromLeft).IsRow;
    }

    private static LayoutBlock Hug(LayoutPass pass, LayoutItem child, double height, LayoutSlot slot, bool probe)
    {
        LayoutBlock measured = pass.ArrangeChild(child, slot.Width, height, slot with { Unscaled = true }, probe: true);
        double width = measured.Children.Where(inner => IsRowWithoutWidth(pass, inner.Block.Item)).Max(static inner => inner.Block.Width);
        return (slot.Unscaled && probe) || width > slot.Width + LayoutPass.FitTolerance
            ? new LayoutBlock(child, 0, measured.Y, width, measured.Height, measured.Children)
            : pass.ArrangeChild(child, width, height, slot, probe);
    }

    // The widths that children had before smaller text gave a part of them back; nothing when no text did. Where children share a font size, the text that needs the
    // smallest one asked first, and the others only grow for that size: they have the width of that text.
    private static double[] FindGiven(LayoutPass pass, LayoutItem item, LayoutBlock[] blocks)
    {
        if (!blocks.Any(static block => block.GreatestWidth > block.Width + LayoutPass.Tolerance))
        {
            return [];
        }

        double[] given = [.. blocks.Select(static block => block.GreatestWidth)];
        bool sharesFont = pass.Solver.GetGroups(item).Any(group => ConstraintSolver.IsFontSize(group.Constraint.Type));
        if (sharesFont)
        {
            KeepFirst(pass, item, blocks, given);
        }

        foreach (ConstraintBinding group in pass.Solver.GetGroups(item).Where(group => group.Constraint.Type == ConstraintType.Width))
        {
            int[] members = [.. Enumerable.Range(0, blocks.Length).Where(i => given[i] > 0 && group.Targets.Contains(blocks[i].Item))];
            if (members.Length > 0)
            {
                double least = sharesFont ? members.Min(i => blocks[i].PrimaryPt) : double.PositiveInfinity;
                double width = members.Where(i => blocks[i].PrimaryPt <= least).Max(i => given[i]);
                foreach (int i in members)
                {
                    given[i] = width;
                }
            }
        }

        return given;
    }

    // Among texts that share a font size but no width, only the first one with the smallest text asks for more than it needs (macOS 16.118.1, Spiral Picture).
    private static void KeepFirst(LayoutPass pass, LayoutItem item, LayoutBlock[] blocks, double[] given)
    {
        foreach (ConstraintBinding group in pass.Solver.GetGroups(item).Where(group => group.Constraint.Type == ConstraintType.PrimaryFontSize))
        {
            int[] members = [.. Enumerable.Range(0, blocks.Length).Where(i => given[i] > 0 && group.Targets.Contains(blocks[i].Item) && !HasSharedWidth(pass, item, blocks[i].Item))];
            int first = members.Length == 0 ? -1 : members.MinBy(i => blocks[i].PrimaryPt);
            foreach (int i in members.Where(i => i != first))
            {
                given[i] = 0;
            }
        }
    }

    private static bool HasSharedWidth(LayoutPass pass, LayoutItem item, LayoutItem child)
    {
        return pass.Solver.GetGroups(item).Any(group => group.Constraint.Type == ConstraintType.Width && group.Targets.Contains(child));
    }

    // What the text of the children did to their lengths, from one layout of the flow to the next.
    private sealed class Lengths(int count)
    {
        /// <summary>Gets the lengths of children that their text made longer: a smaller scale shrinks these and does not let them grow again.</summary>
        internal double[] Grown { get; } = new double[count];

        /// <summary>Gets or sets the widths that the children had before smaller text gave a part of them back; it is empty when none did.</summary>
        internal double[] Given { get; set; } = [];
    }
}
