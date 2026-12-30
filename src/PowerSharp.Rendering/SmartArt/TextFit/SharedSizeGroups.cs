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
    /// <param name="solver">The values.</param>
    /// <param name="item">The container.</param>
    /// <param name="place">Places its children at a scale; the second argument says whether only the sizes matter.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="probe">Whether only the sizes matter.</param>
    internal static LayoutBlock Arrange(ConstraintSolver solver, LayoutItem item, Func<double, bool, LayoutBlock> place, double scale, bool probe)
    {
        IReadOnlyList<ConstraintBinding> groups = solver.GetGroups(item);
        IReadOnlyList<ConstraintBinding> followers = solver.GetFollowers(item);
        for (int i = 0; i < groups.Count; i++)
        {
            SetShared(solver, groups[i], null);
        }

        foreach (ConstraintBinding follower in followers)
        {
            SetFollowed(solver, follower, null);
        }

        LayoutBlock block = place(scale, probe);
        for (int round = 0; round < Rounds; round++)
        {
            // A size that may not be greater than the one of a text that comes later in the tree is known only now.
            bool changed = HasTextAboveBound(solver, block);
            if (groups.Count == 0 && followers.Count == 0 && !changed)
            {
                break;
            }

            var blocks = new Dictionary<LayoutItem, LayoutBlock>();
            foreach (LayoutBlock inner in block.SelfAndDescendants())
            {
                _ = blocks.TryAdd(inner.Item, inner);
            }

            bool hasSmallerText = false;
            foreach (ConstraintBinding group in groups.OrderBy(static group => ConstraintSolver.IsFontSize(group.Constraint.Type) ? 0 : 1))
            {
                if (hasSmallerText && !ConstraintSolver.IsFontSize(group.Constraint.Type))
                {
                    // The smaller text needs less room than the text that made this group grow. The next round measures it.
                    SetShared(solver, group, null);
                    continue;
                }

                LayoutBlock[] members = [.. group.Targets.Select(blocks.GetValueOrDefault).OfType<LayoutBlock>()];
                if (FindShared(group, members) is { } shared)
                {
                    SetShared(solver, group, shared);
                    changed = true;
                    hasSmallerText |= ConstraintSolver.IsFontSize(group.Constraint.Type);
                }
            }

            foreach (ConstraintBinding follower in followers)
            {
                changed |= Follow(solver, follower, blocks);
            }

            if (!changed)
            {
                break;
            }

            block = place(scale, probe);
        }

        return block;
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
        if (solver.FindReference(group) is not { } reference || group.Targets.Any(target => !IsBefore(reference, target)) || !blocks.TryGetValue(reference, out LayoutBlock? drawn))
        {
            return false;
        }

        ConstraintType type = group.Constraint.ReferenceType;
        double size = type == ConstraintType.Height ? drawn.Height : drawn.Width;

        // The containers that both are in scale the target too, so their part does not count (Windows 16.0.20729, Process List and the arrows between shapes).
        LayoutItem first = group.Targets[0];
        double scale = GetSharedScale(group.Declarer, reference, first, type == ConstraintType.Height);
        size = scale > 0 && double.IsFinite(scale) ? size / scale : size;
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

    // How much the containers around both of two items scaled them, below the item whose constraint connects the two.
    private static double GetSharedScale(LayoutItem declarer, LayoutItem one, LayoutItem other, bool isHeight)
    {
        List<LayoutItem> first = PathTo(one);
        List<LayoutItem> second = PathTo(other);
        int i = 1;
        while (i < first.Count && i < second.Count && first[i] == second[i])
        {
            i++;
        }

        return i >= second.Count ? 1 : isHeight ? second[i].ScaleY / declarer.ScaleY : second[i].ScaleX / declarer.ScaleX;
    }

    // Whether an item comes earlier in the presentation tree than another one.
    private static bool IsBefore(LayoutItem one, LayoutItem other)
    {
        List<LayoutItem> first = PathTo(one);
        List<LayoutItem> second = PathTo(other);
        int i = 0;
        while (i < first.Count && i < second.Count && first[i] == second[i])
        {
            i++;
        }

        return i == first.Count ? i < second.Count
            : i < second.Count && first[i].Parent!.Children.TakeWhile(child => child != first[i]).All(child => child != second[i]);
    }

    private static List<LayoutItem> PathTo(LayoutItem item)
    {
        var path = new List<LayoutItem>();
        for (LayoutItem? step = item; step is not null; step = step.Parent)
        {
            path.Insert(0, step);
        }

        return path;
    }

    private static void SetFollowed(ConstraintSolver solver, ConstraintBinding group, double? value)
    {
        foreach (LayoutItem target in group.Targets)
        {
            solver.Store.Fit(target, group.Constraint.Type, value);
        }
    }

    private static bool IsAboveBound(ConstraintSolver solver, LayoutBlock block)
    {
        return block.PrimaryPt > 0 && block.Item.Custom?.CustomText != true
            && (block.PrimaryPt > solver.GetGreatest(block.Item, ConstraintType.PrimaryFontSize) + RoundedPt || block.SecondaryPt > solver.GetGreatest(block.Item, ConstraintType.SecondaryFontSize) + RoundedPt);
    }

    private static double? FindShared(ConstraintBinding group, LayoutBlock[] members)
    {
        ConstraintType type = group.Constraint.Type;
        switch (type)
        {
            case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize:
                (double Size, double Part)[] sizes = [.. members.Where(static member => member.Item.Custom?.CustomText != true)
                    .Select(member => (type == ConstraintType.PrimaryFontSize ? member.PrimaryPt : member.SecondaryPt, group.GetPart(member.Item))).Where(static size => size.Item1 > 0)];

                double least = sizes.Length == 0 ? 0 : sizes.Min(size => GetWhole(size.Size, size.Part));
                return sizes.Any(size => size.Size > Math.Round(least * size.Part, MidpointRounding.AwayFromZero) + LayoutPass.Tolerance) ? least : null;
            case ConstraintType.Height when members.Any(static member => member.GrewHigher):
                double highest = members.Where(static member => member.GrewHigher).Max(static member => member.Height);
                return members.Any(member => member.Height < highest - LayoutPass.Tolerance) ? highest : null;
            case ConstraintType.Width when members.Any(static member => member.GrewWider):
                double widest = members.Where(static member => member.GrewWider).Max(static member => member.Width);
                return members.Any(member => member.Width < widest - LayoutPass.Tolerance) ? widest : null;
            default:
                return null;
        }
    }

    // The size of the whole group for a text with a part of it: the greatest whole number that the rounded size of the text comes from.
    private static double GetWhole(double size, double part)
    {
        return part == 1 ? size : Math.Max(1, Math.Ceiling((size + 0.5) / part) - 1);
    }

    private static void SetShared(ConstraintSolver solver, ConstraintBinding group, double? value)
    {
        for (int i = 0; i < group.Targets.Count; i++)
        {
            LayoutItem target = group.Targets[i];
            if (value is null || !ConstraintSolver.IsFontSize(group.Constraint.Type) || target.Custom?.CustomText != true)
            {
                solver.Store.Share(target, group.Constraint.Type, value * group.GetPart(target));
            }
        }
    }
}
