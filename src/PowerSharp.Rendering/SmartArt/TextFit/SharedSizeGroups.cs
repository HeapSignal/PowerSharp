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
    internal static LayoutBlock Arrange(ConstraintSolver solver, LayoutItem item, Func<LayoutBlock> place)
    {
        List<ConstraintBinding> groups = [.. solver.Groups.Where(group => group.Declarer == item)];
        foreach (ConstraintBinding group in groups)
        {
            SetShared(solver, group, null);
        }

        LayoutBlock block = place();
        for (int round = 0; round < Rounds; round++)
        {
            // A size that may not be greater than the one of a text that comes later in the tree is known only now.
            bool changed = block.SelfAndDescendants().Any(inner => IsAboveBound(solver, inner));
            if (groups.Count == 0 && !changed)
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

            if (!changed)
            {
                break;
            }

            block = place();
        }

        return block;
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
        foreach (LayoutItem target in group.Targets)
        {
            if (value is null || !ConstraintSolver.IsFontSize(group.Constraint.Type) || target.Custom?.CustomText != true)
            {
                solver.Store.Share(target, group.Constraint.Type, value * group.GetPart(target));
            }
        }
    }
}
