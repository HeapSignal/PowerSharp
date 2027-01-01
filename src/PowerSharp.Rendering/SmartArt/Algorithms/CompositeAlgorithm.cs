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
    private const int ScaleSteps = 16;

    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        (double boxWidth, double boxHeight) = FrameFitter.FitAspect(slot.Width, slot.Height, item.Parameters.GetDouble(ParameterId.AspectRatio, 0));
        // The box goes to the edge that the alignment names (Windows 16.0.20729).
        double left = Alignment.KeepsHorizontal(item) ? (slot.Width - boxWidth) / 2 : Alignment.Horizontal(item, slot.Width, boxWidth);
        double top = Alignment.KeepsVertical(item) ? (slot.Height - boxHeight) / 2 : Alignment.Vertical(item, slot.Height, boxHeight);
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

    // A shape whose width is equal to its height takes the smaller of both in content that shrinks. Gets what that leaves of a length of another shape that refers to the same length of it.
    private static double LimitToSquare(LayoutPass pass, LayoutItem item, LayoutItem child, ConstraintType type, double size, double scaleX, double scaleY)
    {
        double factor = 1;
        ConstraintType offset = type == ConstraintType.Width ? ConstraintType.WidthOffset : ConstraintType.HeightOffset;
        for (int i = 0; i < item.Children.Count; i++)
        {
            if (pass.Solver.Store.FindAssignment(child, type) is not { } assignment || assignment.Constraint.ReferenceType != type || pass.Solver.FindReference(assignment) is not { } reference
                || reference == child || reference.Parent != item || pass.Solver.IsSet(child, offset))
            {
                return size;
            }

            factor *= assignment.Constraint.Factor;
            if (pass.Solver.IsSquare(reference))
            {
                (double width, double height) = (pass.Solver.Get(reference, ConstraintType.Width) * scaleX, pass.Solver.Get(reference, ConstraintType.Height) * scaleY);
                return Math.Min(size, Math.Min(width, height) * factor);
            }

            child = reference;
        }

        return size;
    }

    // Whether the list of a composite says that a length of a child is equal (op="equ") to a length of the composite, or to a part of it.
    private static bool IsEqualToFrame(LayoutPass pass, LayoutItem item, LayoutItem child, ConstraintType type, ConstraintType other)
    {
        return pass.Solver.Store.FindAssignment(child, type) is { Constraint: { Operator: BoolOperator.Equal, ReferenceFor: ConstraintRelationship.Self } constraint } assignment
            && assignment.Declarer == item && constraint.ReferenceType == other;
    }

    // Shapes that do not shrink, because they are equal to the composite, leave less for the others when they go over the edge by themselves.
    private static double GetPartForFrame(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, BlockBounds bounds, double room, ConstraintType type)
    {
        double extent = room;
        foreach (PlacedBlock child in placed)
        {
            if (IsEqualToFrame(pass, item, child.Block.Item, type, type))
            {
                extent = Math.Max(extent, type == ConstraintType.Width ? child.ContentRight - bounds.Left : child.ContentBottom - bounds.Top);
            }
        }

        return room / extent;
    }

    // A width of a composite gets smaller with a height of a shape in it that is equal to it, and the other way round. So does a height with that of a shape that stays square.
    private static double GetLeftPart(LayoutPass pass, LayoutItem item, ConstraintType frame, double scaleX, double scaleY)
    {
        double left = 1;
        foreach (LayoutItem child in item.Children)
        {
            bool isWidth = IsEqualToFrame(pass, item, child, ConstraintType.Width, frame);
            bool isHeight = IsEqualToFrame(pass, item, child, ConstraintType.Height, frame);
            if (!isWidth && !isHeight)
            {
                continue;
            }

            (double width, double height) = (pass.Solver.Get(child, ConstraintType.Width), pass.Solver.Get(child, ConstraintType.Height));
            double square = pass.Solver.IsSquare(child) ? Math.Min(width * scaleX, height * scaleY) : double.PositiveInfinity;
            left = isWidth && width > 0 ? Math.Min(left, Math.Min(frame == ConstraintType.Width ? width : width * scaleX, square) / width) : left;
            left = isHeight && height > 0 ? Math.Min(left, Math.Min(frame == ConstraintType.Height ? height : height * scaleY, square) / height) : left;
        }

        return left;
    }

    // The part of what a shape loses that goes before it.
    private static double GetAnchor(LayoutPass pass, LayoutItem child, ConstraintType center, ConstraintType end)
    {
        return pass.Solver.IsSet(child, center) ? 0.5 : pass.Solver.IsSet(child, end) ? 1 : 0;
    }

    // A length that refers to another one keeps its value when the shape sets it itself, or when an item above the composite sets it with op="equ". Content with such a length does not
    // shrink together: what does not fit is cut at the box (Windows 16.0.20729).
    private static bool HasEqual(LayoutPass pass, LayoutItem item, ConstraintType type)
    {
        foreach (LayoutItem child in item.Children)
        {
            if (child.Children.Count == 0 && pass.Solver.Store.FindAssignment(child, type) is { } assignment
                && (assignment.Constraint.ReferenceType is not (ConstraintType.None or ConstraintType.Unknown) || ConstraintSolver.IsUnsized(assignment, child))
                && (assignment.Declarer == child || (assignment.Constraint.Operator == BoolOperator.Equal && assignment.Declarer != item)))
            {
                return true;
            }
        }

        return false;
    }

    // Whether a child gets lower with its width while the others keep the scale that they needed before: one that the list of the container says to be at most a part of its width high, or
    // one that takes its height from its width itself, when a child has a rule for its height.
    private static bool FollowsWidth(LayoutPass pass, LayoutItem item, LayoutItem child, bool hasHeightRule)
    {
        return pass.Solver.IsFlat(child, item) || pass.Solver.IsFlatByType(child) || (hasHeightRule && pass.Solver.TakesHeightFromWidth(child));
    }

    private static bool HasFollower(LayoutPass pass, LayoutItem item, bool hasHeightRule)
    {
        foreach (LayoutItem child in item.Children)
        {
            if (FollowsWidth(pass, item, child, hasHeightRule))
            {
                return true;
            }
        }

        return false;
    }

    // Gets the scale that the others keep: the one that the content needs while the child still has its height from before, as far as its own list allows that for the smaller width
    // (Windows 16.0.20729).
    private static double GetKeptScale(LayoutPass pass, LayoutItem item, LayoutSlot box, bool hasHeightRule)
    {
        (double part, double most) = (0, 1);
        (double first, double last) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (LayoutItem child in item.Children)
        {
            (double start, double height) = SolveVertical(pass, child, box.Height);
            (first, last) = (Math.Min(first, start), Math.Max(last, start + height));
            double limit = pass.Solver.GetHeightLimit(child, SolveHorizontal(pass, child, box.Width).Size);
            double left = child.WholeHeight - height > LayoutPass.Tolerance ? (Math.Min(child.WholeHeight, limit) - height) / (child.WholeHeight - height) : 1;
            part = FollowsWidth(pass, item, child, hasHeightRule) ? Math.Max(part, left) : part;

            // The limit of any child counts, also of one that the others do not follow.
            most = limit < child.WholeHeight ? Math.Min(most, left) : most;
        }

        part = Math.Min(part, most);

        if (part >= 1 || item.WholeExtent <= 0)
        {
            return item.WholeScale;
        }

        double extent = (last - first) + ((item.WholeExtent - (last - first)) * part);
        return part <= 0 ? 1 : Math.Min(1, item.WholeScale * item.WholeExtent / extent);
    }

    // Containers of equal height (op="equ") whose children share their height keep the scale that one of them needed at its full width. That holds when the other children have no height from
    // their own width, or when the bound in their own list is now below the height that they had at the full width (Windows 16.0.20729).
    private static bool KeepsSharedScale(LayoutPass pass, LayoutItem item, LayoutSlot box)
    {
        if (!pass.Solver.IsShared(item, ConstraintType.Height) && pass.Solver.Store.FindAssignment(item, ConstraintType.Height)?.Constraint.Operator != BoolOperator.Equal)
        {
            return false;
        }

        foreach (LayoutItem child in item.Children)
        {
            if (!pass.Solver.IsShared(child, ConstraintType.Height) && pass.Solver.TakesHeightFromWidth(child)
                && pass.Solver.GetHeightLimit(child, SolveHorizontal(pass, child, box.Width).Size) >= child.WholeHeight)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasHeightRule(LayoutItem item)
    {
        foreach (LayoutItem child in item.Children)
        {
            foreach (Rule rule in child.Instance.Rules)
            {
                // A rule with nothing but a max changes no height, and counts here too (Windows 16.0.20729).
                if (rule is { Type: ConstraintType.Height, For: ConstraintRelationship.Self })
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static LayoutBlock PlaceAround(LayoutPass pass, LayoutItem item, LayoutSlot box, LayoutSlot room, double scale, bool probe)
    {
        LayoutBlock block = Place(pass, item, box, room, scale, probe, isAgain: false);
        if ((!block.Fits && scale == 1) || !IsWhole(item, box) || !HasHeightRule(item))
        {
            return block;
        }

        foreach (LayoutItem child in item.Children)
        {
            if (pass.Solver.GoesAround(child))
            {
                // With a rule for a height it goes around again, and the others keep the scale that they have (Windows 16.0.20729).
                return Place(pass, item, box, room, scale, probe, isAgain: true);
            }
        }

        return block;
    }

    private static bool IsWhole(LayoutItem item, LayoutSlot box)
    {
        return item.ScaleX == 1 && item.ScaleY == 1 && !(box.Width < item.WholeWidth - LayoutPass.Tolerance);
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot box, LayoutSlot room, double scale, bool probe, bool isAgain)
    {
        List<PlacedBlock> placed = pass.Pool.Placed(item.Children.Count);
        bool isWhole = !isAgain && IsWhole(item, box);
        item.WholeWidth = isWhole ? box.Width : item.WholeWidth;
        item.WholeScale = isWhole ? 1 : item.WholeScale;
        bool settlesAgain = !isWhole && HasHeightRule(item);
        bool hasHeightRule = item.WholeScale < 1 && HasHeightRule(item);
        double keptScale = item.WholeScale < 1 && HasFollower(pass, item, hasHeightRule) ? GetKeptScale(pass, item, box, hasHeightRule) : 1;
        bool keepsSharedScale = !isWhole && item.WholeScale < 1 && KeepsSharedScale(pass, item, box);
        foreach (LayoutItem child in item.Children)
        {
            pass.Solver.Settle(child, box.Width, isWhole, settlesAgain);
        }

        foreach (LayoutItem child in item.Children)
        {
            (child.ScaleX, child.ScaleY) = (item.ScaleX, item.ScaleY);

            // A shape has no size either when the composite has none; a line in it is measured with all the room (Windows 16.0.20729).
            bool isLeaf = child.Children.Count == 0;
            (double x, double width) = SolveHorizontal(pass, child, box.HasNoWidth && isLeaf ? 0 : box.Width);
            (double y, double height) = SolveVertical(pass, child, box.HasNoHeight && isLeaf ? 0 : box.Height);
            // A shape that is as high as its width allows got lower with it, and the others keep the scale that they needed before (Windows 16.0.20729).
            child.WholeHeight = isWhole ? height : child.WholeHeight;
            if (keepsSharedScale && pass.Solver.IsShared(child, ConstraintType.Height))
            {
                height = Math.Min(height, child.WholeHeight * item.WholeScale);
            }
            else
            {
                height *= keptScale < 1 && !FollowsWidth(pass, item, child, hasHeightRule) ? keptScale : 1;
            }

            (width, height) = (width * child.Led.X, height * child.Led.Y);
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

            child.Box = (customWidth, customHeight);

            // Nor does a text grow in a composite that has no height.
            bool isFlat = box.HasNoHeight && isLeaf && customHeight <= 0;
            placed.Add(new PlacedBlock(pass.ArrangeChild(child, customWidth, customHeight, isFlat ? box with { Height = 0, MaxHeight = 0 } : box, probe), x, y));
        }

        var bounds = BlockBounds.Of(placed);
        item.WholeExtent = isWhole && scale == 1 ? bounds.Height : item.WholeExtent;
        // Content that is larger than the box with the aspect ratio may take the rest of the room (macOS 16.118.1, Picture Strips).
        // In a snake or a circle content is as high as it asks for when the composite has no height or a rule without an end for it, and the container shrinks with it (Windows
        // 16.0.20729, Meet the Team Card Vertical).
        bool isInGrid = item.Parent is { Algorithm: AlgorithmType.Snake or AlgorithmType.Cycle };
        bool isWideAsContent = item.ContentScale is not null || (isInGrid && (box.HasNoWidth || GrowsFreely(pass, item, ConstraintType.Width)));
        double roomWidth = isWideAsContent ? double.PositiveInfinity : room.Width;
        bool isHighAsContent = isInGrid ? box.HasNoHeight || GrowsFreely(pass, item, ConstraintType.Height) : item.ContentScale is not null && !pass.Solver.IsSet(item, ConstraintType.Height);
        double roomHeight = isHighAsContent ? double.PositiveInfinity : room.Height;
        bool fits = bounds.Width <= roomWidth + LayoutPass.FitTolerance && bounds.Height <= roomHeight + LayoutPass.FitTolerance;
        double scaleX = bounds.Width > roomWidth ? roomWidth / bounds.Width : 1;
        double scaleY = bounds.Height > roomHeight ? roomHeight / bounds.Height : 1;
        bool hasBoxRatio = item.Parameters.GetDouble(ParameterId.AspectRatio, 0) > 0;
        bool hasFrame = false;
        (double leftX, double leftY) = (1, 1);
        if (!fits && scale < 1 && item.ContentScale is null && !hasBoxRatio && HasEqual(pass, item, scaleY < 1 ? ConstraintType.Height : ConstraintType.Width))
        {
            item.WholeScale = isWhole ? scaleY : item.WholeScale;
            (scaleX, scaleY) = (scaleY < 1 ? scaleX : 1, 1);
        }
        else if (!fits && scale < 1 && item.ContentScale is null && !hasBoxRatio)
        {
            // Only one direction is searched, heights first (Windows 16.0.20729).
            if (scaleY < 1)
            {
                scaleY = FindScale(pass, item, placed, roomHeight, isWidth: false) ?? scaleY;
                scaleY *= GetPartForFrame(pass, item, placed, bounds, roomHeight, ConstraintType.Height);
            }
            else
            {
                scaleX = FindScale(pass, item, placed, roomWidth, isWidth: true) ?? scaleX;
                scaleX *= GetPartForFrame(pass, item, placed, bounds, roomWidth, ConstraintType.Width);
            }

            hasFrame = true;
            (leftX, leftY) = (GetLeftPart(pass, item, ConstraintType.Width, scaleX, scaleY), GetLeftPart(pass, item, ConstraintType.Height, scaleX, scaleY));
        }

        if (!fits && scale < 1 && item.ContentScale is null && hasBoxRatio)
        {
            // Content that is too large for all of the room keeps its shape and goes back into the box with the aspect ratio (Windows 16.0.20729).
            scaleX = scaleY = GetCommonScale(placed, bounds, box, room);
            (roomWidth, roomHeight) = (box.Width, box.Height);
        }

        // Without an alignment the coordinates count from the corner of the box, and what is still outside after the scaling is cut off.
        double keepX = Alignment.KeepsHorizontal(item) ? Math.Max(0, bounds.Left) * scaleX : 0;
        double keepY = Alignment.KeepsVertical(item) ? Math.Max(0, bounds.Top) * scaleY : 0;
        bool isSqueezed = !fits && scale < 1;
        if (isSqueezed)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                PlacedBlock old = placed[i];
                bool hasRatio = old.Block.Item.Parameters.GetDouble(ParameterId.AspectRatio, 0) > 0;
                double x = (old.ContentLeft - bounds.Left) * scaleX;
                double y = (old.ContentTop - bounds.Top) * scaleY;
                double width = Math.Max(0, Math.Min(old.Block.Width * scaleX, roomWidth - (Math.Max(0, bounds.Left) * scaleX) - x));
                double height = Math.Max(0, Math.Min(old.Block.Height * scaleY, roomHeight - (Math.Max(0, bounds.Top) * scaleY) - y));

                // A container gets its own box times the scale, and places its content in it again (Windows 16.0.20729, Vertical Curved List).
                bool isContainer = old.Block.Item.Children.Count > 0 && !hasRatio;
                if (isContainer)
                {
                    (x, y) = ((old.X - bounds.Left) * scaleX, (old.Y - bounds.Top) * scaleY);
                    (width, height) = (old.Block.Item.Box.Width * scaleX, old.Block.Item.Box.Height * scaleY);
                }

                if (hasFrame && scaleX < 1 && IsEqualToFrame(pass, item, old.Block.Item, ConstraintType.Width, ConstraintType.Width))
                {
                    // A length that is equal to the same one of the composite does not shrink (Windows 16.0.20729).
                    width = Math.Max(0, Math.Min(isContainer ? old.Block.Item.Box.Width : old.Block.Width, roomWidth - x));
                }
                else if (hasFrame && scaleY < 1 && IsEqualToFrame(pass, item, old.Block.Item, ConstraintType.Height, ConstraintType.Height))
                {
                    height = Math.Max(0, Math.Min(isContainer ? old.Block.Item.Box.Height : old.Block.Height, roomHeight - y));
                }

                if (pass.Solver.IsSquare(old.Block.Item))
                {
                    // op="equ" holds for the smaller sizes too (Windows 16.0.20729).
                    (x, y) = (x + (Math.Max(0, width - height) / 2), y + (Math.Max(0, height - width) / 2));
                    width = height = Math.Min(width, height);
                }
                else
                {
                    // So does a length that refers to one of such a shape, with and without op (Windows 16.0.20729, Vertical Curved List).
                    // It keeps the edge or the center that places it.
                    LayoutItem child = old.Block.Item;
                    double narrower = LimitToSquare(pass, item, child, ConstraintType.Width, width, scaleX, scaleY);
                    double lower = LimitToSquare(pass, item, child, ConstraintType.Height, height, scaleX, scaleY);
                    x += (width - narrower) * GetAnchor(pass, child, ConstraintType.CenterX, ConstraintType.Right);
                    y += (height - lower) * GetAnchor(pass, child, ConstraintType.CenterY, ConstraintType.Bottom);
                    (width, height) = (narrower, lower);
                }

                // The frame that got smaller with a shape in it takes in what would stand outside.
                x = leftX < 1 ? Math.Max(0, Math.Min(x, (box.Width * leftX) - width - bounds.Left)) : x;
                y = leftY < 1 ? Math.Max(0, Math.Min(y, (box.Height * leftY) - height - bounds.Top)) : y;

                (old.Block.Item.ScaleX, old.Block.Item.ScaleY) = (item.ScaleX * scaleX, item.ScaleY * scaleY);
                LayoutBlock block = pass.Arrange(old.Block.Item, new LayoutSlot(width, height, width, height, probe));
                block.GrewHigher = old.Block.GrewHigher;
                block.GrewWider = old.Block.GrewWider;

                // An aspect ratio puts the content into the middle of the box. The smaller box keeps it there.
                placed[i] = new PlacedBlock(block, x, y).Move(-(hasRatio ? old.Block.X * scaleX : isContainer ? 0 : block.X), -(hasRatio ? old.Block.Y * scaleY : isContainer ? 0 : block.Y));
            }

            bounds = BlockBounds.Of(placed);
            fits = true;
        }

        bounds = BlockBounds.OfContent(placed);
        double moveX = Alignment.Horizontal(item, box.Width * leftX, bounds.Width, keepX) - bounds.Left;
        double moveY = Alignment.Vertical(item, box.Height * leftY, bounds.Height, keepY) - bounds.Top;
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(moveX, moveY);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false, probe);
        LayoutBlock whole = pass.Pool.Block(item, bounds.Left + moveX, bounds.Top + moveY, bounds.Width, bounds.Height, placed);
        (whole.Fits, whole.Slack, whole.Squeeze) = (fits, 0, isSqueezed ? (scaleX, scaleY) : (1, 1));
        return whole;
    }

    private static bool GrowsFreely(LayoutPass pass, LayoutItem item, ConstraintType type)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (rule.Type == type && rule.For == ConstraintRelationship.Self && RuleApplier.IsUsable(rule) && double.IsPositiveInfinity(RuleApplier.GetGoal(pass.Solver, item, rule)))
            {
                return true;
            }
        }

        return false;
    }

    // Content that is larger than the room shrinks in both directions together until it fits into the box with the aspect ratio. Before that the box grows while it is too small for
    // the content, at most to the longer side of the room. The distances of the children grow with it and their sizes do not, and the scale is the one that this content needs
    // (Windows 16.0.20729).
    private static double GetCommonScale(List<PlacedBlock> placed, BlockBounds bounds, LayoutSlot box, LayoutSlot room)
    {
        if (box is not { Width: > 0, Height: > 0 })
        {
            return 0;
        }

        bool isTall = bounds.Height > room.Height + LayoutPass.FitTolerance;
        bool canGrow = isTall ? room.Height <= box.Height + LayoutPass.FitTolerance : room.Width <= box.Width + LayoutPass.FitTolerance;
        double growth = 1;
        foreach (PlacedBlock child in placed)
        {
            double needed = isTall ? Divide(child.Block.Height, box.Height - (child.ContentTop - bounds.Top)) : Divide(child.Block.Width, box.Width - (child.ContentLeft - bounds.Left));
            growth = canGrow ? Math.Max(growth, needed) : 1;
        }

        growth = Math.Min(growth, Math.Max(room.Width / box.Width, room.Height / box.Height));
        (double width, double height) = (box.Width, box.Height);
        foreach (PlacedBlock child in placed)
        {
            width = Math.Max(width, ((child.ContentLeft - bounds.Left) * growth) + child.Block.Width);
            height = Math.Max(height, ((child.ContentTop - bounds.Top) * growth) + child.Block.Height);
        }

        return Math.Min(box.Width / width, box.Height / height);

        static double Divide(double size, double available)
        {
            return available > 0 ? size / available : double.PositiveInfinity;
        }
    }

    // The scale at which the content fits when only the sizes get smaller and the places that refer to a length stay. All of the content then gets this scale, its places too, so a part of
    // the room stays free (Windows 16.0.20729). Nothing when no scale is small enough.
    private static double? FindScale(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, double room, bool isWidth)
    {
        (double low, double high) = (0, 1);
        for (int i = 0; i < ScaleSteps; i++)
        {
            double middle = (low + high) / 2;
            (low, high) = GetExtent(middle) <= room ? (middle, high) : (low, middle);
        }

        return low > 0 ? low : null;

        double GetExtent(double scale)
        {
            (double first, double last) = (double.PositiveInfinity, double.NegativeInfinity);
            foreach (PlacedBlock child in placed)
            {
                double start = isWidth ? child.ContentLeft : child.ContentTop;
                start *= pass.Solver.ComesFrom(child.Block.Item, isWidth ? ConstraintType.Left : ConstraintType.Top, item, isWidth ? ConstraintType.Width : ConstraintType.Height) ? 1 : scale;
                (first, last) = (Math.Min(first, start), Math.Max(last, start + ((isWidth ? child.Block.Width : child.Block.Height) * scale)));
            }

            return last - first;
        }
    }

    /// <summary>Gets the size of a child in a box, also when it comes from the edges of the child or from the rest of the box.</summary>
    internal static double GetSize(LayoutPass pass, LayoutItem child, double available, ConstraintType type)
    {
        return type == ConstraintType.Width
            ? SolveHorizontal(pass, child, available).Size
            : SolveVertical(pass, child, available).Size;
    }

    private static (double Start, double Size) SolveHorizontal(LayoutPass pass, LayoutItem child, double available)
    {
        return Solve(
            pass, child, available, ConstraintType.Left, ConstraintType.Right, ConstraintType.CenterX, ConstraintType.Width,
            ConstraintType.LeftOffset, ConstraintType.RightOffset, ConstraintType.CenterXOffset, ConstraintType.WidthOffset);
    }

    private static (double Start, double Size) SolveVertical(LayoutPass pass, LayoutItem child, double available)
    {
        return Solve(
            pass, child, available, ConstraintType.Top, ConstraintType.Bottom, ConstraintType.CenterY, ConstraintType.Height,
            ConstraintType.TopOffset, ConstraintType.BottomOffset, ConstraintType.CenterYOffset, ConstraintType.HeightOffset);
    }

    // The start and the size of a child in one direction. A start and a size win over an end; a center gives the size only together with an edge. What has only an end goes from the
    // start of the box to it, and begins there also in a box that became smaller (Windows 16.0.20729).
    private static (double Start, double Size) Solve(
        LayoutPass pass, LayoutItem child, double available, ConstraintType startType, ConstraintType endType, ConstraintType centerType, ConstraintType sizeType,
        ConstraintType startOffset, ConstraintType endOffset, ConstraintType centerOffset, ConstraintType sizeOffset)
    {
        double? start = Find(startType);
        double? end = Find(endType) + pass.Solver.Get(child, endOffset);
        double? center = Find(centerType);
        double? given = Find(sizeType);
        bool isKept = pass.Solver.Store.TryGetFixed(child, sizeType, out double kept) && !pass.Solver.IsSet(child, sizeType);
        double size = given
            ?? (isKept ? kept : start is { } from && end is { } to ? to - from
                : center is { } middle && (start ?? end) is { } edge ? 2 * Math.Abs(middle - edge)
                : center is not null ? 0
                : end ?? (available > 0 ? pass.Solver.Bound(child, sizeType, available - Math.Max(0, start ?? 0)) : 0));
        // The size that is kept has its offset already.
        size = Math.Max(0, size + (isKept ? 0 : pass.Solver.Get(child, sizeOffset)));
        double place = start
            ?? (end is { } right ? given is null && center is null ? -pass.Solver.Get(child, sizeOffset) : right - size
                : center is { } middleOfChild ? middleOfChild + pass.Solver.Get(child, centerOffset) - (size / 2)
                : 0);
        return (place + pass.Solver.Get(child, startOffset), size);

        double? Find(ConstraintType type)
        {
            if (!pass.Solver.IsSet(child, type))
            {
                return null;
            }

            return pass.Solver.IsFromAfar(child, type)
                ? pass.Solver.GetAfterShrinking(child, type)
                : pass.Solver.Get(child, type) * pass.GetInheritedScale(child, child.Parent!, type, isWidth: sizeType == ConstraintType.Width);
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
            return PlaceAround(pass, item, box, room, scale, probe);
        }
    }
}
