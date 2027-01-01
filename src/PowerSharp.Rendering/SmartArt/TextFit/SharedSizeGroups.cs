// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// The groups of items that share a size through a constraint with <c>op="equ"</c> (FR-SMA-193, FR-SMA-194). Text of a size that the user chose (<c>custT</c>) keeps it
/// and is in no group of font sizes.
/// </summary>
internal static class SharedSizeGroups
{
    // Text that shares a size can change the heights that another group shares, and the other way round.
    private const int Rounds = 6;

    // Font sizes are whole points, so one may be above its bound by the half that rounding adds.
    private const double RoundedPt = 0.5 + LayoutPass.Tolerance;

    /// <summary>Lays children out and gives those that share a size (<c>op="equ"</c>) the least font size and the greatest grown height or width of their group.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="place">Places its children.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="probe">Whether only the sizes matter.</param>
    internal static LayoutBlock Arrange<TPlacer>(LayoutPass pass, LayoutItem item, TPlacer place, double scale, bool probe)
        where TPlacer : struct, IPlacer
    {
        ConstraintSolver solver = pass.Solver;
        List<ConstraintBinding> groups = solver.GetGroups(item);
        List<ConstraintBinding> followers = solver.GetFollowers(item);
        List<ConstraintBinding> growers = solver.GetGrowers(item);
        foreach (ConstraintBinding group in groups)
        {
            SetShared(solver, group, null);
            if (!ConstraintSolver.IsFontSize(group.Constraint.Type))
            {
                SetFollowed(solver, group, null);
            }
        }

        foreach (ConstraintBinding follower in followers)
        {
            SetFollowed(solver, follower, null);
            SetLed(solver, follower, 1);
        }

        foreach (ConstraintBinding grower in growers)
        {
            SetFollowed(solver, grower, null);
        }

        PoolMark mark = pass.Pool.Mark();
        LayoutBlock block = place.Place(scale, probe);
        for (int round = 0; round < Rounds; round++)
        {
            // A size that may not be greater than the one of a text that comes later in the tree is known only now.
            bool changed = HasTextAboveBound(solver, block);
            if (groups.Count == 0 && followers.Count == 0 && growers.Count == 0 && !changed)
            {
                break;
            }

            Dictionary<LayoutItem, LayoutBlock> blocks = pass.Pool.Map();
            Collect(blocks, block);

            // Font sizes come first: the smaller text needs less room than the text that made another group grow, and the next round measures it.
            bool hasSmallerText = false;
            foreach (ConstraintBinding group in groups)
            {
                hasSmallerText |= ConstraintSolver.IsFontSize(group.Constraint.Type) && Share(pass, group, blocks);
            }

            changed |= hasSmallerText;
            foreach (ConstraintBinding group in groups)
            {
                if (ConstraintSolver.IsFontSize(group.Constraint.Type))
                {
                    continue;
                }

                if (hasSmallerText)
                {
                    SetShared(solver, group, null);
                }
                else
                {
                    changed |= Share(pass, group, blocks) || Shrink(solver, group, blocks);
                }
            }

            foreach (ConstraintBinding follower in followers)
            {
                if (Follow(solver, follower, blocks))
                {
                    // The line has other sizes now, so its scale is not known before it was laid out again.
                    SetLed(solver, follower, 1);
                    changed = true;
                }
                else
                {
                    changed |= Lead(solver, follower);
                }
            }

            foreach (ConstraintBinding grower in growers)
            {
                changed |= Grow(solver, grower, blocks);
            }

            if (!changed)
            {
                break;
            }

            pass.Pool.Release(mark);
            block = place.Place(scale, probe);
        }

        return block;
    }

    // The first block of an item counts, in the order of the tree.
    private static void Collect(Dictionary<LayoutItem, LayoutBlock> blocks, LayoutBlock block)
    {
        _ = blocks.TryAdd(block.Item, block);
        for (int i = 0; i < block.Children.Count; i++)
        {
            Collect(blocks, block.Children[i].Block);
        }
    }

    // Gives the members of a group the size that their blocks ask for, and tells whether that changes one of them.
    private static bool Share(LayoutPass pass, ConstraintBinding group, Dictionary<LayoutItem, LayoutBlock> blocks)
    {
        List<LayoutBlock> members = pass.Pool.Blocks(group.Targets.Count);
        for (int i = 0; i < group.Targets.Count; i++)
        {
            if (blocks.TryGetValue(group.Targets[i], out LayoutBlock? member))
            {
                members.Add(member);
            }
        }

        if (FindShared(group, members) is not { } shared)
        {
            return false;
        }

        SetShared(pass.Solver, group, shared);
        return true;
    }

    // When the container of a member made it smaller, the members in other containers that have their whole size get the smallest drawn one, whichever comes first (Windows 16.0.20729).
    private static bool Shrink(ConstraintSolver solver, ConstraintBinding group, Dictionary<LayoutItem, LayoutBlock> blocks)
    {
        ConstraintType type = group.Constraint.Type;
        bool isHeight = type == ConstraintType.Height;
        LayoutItem? smallest = null;
        double least = double.PositiveInfinity;
        for (int i = 0; i < group.Targets.Count; i++)
        {
            LayoutItem target = group.Targets[i];
            if (IsSetBy(solver, group, target) && GetDrawn(target, blocks, isHeight) is > 0 and var drawn && drawn < least && drawn < solver.Get(target, type) - LayoutPass.Tolerance)
            {
                (smallest, least) = (target, drawn);
            }
        }

        bool changed = false;
        for (int i = 0; smallest is not null && i < group.Targets.Count; i++)
        {
            LayoutItem target = group.Targets[i];
            double drawn = GetDrawn(target, blocks, isHeight);

            // The containers that both are in scale the target too, so their part does not count. One that follows already stays as it is.
            double scale = target.Parent == smallest.Parent || !IsSetBy(solver, group, target) || solver.Store.TryGetFitted(target, type, out _) ? 0 : GetSharedScale(group.Declarer, smallest, target, isHeight);
            if (scale > 0 && double.IsFinite(scale) && double.IsFinite(drawn) && least / scale < solver.Get(smallest, type) - LayoutPass.Tolerance && drawn > least + LayoutPass.Tolerance && drawn / scale >= solver.Get(target, type) - LayoutPass.Tolerance)
            {
                solver.Store.Fit(target, type, least / scale);
                changed = true;
            }
        }

        return changed;
    }

    // A list nearer to a member can give it another size than the group has.
    private static bool IsSetBy(ConstraintSolver solver, ConstraintBinding group, LayoutItem member)
    {
        return solver.Store.FindAssignment(member, group.Constraint.Type) is { } assignment && assignment.Declarer == group.Declarer && assignment.Constraint == group.Constraint
            && !(member.Parent is { Algorithm: AlgorithmType.Composite } && solver.IsFromAfar(member, group.Constraint.Type));
    }

    // Of a container its own size counts, and not that of what is in it.
    private static double GetDrawn(LayoutItem member, Dictionary<LayoutItem, LayoutBlock> blocks, bool isHeight)
    {
        if (!blocks.TryGetValue(member, out LayoutBlock? block))
        {
            return double.PositiveInfinity;
        }

        (double width, double height) = member.Children.Count == 0 ? (block.Width, block.Height) : member.Flowed;
        double size = isHeight ? height : width;
        return double.IsNaN(size) ? double.PositiveInfinity : size;
    }

    private static bool HasTextAboveBound(ConstraintSolver solver, LayoutBlock block)
    {
        if (IsAboveBound(solver, block))
        {
            return true;
        }

        for (int i = 0; i < block.Children.Count; i++)
        {
            if (HasTextAboveBound(solver, block.Children[i].Block))
            {
                return true;
            }
        }

        return false;
    }

    // A height or width with op="equ" that refers to a height or width follows the size that was drawn, when the item it refers to comes first in the tree and its
    // own container made it smaller (macOS 16.118.1, the bands of Labeled Hierarchy).
    private static bool Follow(ConstraintSolver solver, ConstraintBinding group, Dictionary<LayoutItem, LayoutBlock> blocks)
    {
        // A connector is not followed: its drawing is shorter than its place by the paddings (Windows 16.0.20729).
        if (solver.FindReference(group) is not { Algorithm: not AlgorithmType.Connector } reference || !IsBeforeAll(reference, group.Targets) || IsInSameTree(reference, group.Targets[0]) || !blocks.TryGetValue(reference, out LayoutBlock? drawn))
        {
            return false;
        }

        ConstraintType type = group.Constraint.ReferenceType;

        // Of a container its own size counts, and not that of what is in it (Windows 16.0.20729).
        (double width, double height) = reference.Children.Count == 0 ? (drawn.Width, drawn.Height) : reference.Flowed;
        double size = type == ConstraintType.Height ? height : width;

        // The containers that both are in scale the target too, so their part does not count (Windows 16.0.20729, Process List and the arrows between shapes).
        LayoutItem first = group.Targets[0];
        double scale = GetSharedScale(group.Declarer, reference, first, group.Constraint.Type == ConstraintType.Height);
        size = scale > 0 && double.IsFinite(scale) ? size / scale : size;
        bool isLeading = GetOwnScale(first, reference, type == ConstraintType.Height) < 1 - LayoutPass.Tolerance;
        size = isLeading ? size / (type == ConstraintType.Height ? reference.Led.Y : reference.Led.X) : size;
        if (double.IsNaN(size))
        {
            return false;
        }

        if (reference.Algorithm == AlgorithmType.Text && type == group.Constraint.Type && size > solver.Get(reference, type) + LayoutPass.Tolerance)
        {
            return Grow(solver, group, blocks);
        }

        bool isFollowing = solver.Store.TryGetFitted(first, group.Constraint.Type, out double known);
        if (size >= solver.Get(reference, type) - LayoutPass.Tolerance)
        {
            // A smaller text can give the item its whole size back.
            if (isFollowing)
            {
                SetFollowed(solver, group, null);
            }

            return isFollowing;
        }

        double value = size * group.Constraint.Factor;
        if (isFollowing && Math.Abs(known - value) < LayoutPass.Tolerance)
        {
            return false;
        }

        SetFollowed(solver, group, value);
        return true;
    }

    // When the line around an item with op="equ" has to shrink, the item that it refers to gets the scale of that line too, and with it all that have their size from the same constraint. Nothing
    // else changes: the line keeps the scale that it needed for the whole size (Windows 16.0.20729, the bands beside a hierarchy).
    private static bool Lead(ConstraintSolver solver, ConstraintBinding follower)
    {
        Constraint constraint = follower.Constraint;
        if (constraint.ReferenceType != constraint.Type || solver.FindReference(follower) is not { Algorithm: not AlgorithmType.Connector } reference || IsInSameTree(reference, follower.Targets[0])
            || IsInside(follower.Targets[0], reference) || (reference.Parent is { Algorithm: AlgorithmType.Composite } && solver.IsFromAfar(reference, constraint.Type)))
        {
            return false;
        }

        bool isHeight = constraint.Type == ConstraintType.Height;
        double least = 1;
        for (int i = 0; i < follower.Targets.Count; i++)
        {
            LayoutItem target = follower.Targets[i];
            if (GetOwnScale(reference, target, isHeight) >= 1 - LayoutPass.Tolerance && GetOwnScale(target, reference, isHeight) is > 0 and var scale)
            {
                least = Math.Min(least, scale);
            }
        }

        if (least >= (isHeight ? reference.Led.Y : reference.Led.X) - LayoutPass.Tolerance)
        {
            return false;
        }

        SetLed(solver, follower, least);
        return true;
    }

    private static void SetLed(ConstraintSolver solver, ConstraintBinding follower, double scale)
    {
        ConstraintType type = follower.Constraint.ReferenceType;
        if (type is not (ConstraintType.Width or ConstraintType.Height) || solver.FindReference(follower) is not { } reference)
        {
            return;
        }

        IReadOnlyList<LayoutItem>? members = solver.Store.FindAssignment(reference, type)?.Targets;
        for (int i = 0; i < (members?.Count ?? 1); i++)
        {
            LayoutItem member = members?[i] ?? reference;
            member.Led = type == ConstraintType.Height ? (member.Led.X, scale) : (scale, member.Led.Y);
        }
    }

    // How much the containers around an item scaled it, below the one that it shares with another item.
    private static double GetOwnScale(LayoutItem item, LayoutItem other, bool isHeight)
    {
        LayoutItem first = item;
        LayoutItem second = other;
        while (first.Depth > second.Depth)
        {
            first = first.Parent!;
        }

        while (second.Depth > first.Depth)
        {
            second = second.Parent!;
        }

        while (first != second)
        {
            (first, second) = (first.Parent!, second.Parent!);
        }

        return isHeight ? item.ScaleY / first.ScaleY : item.ScaleX / first.ScaleX;
    }

    // A height or width that may not be smaller than the one of a text before it grows with that text, also where the constraint alone has no effect (Windows 16.0.20729, Bracket List).
    private static bool Grow(ConstraintSolver solver, ConstraintBinding bound, Dictionary<LayoutItem, LayoutBlock> blocks)
    {
        if (solver.FindReference(bound) is not { Algorithm: AlgorithmType.Text } reference || !blocks.TryGetValue(reference, out LayoutBlock? drawn))
        {
            return false;
        }

        ConstraintType type = bound.Constraint.Type;
        bool isHeight = type == ConstraintType.Height;
        double scale = GetSharedScale(bound.Declarer, reference, bound.Targets[0], isHeight);
        double size = (isHeight ? drawn.Height : drawn.Width) / (scale > 0 && double.IsFinite(scale) ? scale : 1);
        if (size <= solver.Get(reference, type) + LayoutPass.Tolerance)
        {
            return false;
        }

        bool changed = false;
        for (int i = 0; i < bound.Targets.Count; i++)
        {
            LayoutItem target = bound.Targets[i];
            if (size * bound.Constraint.Factor > solver.Get(target, type) + LayoutPass.Tolerance)
            {
                solver.Store.Fit(target, type, size * bound.Constraint.Factor);
                changed = true;
            }
        }

        return changed;
    }

    // A hierarchy shrinks as a whole, so all that is in it has the same scale already (Windows 16.0.20729, hierarchy5 and hierarchy6).
    private static bool IsInside(LayoutItem item, LayoutItem container)
    {
        LayoutItem? parent = item.Parent;
        while (parent is not null && parent != container)
        {
            parent = parent.Parent;
        }

        return parent is not null;
    }

    private static bool IsInSameTree(LayoutItem one, LayoutItem other)
    {
        return GetTree(one) is { } tree && tree == GetTree(other);
    }

    private static LayoutItem? GetTree(LayoutItem item)
    {
        LayoutItem? tree = null;
        for (LayoutItem? parent = item.Parent; parent is { Algorithm: AlgorithmType.HierarchyRoot or AlgorithmType.HierarchyChild }; parent = parent.Parent)
        {
            tree = parent;
        }

        return tree;
    }

    private static bool IsBeforeAll(LayoutItem one, IReadOnlyList<LayoutItem> others)
    {
        for (int i = 0; i < others.Count; i++)
        {
            if (!IsBefore(one, others[i]))
            {
                return false;
            }
        }

        return true;
    }

    // How much the containers around both of two items scaled them, below the item whose constraint connects the two.
    private static double GetSharedScale(LayoutItem declarer, LayoutItem one, LayoutItem other, bool isHeight)
    {
        LayoutItem first = one;
        LayoutItem second = other;

        // The container of the other item right below the first one that both are in.
        LayoutItem? below = null;
        while (first.Depth > second.Depth)
        {
            first = first.Parent!;
        }

        while (second.Depth > first.Depth)
        {
            below = second;
            second = second.Parent!;
        }

        while (first != second)
        {
            first = first.Parent!;
            below = second;
            second = second.Parent!;
        }

        return below is null ? 1 : isHeight ? below.ScaleY / declarer.ScaleY : below.ScaleX / declarer.ScaleX;
    }

    // Whether an item comes earlier in the presentation tree than another one.
    private static bool IsBefore(LayoutItem one, LayoutItem other)
    {
        // Items are numbered with all children of an item in a row, so the ancestors that are siblings tell the order.
        LayoutItem first = one;
        LayoutItem second = other;
        while (first.Depth > second.Depth)
        {
            first = first.Parent!;
        }

        while (second.Depth > first.Depth)
        {
            second = second.Parent!;
        }

        if (first == second)
        {
            return one.Depth < other.Depth;
        }

        while (first.Parent != second.Parent)
        {
            (first, second) = (first.Parent!, second.Parent!);
        }

        return first.Index < second.Index;
    }

    private static void SetFollowed(ConstraintSolver solver, ConstraintBinding group, double? value)
    {
        for (int i = 0; i < group.Targets.Count; i++)
        {
            solver.Store.Fit(group.Targets[i], group.Constraint.Type, value);
        }
    }

    private static bool IsAboveBound(ConstraintSolver solver, LayoutBlock block)
    {
        return block.PrimaryPt > 0 && !block.Item.KeepsTextSize
            && (block.PrimaryPt > solver.GetGreatest(block.Item, ConstraintType.PrimaryFontSize) + RoundedPt || block.SecondaryPt > solver.GetGreatest(block.Item, ConstraintType.SecondaryFontSize) + RoundedPt);
    }

    private static double? FindShared(ConstraintBinding group, List<LayoutBlock> members)
    {
        switch (group.Constraint.Type)
        {
            case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize:
                return FindSharedFont(group, members);
            case ConstraintType.Height or ConstraintType.Width:
                bool isHeight = group.Constraint.Type == ConstraintType.Height;
                double greatest = double.NegativeInfinity;
                foreach (LayoutBlock member in members)
                {
                    greatest = (isHeight ? member.GrewHigher : member.GrewWider) ? Math.Max(greatest, isHeight ? member.Height : member.Width) : greatest;
                }

                foreach (LayoutBlock member in members)
                {
                    if ((isHeight ? member.Height : member.Width) < greatest - LayoutPass.Tolerance)
                    {
                        return greatest;
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static double? FindSharedFont(ConstraintBinding group, List<LayoutBlock> members)
    {
        // A text without letters decides nothing for the others (Windows 16.0.20729, Name and Title Organization Chart).
        bool hasLetters = false;
        foreach (LayoutBlock member in members)
        {
            hasLetters |= !member.Item.HasNoLetters;
        }

        double least = double.PositiveInfinity;
        foreach (LayoutBlock member in members)
        {
            least = (!hasLetters || !member.Item.HasNoLetters) && GetSize(member) is > 0 and var size ? Math.Min(least, GetWhole(size, group.GetPart(member.Item))) : least;
        }

        foreach (LayoutBlock member in members)
        {
            if (GetSize(member) is > 0 and var size && size > Math.Round(least * group.GetPart(member.Item), MidpointRounding.AwayFromZero) + LayoutPass.Tolerance)
            {
                return least;
            }
        }

        return null;

        // Text whose size the user chose decides nothing.
        double GetSize(LayoutBlock member)
        {
            return member.Item.KeepsTextSize ? 0 : group.Constraint.Type == ConstraintType.PrimaryFontSize ? member.PrimaryPt : member.SecondaryPt;
        }
    }

    // The size of the whole group for a text with a part of it: the greatest whole number that the rounded size of the text comes from.
    private static double GetWhole(double size, double part)
    {
        return part == 1 ? size : Math.Max(1, Math.Ceiling((size + 0.5) / part) - 1);
    }

    /// <summary>Gives the members of a group the size that they share, or takes it away with <see langword="null"/>.</summary>
    internal static void SetShared(ConstraintSolver solver, ConstraintBinding group, double? value)
    {
        for (int i = 0; i < group.Targets.Count; i++)
        {
            LayoutItem target = group.Targets[i];
            if (value is null || !ConstraintSolver.IsFontSize(group.Constraint.Type) || !target.KeepsTextSize)
            {
                solver.Store.Share(target, group.Constraint.Type, value * group.GetPart(target));
            }
        }
    }
}
