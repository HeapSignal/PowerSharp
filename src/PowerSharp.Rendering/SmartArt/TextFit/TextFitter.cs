// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// Makes the text of an item fit its shape with the rules of the item (FR-SMA-192, spec 18 section 6.7): smaller text, or a higher or wider shape. Text that
/// has no rule keeps its size. Sizes are whole points, as measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md).
/// </summary>
internal static class TextFitter
{
    // Growth for text ends when the rest is no more than this part of the length.
    private const double EnoughGrowth = 0.02;
    private const int GrowthSteps = 12;

    /// <summary>How many times the greatest width a text is tried with to see whether it would take fewer lines.</summary>
    private const double UnboundedWidth = 64;

    /// <summary>Applies the rules of an item with text to itself.</summary>
    /// <returns>The size of the item, how much too high the text still is in points, and the width that the item had before smaller text gave a part of it back.</returns>
    internal static (double Width, double Height, double Overflow, double GreatestWidth) Fit(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        ConstraintSolver solver = pass.Solver;
        solver.Store.Fit(item, ConstraintType.PrimaryFontSize, null);
        solver.Store.Fit(item, ConstraintType.SecondaryFontSize, null);
        double declared = pass.Trace is null ? 0 : solver.Get(item, ConstraintType.PrimaryFontSize);
        double width = slot.Width;
        double height = slot.Height;
        double greatestWidth = width;
        ConstraintType grown = ConstraintType.None;

        // Smaller corners would leave more width, but text does not get larger when the containers around it shrink (macOS 16.118.1, Vertical Block List).
        bool isWhole = item.ScaleX >= 1 && item.ScaleY >= 1;
        if (!isWhole)
        {
            Limit(ConstraintType.PrimaryFontSize, GetGreatestPt(solver, item));
            Limit(ConstraintType.SecondaryFontSize, item.WholeSecondaryPt);
        }

        // The trace tells the size of the constraint, not the limit, as the one that the first rule replaces.
        double replaced = isWhole ? 0 : declared;
        double overflow = Overflow(width, height);
        foreach (Rule rule in item.Instance.Rules)
        {
            if (overflow <= 0)
            {
                break;
            }

            if (!RuleApplier.IsUsable(rule) || rule.For != ConstraintRelationship.Self)
            {
                continue;
            }

            // What the constraints allow at most holds for the rules too.
            double goal = Math.Min(RuleApplier.GetGoal(solver, item, rule), ConstraintSolver.IsFontSize(rule.Type) ? double.PositiveInfinity : solver.GetGreatest(item, rule.Type));
            if (double.IsNaN(goal))
            {
                continue;
            }

            switch (rule.Type)
            {
                case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize when item.Custom?.CustomText != true:
                    double current = solver.Get(item, rule.Type);
                    int least = Math.Max(1, (int)Math.Ceiling(Math.Min(goal, 4000)));
                    if (least < current)
                    {
                        solver.Store.Fit(item, rule.Type, FindGreatest(least, (int)Math.Floor(current), size =>
                        {
                            solver.Store.Fit(item, rule.Type, size);
                            return Overflow(width, height) <= 0;
                        }));
                        bool isPrimary = rule.Type == ConstraintType.PrimaryFontSize;
                        pass.Trace?.Rule(item, rule, isPrimary ? Math.Max(current, replaced) : current, solver.Get(item, rule.Type));
                        replaced = isPrimary ? 0 : replaced;
                    }

                    break;
                case ConstraintType.Height when Math.Min(goal, slot.MaxHeight) > height:
                    height = GrowHeight(Math.Min(goal, slot.MaxHeight));
                    grown = ConstraintType.Height;
                    break;
                case ConstraintType.Width when Math.Min(goal, slot.MaxWidth) > width:
                    width = GrowWidth(Math.Min(goal, slot.MaxWidth));
                    grown = ConstraintType.Width;
                    break;
            }

            overflow = Overflow(width, height);
            greatestWidth = Math.Max(greatestWidth, width);
            if (overflow <= 0 && ConstraintSolver.IsFontSize(rule.Type))
            {
                // The smaller text needs less of what an earlier rule added.
                width = grown != ConstraintType.Width ? width : Overflow(slot.Width, height) <= 0 ? slot.Width : GrowWidth(width);
                height = grown == ConstraintType.Height ? GrowHeight(height) : height;
            }
        }

        solver.Give(item, width, height);
        if (isWhole)
        {
            (item.WholePt, item.WholeSecondaryPt) = (solver.Get(item, ConstraintType.PrimaryFontSize), solver.Get(item, ConstraintType.SecondaryFontSize));
        }

        // A shape of a transition often has no text, and then no size to tell.
        if (pass.Trace is { } trace && pass.Text.HasText(item))
        {
            trace.FontFit(item, declared, solver.Get(item, ConstraintType.PrimaryFontSize), Math.Max(0, overflow));
        }

        return (width, height, Math.Max(0, overflow), greatestWidth);

        void Limit(ConstraintType type, double greatest)
        {
            greatest = Math.Max(1, Math.Floor(greatest));
            if (greatest < solver.Get(item, type) && item.Instance.Rules.Exists(rule => rule.Type == type && rule.For == ConstraintRelationship.Self))
            {
                solver.Store.Fit(item, type, greatest);
            }
        }

        double GrowHeight(double to)
        {
            return Grow(slot.Height, to, tried => Overflow(width, tried) / LayoutUnits.PointsPerMillimeter);
        }

        double GrowWidth(double to)
        {
            return Grow(slot.Width, to, tried => Overflow(tried, height) / LayoutUnits.PointsPerMillimeter, isWidth: true);
        }

        double Overflow(double width, double height)
        {
            solver.Give(item, width, height);
            return pass.Text.GetOverflow(item, width, height);
        }
    }

    // The height that text got from its own size shrinks with the containers around it, and then the text has to fit into that.
    private static double GetGreatestPt(ConstraintSolver solver, LayoutItem item)
    {
        return solver.Store.FindAssignment(item, ConstraintType.Height) is { Constraint: { ReferenceType: ConstraintType.PrimaryFontSize, ReferenceFor: ConstraintRelationship.Self } } height && height.Declarer == item
            ? item.WholePt * item.ScaleY
            : item.WholePt;
    }

    /// <summary>Finds a length that fits with little to spare, or the greatest one when none does.</summary>
    /// <param name="from">The length that does not fit.</param>
    /// <param name="to">The greatest length.</param>
    /// <param name="overflow">How much too high the text is at a length: 0 or less when it fits, and infinity when a word is broken.</param>
    /// <param name="isWidth">Whether the length is a width. What is left of the height says nothing about it then.</param>
    internal static double Grow(double from, double to, Func<double, double> overflow, bool isWidth = false)
    {
        // Text rectangles of rounded shapes get narrower with the height, so a length can be too great for a word.
        bool isBroken = double.IsPositiveInfinity(overflow(from));
        double low = from;
        double high = Math.Min(to, from <= 0 ? 1 : from * 2);
        double rest = overflow(high);
        while (rest > 0 && high < to && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            low = high;
            high = Math.Min(to, high * 2);
            rest = overflow(high);
        }

        bool found = rest <= 0;
        if (!found && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            // Where no line can be saved any more, the width goes back to the least one that is as good. A text that would take fewer lines gets all the room.
            return isWidth && !double.IsPositiveInfinity(rest) && overflow(to * UnboundedWidth) >= rest - LayoutPass.Tolerance
                ? FindUseful(rest + LayoutPass.Tolerance)
                : to;
        }

        for (int i = 0; i < GrowthSteps && !(found && IsEnough()); i++)
        {
            double middle = (low + high) / 2;
            double tried = overflow(middle);
            if (tried <= 0 || (!found && double.IsPositiveInfinity(tried)))
            {
                found |= tried <= 0;
                (high, rest) = (middle, tried);
            }
            else
            {
                low = middle;
            }
        }

        return found ? high : to;

        double FindUseful(double goal)
        {
            (double least, double most) = (from, to);
            for (int i = 0; i < GrowthSteps && most - least > most * EnoughGrowth; i++)
            {
                double middle = (least + most) / 2;
                (least, most) = overflow(middle) <= goal ? (least, middle) : (middle, most);
            }

            return most;
        }

        bool IsEnough()
        {
            double least = high * (1 - EnoughGrowth);
            return isWidth ? least <= low || overflow(least) > 0 : -rest <= high * EnoughGrowth;
        }
    }

    /// <summary>Finds the greatest whole number for which a test holds, which holds for all smaller ones; the least number when it never does.</summary>
    internal static int FindGreatest(int least, int most, Func<int, bool> test)
    {
        while (least < most)
        {
            int middle = least + ((most - least + 1) / 2);
            if (test(middle))
            {
                least = middle;
            }
            else
            {
                most = middle - 1;
            }
        }

        return least;
    }
}
