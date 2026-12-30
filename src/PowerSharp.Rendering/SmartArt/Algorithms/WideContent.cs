// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>Containers on a circle whose own constraints place their content beyond their right edge.</summary>
/// <remarks>
/// Measured in PowerPoint for macOS 16.118.1 (Radial List and about 1,000 definitions of ours): such a container keeps the full size of its content. But when the text of a
/// container needs a smaller font, the layout begins again, and then every other container that it had laid out before that shrinks its content, once and in both directions,
/// until it ends at the edge. This happens before the circle is scaled to its box, so it depends on the sizes that the constraints give, and not on the sizes in the drawing.
/// </remarks>
internal static class WideContent
{
    /// <summary>Decides for each child on the circle whether its content is smaller than its constraints say, and stores it in <see cref="LayoutItem.ContentScale"/>.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The item with the algorithm <c>cycle</c>.</param>
    /// <param name="slot">Its box.</param>
    /// <param name="first">The index of the first child that is on the circle.</param>
    internal static void Settle(LayoutPass pass, LayoutItem item, LayoutSlot slot, int first)
    {
        List<Container>? containers = null;
        for (int i = first; i < item.Children.Count; i++)
        {
            LayoutItem child = item.Children[i];
            if (child.Algorithm != AlgorithmType.Composite || child.Children.Count == 0 || !pass.Solver.IsSet(child, ConstraintType.Width))
            {
                continue;
            }

            child.ContentScale = 1;
            (double width, double height) = pass.SizeOf(child, slot, 1, 1, cuts: false);
            LayoutBlock block = pass.ArrangeChild(child, width, height, slot, probe: true);
            if (block.Width <= width + LayoutPass.FitTolerance)
            {
                child.ContentScale = null;
                continue;
            }

            (containers ??= []).Add(new Container(child, GetScale(block, width), FindTexts(pass, block)));
        }

        if (containers is not null)
        {
            Settle(pass, pass.Solver.GetGroups(item), containers);
        }
    }

    // The scale at which the part of the content that begins in the box ends at its edge.
    private static double GetScale(LayoutBlock block, double width)
    {
        double left = BlockBounds.Of(block.Children).Left;
        double scale = 1;
        foreach (PlacedBlock part in block.Children)
        {
            double start = part.ContentLeft - left;
            if (start < width && start + part.Block.Width > width)
            {
                scale = Math.Min(scale, (width - start) / part.Block.Width);
            }
        }

        return scale;
    }

    private static List<LayoutBlock> FindTexts(LayoutPass pass, LayoutBlock block)
    {
        return [.. block.SelfAndDescendants().Where(leaf => leaf.Item.Algorithm == AlgorithmType.Text && leaf.Item.Custom?.CustomText != true && pass.Text.HasText(leaf.Item))];
    }

    private static void Settle(LayoutPass pass, List<ConstraintBinding> groups, List<Container> containers)
    {
        int laidOut = 0;
        for (int i = 0; i < containers.Count && pass.Solver.Count(); i++)
        {
            Container container = containers[i];
            laidOut = Math.Max(laidOut, i + 1);
            if (!container.Texts.Exists(text => GetsSmaller(pass, groups, text, container.Item.ContentScale ?? 1)))
            {
                continue;
            }

            for (int j = 0; j < laidOut; j++)
            {
                if (j != i)
                {
                    containers[j].Item.ContentScale = containers[j].Scale;
                }
            }

            i = -1;
        }

        foreach (LayoutBlock text in containers.SelectMany(static container => container.Texts))
        {
            pass.Solver.Store.Fit(text.Item, ConstraintType.PrimaryFontSize, null);
            pass.Solver.Store.Fit(text.Item, ConstraintType.SecondaryFontSize, null);
        }

        foreach (ConstraintBinding group in groups)
        {
            SharedSizeGroups.SetShared(pass.Solver, group, null);
        }
    }

    // Whether a text needs a smaller font than the one that it has so far. All in its group get the smaller one then.
    private static bool GetsSmaller(LayoutPass pass, List<ConstraintBinding> groups, LayoutBlock text, double scale)
    {
        LayoutItem item = text.Item;
        ConstraintSolver solver = pass.Solver;
        (double width, double height) = (item.GivenWidth, item.GivenHeight);
        solver.Give(item, text.Width * scale, text.Height * scale);
        bool isSmaller = false;
        foreach (Rule rule in item.Instance.Rules)
        {
            if (Fits())
            {
                break;
            }

            if (!RuleApplier.IsUsable(rule) || rule.For != ConstraintRelationship.Self || !ConstraintSolver.IsFontSize(rule.Type) || RuleApplier.GetGoal(solver, item, rule) is not (> 0 and var goal))
            {
                continue;
            }

            int most = (int)solver.Get(item, rule.Type);
            int least = Math.Max(1, (int)Math.Ceiling(Math.Min(goal, 4000)));
            if (least >= most)
            {
                continue;
            }

            int size = least;
            for (int greatest = most; TextFitter.TryGetNext(size, greatest, out int tried);)
            {
                solver.Store.Fit(item, rule.Type, tried);
                (size, greatest) = Fits() ? (tried, greatest) : (size, tried - 1);
            }

            solver.Store.Fit(item, rule.Type, size);
            isSmaller |= size < most;
            foreach (ConstraintBinding group in groups)
            {
                if (group.Constraint.Type == rule.Type && group.Targets.Contains(item))
                {
                    SharedSizeGroups.SetShared(solver, group, size / group.GetPart(item));
                }
            }
        }

        solver.Give(item, width, height);
        return isSmaller;

        bool Fits()
        {
            return pass.Text.GetOverflow(item, text.Width * scale, text.Height * scale) <= 0;
        }
    }

    /// <summary>A container whose content is wider than it is.</summary>
    /// <param name="Item">The container.</param>
    /// <param name="Scale">The scale at which its content ends at its edge.</param>
    /// <param name="Texts">Its texts with the sizes that the constraints give them.</param>
    private sealed record Container(LayoutItem Item, double Scale, List<LayoutBlock> Texts);
}
