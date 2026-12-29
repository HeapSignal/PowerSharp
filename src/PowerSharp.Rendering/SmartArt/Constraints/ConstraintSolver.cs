// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>Computes the values that constraints give the items (FR-SMA-153 to FR-SMA-156 and FR-SMA-159), each when it is needed first.</summary>
/// <remarks>Lengths are in millimeters and font sizes and margins in points; a reference between the two copies the number, as in PowerPoint.</remarks>
internal sealed class ConstraintSolver
{
    /// <summary>The size of an item that no constraint gives one.</summary>
    internal const double DefaultSize = 100;

    private const double DefaultPrimaryFontSize = 36;
    private const double SecondaryFontFactor = 0.78;
    private const double DefaultMarginFactor = 0.56;
    private const double DefaultPyramidRatio = 0.33;
    private const double DefaultBeginPadding = 0.22;
    private const double DefaultEndPadding = 0.25;

    // Deeper chains of references count as cycles, so that a hostile definition cannot use up the stack.
    private const int MaxChain = 200;

    private readonly HashSet<(int Item, ConstraintType Type)> _open = [];
    private readonly Dictionary<ConstraintBinding, LayoutItem?> _references = new(ReferenceEqualityComparer.Instance);
    private readonly List<ConstraintBinding> _groups = [];
    private readonly Dictionary<(int Item, ConstraintType Type), LayoutItem> _leaders = [];
    private readonly long _limit;
    private long _evaluations;

    /// <summary>Creates a solver for a presentation tree.</summary>
    /// <param name="root">The root.</param>
    /// <param name="maxEvaluations">How many constraints it evaluates at most (<c>SmartArtMaxConstraintEvaluations</c>).</param>
    internal ConstraintSolver(LayoutItem root, int maxEvaluations)
    {
        _limit = maxEvaluations;
        var fonts = new List<ConstraintBinding>();
        foreach (ConstraintBinding binding in ConstraintCollector.Collect(root, Count))
        {
            foreach (LayoutItem target in binding.Targets)
            {
                Store.Add(target, binding);
            }

            if (binding.Constraint.Operator == BoolOperator.Equal && binding.Targets.Count > 0 && IsFontSize(binding.Constraint.Type))
            {
                fonts.Add(binding);
            }
            else if (binding.Constraint.Operator == BoolOperator.Equal && binding.Targets.Count > 1)
            {
                _groups.Add(binding);
                if (binding.Constraint is { Type: ConstraintType.Width or ConstraintType.Height, Value: 0, ReferenceType: ConstraintType.None })
                {
                    foreach (LayoutItem target in binding.Targets)
                    {
                        _leaders[(target.Index, binding.Constraint.Type)] = binding.Targets[0];
                    }
                }
            }
        }

        AddFontGroups(fonts);
    }

    /// <summary>Gets the values.</summary>
    internal ValueStore Store { get; } = new();

    /// <summary>Gets the constraints with <c>op="equ"</c> that apply to several items.</summary>
    internal IReadOnlyList<ConstraintBinding> Groups => _groups;

    /// <summary>Gets a value indicating whether the limit is reached; every value is 0 then.</summary>
    internal bool IsExhausted => _evaluations > _limit;

    /// <summary>Gets a value indicating whether values depended on each other in a circle.</summary>
    internal bool HadCycle { get; private set; }

    /// <summary>Gets or sets the distance between the ends of a connector while its paddings are computed.</summary>
    internal (LayoutItem Item, double Distance)? Connection { get; set; }

    /// <summary>Gets or sets the circle that a cycle put its children on, while their connectors are computed.</summary>
    internal (LayoutItem Item, double Diameter)? Ring
    {
        get;
        set
        {
            field = value;
            Store.Forget();
        }
    }

    /// <summary>Gets the first member of the group (<c>op="equ"</c>) whose width or height an item shares, or the item itself.</summary>
    internal LayoutItem GetLeader(LayoutItem item, ConstraintType type)
    {
        return _leaders.GetValueOrDefault((item.Index, type), item);
    }

    /// <summary>Counts a step of work.</summary>
    /// <returns>Whether the limit allows more.</returns>
    internal bool Count()
    {
        return ++_evaluations <= _limit;
    }

    /// <summary>Whether a constraint, a rule or the parent sets a value.</summary>
    internal bool IsSet(LayoutItem item, ConstraintType type)
    {
        return Store.TryGetReplaced(item, type, out _) || Store.FindAssignment(item, type) is not null;
    }

    /// <summary>Gives an item its size while it is laid out, or takes it away with NaN.</summary>
    internal void Give(LayoutItem item, double width, double height)
    {
        item.GivenWidth = width;
        item.GivenHeight = height;
        Store.Forget();
    }

    /// <summary>Gets a value.</summary>
    /// <param name="item">The item.</param>
    /// <param name="type">The value.</param>
    /// <param name="asDeclared">
    /// Whether the size is what the constraints say, not what the parent gave. A constraint sees the size of its own item, which it is laid out in, but not how
    /// that item in turn scaled the ones in it.
    /// </param>
    internal double Get(LayoutItem item, ConstraintType type, bool asDeclared = false)
    {
        if (!asDeclared && type == ConstraintType.Width && !double.IsNaN(item.GivenWidth))
        {
            return item.GivenWidth;
        }

        if (!asDeclared && type == ConstraintType.Height && !double.IsNaN(item.GivenHeight))
        {
            return item.GivenHeight;
        }

        if (Store.TryGetKnown(item, type, out double known))
        {
            return known;
        }

        if (!Count())
        {
            return 0;
        }

        if (_open.Count >= MaxChain || !_open.Add((item.Index, type)))
        {
            HadCycle = true;
            return GetDefault(item, type, inCycle: true);
        }

        double value;
        try
        {
            value = Compute(item, type);
        }
        finally
        {
            _ = _open.Remove((item.Index, type));
        }

        Store.Remember(item, type, value);
        return value;
    }

    /// <summary>Gets the value that a constraint would give with another factor, or NaN when it refers to nothing.</summary>
    internal double GetWithFactor(LayoutItem item, ConstraintType type, double factor)
    {
        return Store.FindAssignment(item, type) is { Constraint.ReferenceType: not (ConstraintType.None or ConstraintType.Unknown) } assignment && FindReference(assignment) is { } reference
            ? LayoutUnits.Bound(factor * Get(reference, assignment.Constraint.ReferenceType, asDeclared: reference != assignment.Declarer))
            : double.NaN;
    }

    /// <summary>Gets the greatest value that the constraints of an item allow with <c>op="lte"</c>, or infinity.</summary>
    internal double GetGreatest(LayoutItem item, ConstraintType type)
    {
        double greatest = double.PositiveInfinity;
        foreach (ConstraintBinding bound in Store.GetBounds(item, type))
        {
            greatest = bound.Constraint.Operator == BoolOperator.LessThanOrEqual ? Math.Min(greatest, Evaluate(bound, item)) : greatest;
        }

        return greatest;
    }

    // A group of font sizes that refers to a member of another group is one group with it: the text that needs the smallest size decides for all.
    private void AddFontGroups(List<ConstraintBinding> bindings)
    {
        var groups = new List<ConstraintBinding>();
        foreach (ConstraintBinding binding in bindings.OrderBy(static binding => binding.Constraint.ReferenceType == ConstraintType.None ? 0 : 1))
        {
            Constraint constraint = binding.Constraint;
            int found = constraint.ReferenceType == constraint.Type && constraint.ReferenceFor != ConstraintRelationship.Self && FindReference(binding) is { } reference
                ? groups.FindIndex(group => group.Declarer == binding.Declarer && group.Constraint.Type == constraint.Type && group.Targets.Contains(reference))
                : -1;
            if (found < 0)
            {
                groups.Add(binding);
            }
            else
            {
                groups[found] = groups[found] with { Targets = [.. groups[found].Targets.Union(binding.Targets)] };
            }
        }

        _groups.AddRange(groups.Where(static group => group.Targets.Count > 1));
    }

    private double Compute(LayoutItem item, ConstraintType type)
    {
        double value = Store.TryGetReplaced(item, type, out double replaced) ? replaced
            : Store.FindAssignment(item, type) is { } assignment ? Evaluate(assignment, item)
            : GetDefault(item, type, inCycle: false);
        foreach (ConstraintBinding bound in Store.GetBounds(item, type))
        {
            double limit = Evaluate(bound, item);
            value = bound.Constraint.Operator == BoolOperator.LessThanOrEqual ? Math.Min(value, limit) : Math.Max(value, limit);
        }

        if (Store.TryGetShared(item, type, out double shared))
        {
            value = IsFontSize(type) ? Math.Min(value, shared) : Math.Max(value, shared);
        }

        if (Store.TryGetFitted(item, type, out double fitted))
        {
            value = Math.Min(value, fitted);
        }

        return IsFontSize(type) ? Math.Clamp(Math.Round(LayoutUnits.Bound(value), MidpointRounding.AwayFromZero), 1, 4000) : LayoutUnits.Bound(value);
    }

    private double Evaluate(ConstraintBinding binding, LayoutItem target)
    {
        Constraint constraint = binding.Constraint;
        return constraint.ReferenceType == ConstraintType.None ? LayoutUnits.Bound(constraint.Value)
            : constraint.ReferenceType != ConstraintType.Unknown && FindReference(binding) is { } reference && (reference != target || constraint.ReferenceType != constraint.Type)
                ? LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * Get(reference, constraint.ReferenceType, asDeclared: reference != binding.Declarer))
            : LayoutUnits.Bound(constraint.Value);
    }

    // The first match counts, as in PowerPoint.
    private LayoutItem? FindReference(ConstraintBinding binding)
    {
        if (binding.Constraint.ReferenceFor == ConstraintRelationship.Self)
        {
            return binding.Declarer;
        }

        if (!_references.TryGetValue(binding, out LayoutItem? found))
        {
            Constraint constraint = binding.Constraint;
            IReadOnlyList<LayoutItem> items = ConstraintCollector.Select(binding.Declarer, constraint.ReferenceFor, constraint.ReferenceForName, constraint.ReferencePointType, Count);
            _references.Add(binding, found = items.Count > 0 ? items[0] : null);
        }

        return found;
    }

    internal static bool IsFontSize(ConstraintType type)
    {
        return type is ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize;
    }

    private double GetDefault(LayoutItem item, ConstraintType type, bool inCycle)
    {
        switch (type)
        {
            case ConstraintType.PrimaryFontSize:
                return DefaultPrimaryFontSize;
            case ConstraintType.PyramidAccentRatio:
                return DefaultPyramidRatio;
            case ConstraintType.ConnectorDistance:
                return Connection is { } connection && connection.Item == item ? connection.Distance : 0;
            case ConstraintType.Diameter when Ring is { } ring && ring.Item == item:
                return ring.Diameter;
        }

        // The other defaults come from another value of the item, which a cycle can run through.
        if (inCycle)
        {
            return type is ConstraintType.Width or ConstraintType.Height ? DefaultSize : 0;
        }

        return type switch
        {
            ConstraintType.SecondaryFontSize => Get(item, ConstraintType.PrimaryFontSize) * SecondaryFontFactor,
            ConstraintType.LeftMargin or ConstraintType.TopMargin or ConstraintType.RightMargin or ConstraintType.BottomMargin
                => Get(item, ConstraintType.PrimaryFontSize) * DefaultMarginFactor,
            ConstraintType.Height when item is { Algorithm: AlgorithmType.Connector, Parent: { Algorithm: AlgorithmType.Composite } container } => Get(container, type),
            ConstraintType.Width or ConstraintType.Height => item.Algorithm is AlgorithmType.Space or AlgorithmType.Connector ? 0
                : item.Parent is { Algorithm: AlgorithmType.Composite or AlgorithmType.Unknown } parent ? Get(parent, type) : DefaultSize,
            ConstraintType.Right => Get(item, ConstraintType.Left) + Get(item, ConstraintType.Width),
            ConstraintType.Bottom => Get(item, ConstraintType.Top) + Get(item, ConstraintType.Height),
            ConstraintType.CenterX => Get(item, ConstraintType.Left) + (Get(item, ConstraintType.Width) / 2),
            ConstraintType.CenterY => Get(item, ConstraintType.Top) + (Get(item, ConstraintType.Height) / 2),
            ConstraintType.BeginPadding => Get(item, ConstraintType.ConnectorDistance) * DefaultBeginPadding,
            ConstraintType.EndPadding => Get(item, ConstraintType.ConnectorDistance) * DefaultEndPadding,
            _ => 0,
        };
    }
}
