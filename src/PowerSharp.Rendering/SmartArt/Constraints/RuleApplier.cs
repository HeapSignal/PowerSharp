// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>
/// Applies rules when the content does not fit (FR-SMA-158): in document order, each toward its value and no further than needed, and then the next one.
/// </summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): font sizes are whole points; a rule with only a factor puts it in the place of the
/// factor of the constraint, and does nothing when the constraint has no reference; and a rule that ends at its value without success leaves it there for the
/// next rule. A length doubles until the text fits and is then halved back until at most 2 % of it are left.
/// </remarks>
internal static class RuleApplier
{
    private const int LengthSteps = 12;

    // The search for a factor ends when this much of it is left (Windows 16.0.20729).
    private const double FactorPrecision = 0.001;

    // In a snake a length goes to a value in equal steps, and stops at the first one that is enough (Windows 16.0.20729).
    private const int ValueSteps = 32;

    // The change of a length for a flow ends when this much room is left, in millimeters.
    private const double EnoughSlack = 0.05;

    /// <summary>Whether an item has rules for the items in it.</summary>
    internal static bool HasRulesForContent(LayoutItem item)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (IsUsable(rule) && rule.For is ConstraintRelationship.Child or ConstraintRelationship.Descendant)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes back what the rules of an item did in an earlier layout.</summary>
    internal static void Reset(LayoutPass pass, LayoutItem item)
    {
        List<Rule> rules = item.Instance.Rules;
        for (int i = 0; i < rules.Count; i++)
        {
            if (IsUsable(rules[i]) && rules[i].For is ConstraintRelationship.Child or ConstraintRelationship.Descendant)
            {
                IReadOnlyList<LayoutItem> targets = Select(pass, item, i);
                for (int j = 0; j < targets.Count; j++)
                {
                    pass.Solver.Store.Replace(targets[j], rules[i].Type, null);
                    pass.Trace?.Forget(targets[j], rules[i]);
                }
            }
        }
    }

    /// <summary>Applies the rules of a container to the items in it.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="block">What its layout gave without the rules.</param>
    /// <param name="place">Places the content.</param>
    /// <returns>The last layout.</returns>
    internal static LayoutBlock Apply<TPlacer>(LayoutPass pass, LayoutItem item, LayoutBlock block, TPlacer place)
        where TPlacer : struct, IPlacer
    {
        List<Rule> rules = item.Instance.Rules;
        for (int i = 0; i < rules.Count && !block.AllFits; i++)
        {
            Rule rule = rules[i];
            if (!IsUsable(rule) || rule.For is not (ConstraintRelationship.Child or ConstraintRelationship.Descendant))
            {
                continue;
            }

            var search = new Search<TPlacer>(pass, item, rule, Select(pass, item, i), place);
            if (search.Targets.Count == 0 || !search.HasGoals)
            {
                continue;
            }

            if (ConstraintSolver.IsFontSize(rule.Type))
            {
                block = search.FindFont(block);
            }
            else if (block.Fits)
            {
                // A length changes only as far as the content needs it. Text that does not fit is left to the rules for font sizes.
                continue;
            }
            else if (search.TryPart(1) is { } last)
            {
                block = last.Fits ? search.FindLength(last) : last;
            }
            else
            {
                break;
            }
        }

        return block;
    }

    // The items that a rule changes; they are the same in every layout.
    private static IReadOnlyList<LayoutItem> Select(LayoutPass pass, LayoutItem item, int index)
    {
        List<Rule> rules = item.Instance.Rules;
        IReadOnlyList<LayoutItem>?[] known = item.RuleTargets ??= new IReadOnlyList<LayoutItem>?[rules.Count];
        return known[index] ??= ConstraintCollector.Select(item, rules[index].For, rules[index].ForName, rules[index].PointType, pass.Solver.Count);
    }

    // Where a rule leads: its value, or its factor in the place of that of the constraint. NaN stands for a rule without an effect.
    internal static double GetGoal(ConstraintSolver solver, LayoutItem target, Rule rule)
    {
        double goal = double.IsNaN(rule.Value) ? solver.GetWithFactor(target, rule.Type, rule.Factor) : rule.Value;
        return double.IsNaN(rule.Max) ? goal : Math.Min(goal, rule.Max);
    }

    internal static bool IsUsable(Rule rule)
    {
        return !(double.IsNaN(rule.Value) && double.IsNaN(rule.Factor)) && rule.Type is not (ConstraintType.None or ConstraintType.Unknown);
    }

    // The layouts that one rule asks for. Each try takes the memory of the one before it.
    private readonly struct Search<TPlacer>
        where TPlacer : struct, IPlacer
    {
        private readonly LayoutPass _pass;
        private readonly LayoutItem _item;
        private readonly Rule _rule;
        private readonly TPlacer _place;
        private readonly List<double> _start;
        private readonly List<double> _goals;
        private readonly double _from;
        private readonly double _least;

        internal Search(LayoutPass pass, LayoutItem item, Rule rule, IReadOnlyList<LayoutItem> targets, TPlacer place)
        {
            (_pass, _item, _rule, _place, Targets) = (pass, item, rule, place, targets);
            _start = pass.Pool.Numbers(targets.Count);
            _goals = pass.Pool.Numbers(targets.Count);
            (HasGoals, _least) = (true, double.NegativeInfinity);
            for (int i = 0; i < targets.Count; i++)
            {
                double start = pass.Solver.Get(targets[i], rule.Type);
                double goal = GetGoal(pass.Solver, targets[i], rule);
                goal = double.IsPositiveInfinity(goal) ? Math.Max(start, 1) * 1024 : goal;
                (_start[i], _goals[i]) = (start, goal);
                (_from, _least) = (Math.Max(_from, start), Math.Max(_least, goal));
                HasGoals &= !double.IsNaN(goal);
            }
        }

        internal IReadOnlyList<LayoutItem> Targets { get; }

        internal bool HasGoals { get; }

        // The largest font size at which everything fits, or the smallest that the rule allows.
        internal LayoutBlock FindFont(LayoutBlock block)
        {
            int low = Math.Max(1, (int)Math.Ceiling(Math.Min(_least, 4000)));
            if (low >= _from)
            {
                return block;
            }

            PoolMark mark = _pass.Pool.Mark();
            int high = (int)Math.Floor(_from);
            for (int count = 0; TextFitter.TryGetNext(low, high, out int size); count++)
            {
                (low, high) = TrySize(size, mark, count) is { AllFits: true } ? (size, high) : (low, size - 1);
            }

            return TrySize(low, mark, -1) ?? block;
        }

        // The least part of the way to the goal that is enough.
        internal LayoutBlock FindLength(LayoutBlock whole)
        {
            if (_item.Algorithm == AlgorithmType.Snake ? double.IsFinite(_rule.Value) : _item.Algorithm == AlgorithmType.Cycle)
            {
                return FindStep(whole);
            }

            PoolMark mark = _pass.Pool.Mark();
            (double low, double high) = (0, 1);
            double least = double.IsNaN(_rule.Value) ? GetLeastPart() : 0;
            for (int i = 0; i < LengthSteps && high - low >= least; i++)
            {
                double middle = (low + high) / 2;
                if (TryPart(middle, mark, i) is not { } tried)
                {
                    break;
                }

                (low, high) = tried.Fits ? (low, middle) : (middle, high);
                if (least == 0 && tried.Fits && tried.Slack <= EnoughSlack)
                {
                    break;
                }
            }

            return TryPart(high, mark) ?? whole;
        }

        // The part of the way to a factor that changes it by no more than its precision.
        private double GetLeastPart()
        {
            double way = 0;
            for (int i = 0; i < Targets.Count; i++)
            {
                double unit = _pass.Solver.GetWithFactor(Targets[i], _rule.Type, 1);
                way = unit == 0 ? way : Math.Max(way, Math.Abs((_goals[i] - _start[i]) / unit));
            }

            return way > 0 ? FactorPrecision / way : 1;
        }

        private LayoutBlock FindStep(LayoutBlock whole)
        {
            PoolMark mark = _pass.Pool.Mark();
            (int low, int high) = (0, ValueSteps);
            for (int i = 0; high - low > 1; i++)
            {
                int middle = (low + high) / 2;
                if (TryPart((double)middle / ValueSteps, mark, i) is not { } tried)
                {
                    break;
                }

                (low, high) = tried.Fits ? (low, middle) : (middle, high);
            }

            return TryPart((double)high / ValueSteps, mark) ?? whole;
        }

        internal LayoutBlock? TryPart(double part, PoolMark? mark = null, int number = -1)
        {
            return Try(part, 0, mark, number);
        }

        private LayoutBlock? TrySize(int size, PoolMark mark, int number)
        {
            return Try(double.NaN, size, mark, number);
        }

        // Without a part it is a font size, which is the greatest that any target may have.
        private LayoutBlock? Try(double part, int size, PoolMark? mark, int number)
        {
            if (!_pass.CountRelayout())
            {
                return null;
            }

            if (mark is { } known)
            {
                _pass.Pool.Release(known);
            }

            if (number >= 0)
            {
                _pass.Searching?.Invoke(_item, number);
            }

            for (int i = 0; i < Targets.Count; i++)
            {
                double value = double.IsNaN(part) ? Math.Min(_start[i], size) : _start[i] + ((_goals[i] - _start[i]) * part);
                _pass.Solver.Store.Replace(Targets[i], _rule.Type, value);
                _pass.Trace?.Rule(Targets[i], _rule, _start[i], value);
            }

            return SharedSizeGroups.Arrange(_pass, _item, _place, 1, probe: false);
        }
    }
}
