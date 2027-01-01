// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>composite</c>: every child has its place from its own constraints (FR-SMA-170).</summary>
/// <remarks>
/// As in PowerPoint 16.0 build 20625, the rectangle around the children is aligned in the box, wherever the constraints put it, and each direction is scaled
/// alone when it is larger than the box. <c>horzAlign</c> and <c>vertAlign</c> with the value <c>none</c> keep the coordinates.
/// </remarks>
internal static class CompositeAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        (double boxWidth, double boxHeight) = FrameFitter.FitAspect(slot.Width, slot.Height, item.Parameters.GetDouble(ParameterId.AspectRatio, 0));
        double left = (slot.Width - boxWidth) / 2;
        double top = (slot.Height - boxHeight) / 2;
        LayoutSlot box = slot with { Width = boxWidth, Height = boxHeight };
        if (left != 0 || top != 0)
        {
            // The constraints of the children count in the box with the aspect ratio.
            pass.Solver.Give(item, boxWidth, boxHeight);
        }

        LayoutBlock block = pass.Flow(item, box, new Placer(pass, item, box, slot));
        if (left == 0 && top == 0)
        {
            return block;
        }

        LayoutBlock moved = pass.Pool.Block(item, block.X + left, block.Y + top, block.Width, block.Height, Move(pass, block.Children, left, top));
        (moved.Fits, moved.IsScaled, moved.Squeeze) = (block.Fits, block.IsScaled, block.Squeeze);
        return moved;
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot box, LayoutSlot room, double scale, bool probe)
    {
        List<PlacedBlock> placed = pass.Pool.Placed(item.Children.Count);
        foreach (LayoutItem child in item.Children)
        {
            (child.ScaleX, child.ScaleY) = (item.ScaleX, item.ScaleY);

            // A shape has no size either when the composite has none; a line in it is measured with all the room (Windows 16.0.20729).
            bool isLeaf = child.Children.Count == 0;
            (double x, double width) = Solve(
                pass, child, box.HasNoWidth && isLeaf ? 0 : box.Width, ConstraintType.Left, ConstraintType.Right, ConstraintType.CenterX, ConstraintType.Width,
                ConstraintType.LeftOffset, ConstraintType.RightOffset, ConstraintType.CenterXOffset, ConstraintType.WidthOffset);
            (double y, double height) = Solve(
                pass, child, box.HasNoHeight && isLeaf ? 0 : box.Height, ConstraintType.Top, ConstraintType.Bottom, ConstraintType.CenterY, ConstraintType.Height,
                ConstraintType.TopOffset, ConstraintType.BottomOffset, ConstraintType.CenterYOffset, ConstraintType.HeightOffset);
            if (item.ContentScale is { } content and not 1)
            {
                (x, width, y, height) = (x * content, width * content, y * content, height * content);
            }

            if (child.Algorithm == AlgorithmType.Connector)
            {
                // It takes room as if it were a shape there, until it goes to its neighbors.
                placed.Add(new PlacedBlock(pass.Pool.Block(child, 0, 0, width, height), x, y));
                continue;
            }

            (double customWidth, double customHeight) = CustomPlacementApplier.Resize(child, width, height, 1, 1);
            x -= (customWidth - width) / 2;
            y -= (customHeight - height) / 2;
            placed.Add(new PlacedBlock(pass.ArrangeChild(child, customWidth, customHeight, box, probe), x, y));
        }

        var bounds = BlockBounds.Of(placed);
        // Content that is larger than the box with the aspect ratio may take the rest of the room (macOS 16.118.1, Picture Strips).
        double roomWidth = item.ContentScale is null ? room.Width : double.PositiveInfinity;
        double roomHeight = item.ContentScale is null || pass.Solver.IsSet(item, ConstraintType.Height) ? room.Height : double.PositiveInfinity;
        bool fits = bounds.Width <= roomWidth + LayoutPass.FitTolerance && bounds.Height <= roomHeight + LayoutPass.FitTolerance;
        double scaleX = bounds.Width > roomWidth ? roomWidth / bounds.Width : 1;
        double scaleY = bounds.Height > roomHeight ? roomHeight / bounds.Height : 1;

        // Without an alignment the coordinates count from the corner of the box, and what is still outside after the scaling is cut off.
        double keepX = Alignment.KeepsHorizontal(item) ? Math.Max(0, bounds.Left) * scaleX : 0;
        double keepY = Alignment.KeepsVertical(item) ? Math.Max(0, bounds.Top) * scaleY : 0;
        bool isSqueezed = !fits && scale < 1;
        if (isSqueezed)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                PlacedBlock old = placed[i];
                double x = (old.ContentLeft - bounds.Left) * scaleX;
                double y = (old.ContentTop - bounds.Top) * scaleY;
                double width = Math.Max(0, Math.Min(old.Block.Width * scaleX, roomWidth - (Math.Max(0, bounds.Left) * scaleX) - x));
                double height = Math.Max(0, Math.Min(old.Block.Height * scaleY, roomHeight - (Math.Max(0, bounds.Top) * scaleY) - y));
                (old.Block.Item.ScaleX, old.Block.Item.ScaleY) = (item.ScaleX * scaleX, item.ScaleY * scaleY);
                LayoutBlock block = pass.Arrange(old.Block.Item, new LayoutSlot(width, height, width, height, probe));
                block.GrewHigher = old.Block.GrewHigher;
                block.GrewWider = old.Block.GrewWider;

                // An aspect ratio puts the content into the middle of the box. The smaller box keeps it there.
                bool hasRatio = old.Block.Item.Parameters.GetDouble(ParameterId.AspectRatio, 0) > 0;
                placed[i] = new PlacedBlock(block, x, y).Move(-(hasRatio ? old.Block.X * scaleX : block.X), -(hasRatio ? old.Block.Y * scaleY : block.Y));
            }

            bounds = BlockBounds.Of(placed);
            fits = true;
        }

        bounds = BlockBounds.OfContent(placed);
        double moveX = Alignment.Horizontal(item, box.Width, bounds.Width, keepX) - bounds.Left;
        double moveY = Alignment.Vertical(item, box.Height, bounds.Height, keepY) - bounds.Top;
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(moveX, moveY);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false, probe);
        LayoutBlock whole = pass.Pool.Block(item, bounds.Left + moveX, bounds.Top + moveY, bounds.Width, bounds.Height, placed);
        (whole.Fits, whole.Slack, whole.Squeeze) = (fits, 0, isSqueezed ? (scaleX, scaleY) : (1, 1));
        return whole;
    }

    // The start and the size of a child in one direction. A start and a size win over an end; a center gives the size only together with an edge.
    private static (double Start, double Size) Solve(
        LayoutPass pass, LayoutItem child, double available, ConstraintType startType, ConstraintType endType, ConstraintType centerType, ConstraintType sizeType,
        ConstraintType startOffset, ConstraintType endOffset, ConstraintType centerOffset, ConstraintType sizeOffset)
    {
        double? start = Find(startType);
        double? end = Find(endType) + pass.Solver.Get(child, endOffset);
        double? center = Find(centerType);
        double size = Find(sizeType)
            ?? (start is { } from && end is { } to ? to - from
                : center is { } middle && (start ?? end) is { } edge ? 2 * Math.Abs(middle - edge)
                : center is not null ? 0
                : end ?? (available - Math.Max(0, start ?? 0)));
        size = Math.Max(0, size + pass.Solver.Get(child, sizeOffset));
        double place = start
            ?? (end is { } right ? right - size
                : center is { } middleOfChild ? middleOfChild + pass.Solver.Get(child, centerOffset) - (size / 2)
                : 0);
        return (place + pass.Solver.Get(child, startOffset), size);

        double? Find(ConstraintType type)
        {
            return pass.Solver.IsSet(child, type) ? pass.Solver.Get(child, type) * pass.GetInheritedScale(child, child.Parent!, type, isWidth: sizeType == ConstraintType.Width) : null;
        }
    }

    private static List<PlacedBlock> Move(LayoutPass pass, IReadOnlyList<PlacedBlock> blocks, double x, double y)
    {
        List<PlacedBlock> moved = pass.Pool.Placed(blocks.Count);
        for (int i = 0; i < blocks.Count; i++)
        {
            moved.Add(blocks[i].Move(x, y));
        }

        return moved;
    }

    private readonly struct Placer(LayoutPass pass, LayoutItem item, LayoutSlot box, LayoutSlot room) : IPlacer
    {
        public LayoutBlock Place(double scale, bool probe)
        {
            return CompositeAlgorithm.Place(pass, item, box, room, scale, probe);
        }
    }
}
