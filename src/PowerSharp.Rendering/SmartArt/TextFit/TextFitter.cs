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

    // The search for a width between the present one and a value in millimeters halves the way this many times.
    private const int ValueSteps = 5;

    /// <summary>How many times the greatest width a text is tried with to see whether it would take fewer lines.</summary>
    private const double UnboundedWidth = 64;

    /// <summary>Applies the rules of an item with text to itself.</summary>
    /// <returns>
    /// The size of the item, how much too high the text still is in points, the width that the item had before smaller text gave a part of it back, whether a rule made it
    /// wider, and the width that the text asked for, which can be more than the constraints allow.
    /// </returns>
    internal static (double Width, double Height, double Overflow, double GreatestWidth, bool GrewWider, double AskedWidth) Fit(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        ConstraintSolver solver = pass.Solver;
        solver.Store.Fit(item, ConstraintType.PrimaryFontSize, null);
        solver.Store.Fit(item, ConstraintType.SecondaryFontSize, null);
        double declared = pass.Trace is null ? 0 : solver.Get(item, ConstraintType.PrimaryFontSize);
        double width = slot.Width;
        double startWidth = width;
        double height = slot.Height;
        double greatestWidth = width;
        double askedWidth = width;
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
        bool hasLetters = pass.Text.HasText(item);
        item.HasNoLetters = !hasLetters;
        foreach (Rule rule in item.Instance.Rules)
        {
            if (overflow <= 0)
            {
                break;
            }

            // A text without letters is fitted as a line of text, but no length grows for it (Windows 16.0.20729).
            if (!RuleApplier.IsUsable(rule) || rule.For != ConstraintRelationship.Self || (!hasLetters && !ConstraintSolver.IsFontSize(rule.Type)))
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
                case ConstraintType.Width when IsStepped(rule, slot):
                    askedWidth = Math.Max(askedWidth, Step(width, rule.Value, new Trial(pass, item, double.NaN, height)));
                    width = Math.Max(width, Math.Min(askedWidth, goal));
                    break;
                case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize when !item.KeepsTextSize:
                    double current = solver.Get(item, rule.Type);
                    int least = Math.Max(1, (int)Math.Ceiling(Math.Min(goal, 4000)));
                    if (least < current)
                    {
                        solver.Store.Fit(item, rule.Type, FindGreatest(least, (int)Math.Floor(current), new Trial(pass, item, width, height, rule.Type)));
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
                case ConstraintType.Width when FollowsOwnText(solver, item, ConstraintType.Width):
                    // The large text has all the room already, but the smaller one starts from less.
                    grown = ConstraintType.Width;
                    break;
            }

            overflow = Overflow(width, height);
            greatestWidth = Math.Max(greatestWidth, width);
            askedWidth = Math.Max(askedWidth, width);
            if (overflow <= 0 && ConstraintSolver.IsFontSize(rule.Type))
            {
                // The smaller text needs less of what an earlier rule added, and a width that comes from the size of the text starts again from the smaller one.
                startWidth = isWhole && FollowsOwnText(solver, item, ConstraintType.Width) ? Math.Min(slot.Width, solver.Get(item, ConstraintType.Width, asDeclared: true)) : slot.Width;
                width = grown != ConstraintType.Width ? width : Overflow(startWidth, height) <= 0 ? startWidth : GrowWidth(width);
                height = grown == ConstraintType.Height ? GrowHeight(height) : height;
            }
        }

        solver.Give(item, width, height);
        if (isWhole)
        {
            (item.WholePt, item.WholeSecondaryPt) = (solver.Get(item, ConstraintType.PrimaryFontSize), solver.Get(item, ConstraintType.SecondaryFontSize));
        }

        // A shape of a transition often has no text, and then no size to tell.
        if (pass.Trace is { } trace && hasLetters)
        {
            trace.FontFit(item, declared, solver.Get(item, ConstraintType.PrimaryFontSize), Math.Max(0, overflow));
        }

        return (width, height, hasLetters ? Math.Max(0, overflow) : 0, greatestWidth, width > startWidth + LayoutPass.Tolerance, askedWidth);

        void Limit(ConstraintType type, double greatest)
        {
            greatest = Math.Max(1, Math.Floor(greatest));
            if (greatest < solver.Get(item, type) && HasOwnRule(item, type))
            {
                solver.Store.Fit(item, type, greatest);
            }
        }

        double GrowHeight(double to)
        {
            return Grow(slot.Height, to, new Trial(pass, item, width, double.NaN));
        }

        double GrowWidth(double to)
        {
            return Grow(startWidth, to, new Trial(pass, item, double.NaN, height), isWidth: true);
        }

        double Overflow(double width, double height)
        {
            return new Trial(pass, item, width, height).GetOverflow();
        }
    }

    private static bool HasOwnRule(LayoutItem item, ConstraintType type)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (rule.Type == type && rule.For == ConstraintRelationship.Self)
            {
                return true;
            }
        }

        return false;
    }

    // A width that goes to a value in millimeters in a container that shrinks what is too large for it.
    private static bool IsStepped(Rule rule, LayoutSlot slot)
    {
        return slot.WidthsAreFree && double.IsFinite(rule.Value) && rule.Value > slot.Width;
    }

    /// <summary>Finds the first of 32 equal steps to a length at which the text fits, or the length itself when it never does.</summary>
    internal static double Step<TTrial>(double from, double to, TTrial trial)
        where TTrial : struct, ITrial
    {
        (double low, double high) = (0, 1);
        for (int i = 0; i < ValueSteps; i++)
        {
            double middle = (low + high) / 2;
            (low, high) = trial.GetOverflow(from + ((to - from) * middle)) <= 0 ? (low, middle) : (middle, high);
        }

        return from + ((to - from) * high);
    }

    // The height that text got from its own size shrinks with the containers around it, and then the text has to fit into that.
    private static double GetGreatestPt(ConstraintSolver solver, LayoutItem item)
    {
        return FollowsOwnText(solver, item, ConstraintType.Height) ? item.WholePt * item.ScaleY : item.WholePt;
    }

    private static bool FollowsOwnText(ConstraintSolver solver, LayoutItem item, ConstraintType type)
    {
        return solver.Store.FindAssignment(item, type) is { Constraint: { ReferenceType: ConstraintType.PrimaryFontSize, ReferenceFor: ConstraintRelationship.Self } } size && size.Declarer == item;
    }

    /// <summary>Finds a length that fits with little to spare, or the greatest one when none does.</summary>
    /// <param name="from">The length that does not fit.</param>
    /// <param name="to">The greatest length.</param>
    /// <param name="trial">Tells how much too high the text is at a length: 0 or less when it fits, and infinity when a word is broken.</param>
    /// <param name="isWidth">Whether the length is a width. What is left of the height says nothing about it then.</param>
    internal static double Grow<TTrial>(double from, double to, TTrial trial, bool isWidth = false)
        where TTrial : struct, ITrial
    {
        // Text rectangles of rounded shapes get narrower with the height, so a length can be too great for a word.
        bool isBroken = double.IsPositiveInfinity(trial.GetOverflow(from));
        double low = from;
        double high = Math.Min(to, from <= 0 ? 1 : from * 2);
        double rest = trial.GetOverflow(high);
        while (rest > 0 && high < to && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            low = high;
            high = Math.Min(to, high * 2);
            rest = trial.GetOverflow(high);
        }

        bool found = rest <= 0;
        if (!found && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            // Where no line can be saved any more, the width goes back to the least one that is as good. A text that would take fewer lines gets all the room.
            return isWidth && !double.IsPositiveInfinity(rest) && trial.GetOverflow(to * UnboundedWidth) >= rest - LayoutPass.Tolerance
                ? FindUseful(rest + LayoutPass.Tolerance)
                : to;
        }

        for (int i = 0; i < GrowthSteps && !(found && IsEnough()); i++)
        {
            double middle = (low + high) / 2;
            double tried = trial.GetOverflow(middle);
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
                (least, most) = trial.GetOverflow(middle) <= goal ? (least, middle) : (middle, most);
            }

            return most;
        }

        bool IsEnough()
        {
            double least = high * (1 - EnoughGrowth);
            return isWidth ? least <= low || trial.GetOverflow(least) > 0 : -rest <= high * EnoughGrowth;
        }
    }

    /// <summary>Finds the greatest whole number for which a test holds, which holds for all smaller ones; the least number when it never does.</summary>
    internal static int FindGreatest<TTrial>(int least, int most, TTrial trial)
        where TTrial : struct, ITrial
    {
        while (TryGetNext(least, most, out int middle))
        {
            (least, most) = trial.GetOverflow(middle) <= 0 ? (middle, most) : (least, middle - 1);
        }

        return least;
    }

    /// <summary>Gets the number to test next in the search for the greatest one; there is none when only the least is left.</summary>
    internal static bool TryGetNext(int least, int most, out int middle)
    {
        middle = least + ((most - least + 1) / 2);
        return least < most;
    }

    /// <summary>A text in a box of which one thing is tried: the length that is not a number, or the size of a font.</summary>
    private readonly struct Trial(LayoutPass pass, LayoutItem item, double width, double height, ConstraintType font = ConstraintType.None) : ITrial
    {
        public double GetOverflow(double value)
        {
            if (font == ConstraintType.None)
            {
                return new Trial(pass, item, double.IsNaN(width) ? value : width, double.IsNaN(height) ? value : height).GetOverflow() / LayoutUnits.PointsPerMillimeter;
            }

            pass.Solver.Store.Fit(item, font, value);
            return GetOverflow();
        }

        internal double GetOverflow()
        {
            pass.Solver.Give(item, width, height);
            return pass.Text.GetOverflow(item, width, height);
        }
    }
}

/// <summary>What a search in <see cref="TextFitter"/> tries; a struct, so that a search makes no object for it (NFR-SMA-007).</summary>
internal interface ITrial
{
    /// <summary>Gets how much too large the text is with a value: 0 or less when it fits, and infinity when a word is broken.</summary>
    double GetOverflow(double value);
}
