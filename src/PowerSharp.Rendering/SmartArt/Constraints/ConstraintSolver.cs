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

    /// <summary>The primary font size without a constraint, in points.</summary>
    internal const double DefaultPrimaryFontSize = 36;

    private const double SecondaryFontFactor = 0.78;
    private const double DefaultMarginFactor = 0.56;
    private const double DefaultPyramidRatio = 0.33;
    private const double DefaultBeginPadding = 0.22;
    private const double DefaultEndPadding = 0.25;

    // Deeper chains of references count as cycles, so that a hostile definition cannot use up the stack.
    private const int MaxChain = 200;

    private readonly Dictionary<ConstraintBinding, LayoutItem?> _references = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ConstraintBinding, (ConstraintBinding Binding, int Depth)> _declared = new(ReferenceEqualityComparer.Instance);
    private readonly List<ConstraintBinding> _groups = [];
    private readonly List<ConstraintBinding> _followers = [];
    private readonly List<ConstraintBinding> _growers = [];
    private readonly Dictionary<(int Item, ConstraintType Type), LayoutItem> _leaders = [];
    private Dictionary<LayoutItem, List<ConstraintBinding>>? _groupsOf;
    private Dictionary<LayoutItem, List<ConstraintBinding>>? _followersOf;
    private Dictionary<LayoutItem, List<ConstraintBinding>>? _growersOf;
    private readonly long _limit;

    // Nobody adds to it.
    private readonly List<ConstraintBinding> _none = [];
    private long _evaluations;
    private int _open;

    // The outermost open value whose bound was left out, so that what lies between it and here is not the final value.
    private int _provisional = int.MaxValue;

    /// <summary>Creates a solver for a presentation tree.</summary>
    /// <param name="root">The root.</param>
    /// <param name="maxEvaluations">How many constraints it evaluates at most (<c>SmartArtMaxConstraintEvaluations</c>).</param>
    internal ConstraintSolver(LayoutItem root, int maxEvaluations)
    {
        _limit = maxEvaluations;
        var fonts = new List<ConstraintBinding>();
        var latest = new Dictionary<(LayoutItem Declarer, ConstraintRelationship For, string Name, ElementTypeFilter Filter, ConstraintType Type), ConstraintBinding>();
        foreach (ConstraintBinding binding in ConstraintCollector.Collect(root, Count))
        {
            Constraint constraint = binding.Constraint;
            if (latest.TryGetValue((binding.Declarer, constraint.ReferenceFor, constraint.ReferenceForName ?? string.Empty, constraint.ReferencePointType, constraint.ReferenceType), out ConstraintBinding? declared))
            {
                int depth = _declared.TryGetValue(declared, out (ConstraintBinding Binding, int Depth) next) ? next.Depth + 1 : 1;
                if (depth <= MaxChain)
                {
                    _declared.Add(binding, (declared, depth));
                }
            }

            if (constraint.Operator is not (BoolOperator.GreaterThanOrEqual or BoolOperator.LessThanOrEqual))
            {
                latest[(binding.Declarer, constraint.For, constraint.ForName ?? string.Empty, constraint.PointType, constraint.Type)] = binding;
            }

            foreach (LayoutItem target in binding.Targets)
            {
                Store.Add(target, binding);
            }

            if (constraint is { Operator: BoolOperator.Equal, ReferenceFor: not ConstraintRelationship.Self } && IsLength(constraint.Type) && IsLength(constraint.ReferenceType) && binding.Targets.Count > 0)
            {
                _followers.Add(binding);
            }

            if (constraint is { Operator: BoolOperator.GreaterThanOrEqual, ReferenceFor: not ConstraintRelationship.Self } && IsLength(constraint.Type) && constraint.ReferenceType == constraint.Type && binding.Targets.Count > 0)
            {
                _growers.Add(binding);
            }

            if (binding.Constraint.Operator == BoolOperator.Equal && IsFontSize(binding.Constraint.Type))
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
    internal List<ConstraintBinding> Groups => _groups;

    /// <summary>Gets the constraints with <c>op="equ"</c> for several items that an item declares, in their order.</summary>
    internal List<ConstraintBinding> GetGroups(LayoutItem declarer)
    {
        return Find(_groupsOf ??= Index(_groups), declarer);
    }

    /// <summary>Gets the constraints with <c>op="equ"</c> of an item that set a height or width from the one of another item, which they follow when that item is drawn smaller.</summary>
    internal List<ConstraintBinding> GetFollowers(LayoutItem declarer)
    {
        return Find(_followersOf ??= Index(_followers), declarer);
    }

    /// <summary>Gets the constraints with <c>op="gte"</c> of an item that bound a height or width by the one of another item, which grows with the text of that item.</summary>
    internal List<ConstraintBinding> GetGrowers(LayoutItem declarer)
    {
        return Find(_growersOf ??= Index(_growers), declarer);
    }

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

    /// <summary>Whether <c>op="equ"</c> without a reference makes a width or height the same for several items.</summary>
    internal bool IsShared(LayoutItem item, ConstraintType type)
    {
        return _leaders.ContainsKey((item.Index, type));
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
        return Store.TryGetReplaced(item, type, out _) || (Store.FindAssignment(item, type) is { } assignment && !IsOpen(assignment.Constraint));
    }

    /// <summary>Whether a value comes from a length of a container: it refers to that length, or to the same length of an item that gets it from there.</summary>
    internal bool ComesFrom(LayoutItem item, ConstraintType type, LayoutItem container, ConstraintType length)
    {
        for (int i = 0; i <= container.Children.Count; i++)
        {
            if (Store.FindAssignment(item, type) is not { } assignment || assignment.Constraint.ReferenceType != length || FindReference(assignment) is not { } reference)
            {
                return false;
            }

            if (reference == container)
            {
                return true;
            }

            (item, type) = (reference, length);
        }

        return false;
    }

    /// <summary>Whether the width and the height of an item are equal by a constraint with <c>op="equ"</c>, or both by one to the same length of another item.</summary>
    internal bool IsSquare(LayoutItem item)
    {
        return IsEqual(ConstraintType.Width, ConstraintType.Height) || IsEqual(ConstraintType.Height, ConstraintType.Width) || HasOneReference();

        bool HasOneReference()
        {
            return Store.FindAssignment(item, ConstraintType.Width) is { Constraint: { Operator: BoolOperator.Equal, ReferenceType: ConstraintType.Width or ConstraintType.Height } width } first
                && Store.FindAssignment(item, ConstraintType.Height) is { Constraint: { Operator: BoolOperator.Equal } height } second
                && width.ReferenceType == height.ReferenceType && width.Factor == height.Factor && FindReference(first) is { } reference && reference == FindReference(second);
        }

        bool IsEqual(ConstraintType type, ConstraintType other)
        {
            return Store.FindAssignment(item, type) is { Constraint: { Operator: BoolOperator.Equal, Factor: 1 } constraint } assignment && constraint.ReferenceType == other && FindReference(assignment) == item;
        }
    }

    /// <summary>Whether an item has a length of its own: one that comes from a container without a length is none (Windows 16.0.20729).</summary>
    internal bool HasOwn(LayoutItem item, ConstraintType type)
    {
        return IsSet(item, type) && Get(item, type) > 0;
    }

    /// <summary>Whether a length of a child of a line is equal (<c>op="equ"</c>) to another kind of length of a child of the same line, whose scale it gets then (Windows 16.0.20729).</summary>
    internal bool FollowsSibling(LayoutItem item, ConstraintType type, ConstraintType other)
    {
        return Store.FindAssignment(item, type) is { Constraint.Operator: BoolOperator.Equal } assignment && assignment.Constraint.ReferenceType == other
            && FindReference(assignment) is { } reference && reference.Parent == item.Parent;
    }

    /// <summary>Gets a length that an item above a box sets for a child of it from the size of the box, or null when it has no effect.</summary>
    /// <remarks>
    /// With <c>op="equ"</c> it holds once the containers around the box shrank, for the size that the box got; before that it has no effect (Windows 16.0.20729).
    /// </remarks>
    internal double? GetAfterShrinking(LayoutItem item, ConstraintType type)
    {
        if (item.Parent is not { } box || (box.ScaleX == 1 && box.ScaleY == 1) || double.IsNaN(box.Flowed.Width) || double.IsNaN(box.Flowed.Height)
            || Store.FindAssignment(item, type) is not { Constraint: { Operator: BoolOperator.Equal, ReferenceType: ConstraintType.Width or ConstraintType.Height } constraint } assignment
            || FindReference(assignment)?.Name != box.Name)
        {
            return null;
        }

        return LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * (constraint.ReferenceType == ConstraintType.Width ? box.Flowed.Width : box.Flowed.Height));
    }

    /// <summary>Whether a length of a child of a <c>composite</c> comes from an item above that container, so that it has no effect there (Windows 16.0.20729).</summary>
    /// <remarks>
    /// It has one when the child has a constraint of its own for the length, or when <c>op="equ"</c> refers to the width or height of the item that declares it and the container has
    /// no such length of its own.
    /// </remarks>
    internal bool IsFromAfar(LayoutItem item, ConstraintType type)
    {
        return !Store.TryGetReplaced(item, type, out _) && !Store.HasOwn(item, type) && Store.FindAssignment(item, type) is { Constraint: var constraint, Declarer: var declarer } && declarer != item && declarer != item.Parent
            && (constraint is not { Operator: BoolOperator.Equal, ReferenceFor: ConstraintRelationship.Self, ReferenceType: ConstraintType.Width or ConstraintType.Height } || (IsLength(type) && item.Parent is { } box && IsSet(box, type)));
    }

    // A length that follows a font size keeps to it: a bound that refers to an item further down or to a value of the definition does not hold for it, one that refers
    // to another length of the item itself does (Windows 16.0.20729, Vertical Box List, Accent Process and Continuous Arrow Process).
    private static bool IsLeftOut(ConstraintBinding bound, ConstraintBinding? assignment)
    {
        return assignment is not null && !IsFontSize(bound.Constraint.Type) && IsFontSize(assignment.Constraint.ReferenceType)
            && (bound.Constraint.ReferenceFor == ConstraintRelationship.Descendant || bound.Constraint.ReferenceType is >= ConstraintType.UserA and <= ConstraintType.UserZ);
    }

    // val="INF" gives an item all the room there is, so its size is that of its content (Windows 16.0.20729, Vertical Box List).
    private static bool IsOpen(Constraint constraint)
    {
        return constraint.ReferenceType == ConstraintType.None && IsLength(constraint.Type) && double.IsPositiveInfinity(constraint.Value);
    }

    /// <summary>Gives an item its size while it is laid out, or takes it away with NaN.</summary>
    internal void Give(LayoutItem item, double width, double height)
    {
        if (item.GivenWidth.Equals(width) && item.GivenHeight.Equals(height))
        {
            return;
        }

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

        if (Store.GetBeforeBounds(item, type) is var before && !double.IsNaN(before) && Store.TryGetOpen(item, type, out int opened))
        {
            // The bound of a length may depend on the length itself: it sees the length without the bound (Windows 16.0.20729, Sub-Step Process).
            _provisional = Math.Min(_provisional, opened);
            return before;
        }

        if (_open >= MaxChain || !Store.TryOpen(item, type, _open))
        {
            HadCycle = true;
            return GetDefault(item, type, inCycle: true);
        }

        double value;
        _open++;
        try
        {
            value = Compute(item, type);
        }
        finally
        {
            _open--;
            Store.Close(item, type);
        }

        if (_provisional >= _open)
        {
            _provisional = int.MaxValue;
            Store.Remember(item, type, value);
        }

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
            greatest = bound.Constraint.Operator == BoolOperator.LessThanOrEqual && HasReference(bound) && !RefersToNoLetters(bound) && (!IsLength(type) || IsLength(bound.Constraint.ReferenceType)) ? Math.Min(greatest, Evaluate(bound, item)) : greatest;
        }

        return greatest;
    }

    // The size of a text without letters bounds no other text (Windows 16.0.20729).
    private bool RefersToNoLetters(ConstraintBinding bound)
    {
        return IsFontSize(bound.Constraint.Type) && IsFontSize(bound.Constraint.ReferenceType) && FindReference(bound) is { HasNoLetters: true };
    }

    // A group of font sizes that refers to a member of another group is one group with it: the text that needs the smallest size decides for all.
    private void AddFontGroups(List<ConstraintBinding> bindings)
    {
        var groups = new List<ConstraintBinding>();
        foreach (ConstraintBinding binding in bindings.OrderBy(static binding => binding.Constraint.ReferenceType == ConstraintType.None ? 0 : 1))
        {
            Constraint constraint = binding.Constraint;
            bool refers = constraint.ReferenceType == constraint.Type && constraint.ReferenceFor != ConstraintRelationship.Self;
            LayoutItem? reference = refers ? FindReference(binding) : null;
            int found = !refers ? -1
                : reference is not null ? groups.FindIndex(group => group.Declarer == binding.Declarer && group.Constraint.Type == constraint.Type && group.Targets.Contains(reference))
                // No item has the name, so the group is that of the constraint before this one that names it.
                : _declared.TryGetValue(binding, out (ConstraintBinding Binding, int Depth) declared) ? groups.FindIndex(group => ReferenceEquals(group.Constraint, declared.Binding.Constraint) && group.Declarer == binding.Declarer)
                : -1;
            if (found < 0)
            {
                // The text that the others refer to shares the size too: it gets smaller with the smallest of them (Windows 16.0.20729, Nested Target and Interconnected Block Process).
                // One that got its size from a list nearer to it keeps that size (Windows 16.0.20729).
                groups.Add(reference is null || constraint.Factor != 1 || binding.Targets.Contains(reference) || (Store.FindAssignment(reference, constraint.Type) is { } nearer && nearer.Declarer != binding.Declarer) ? binding : binding with { Targets = [reference, .. binding.Targets] });
            }
            else
            {
                ConstraintBinding group = groups[found];
                double part = (reference is null ? 1 : group.GetPart(reference)) * constraint.Factor;
                groups[found] = group with
                {
                    Targets = [.. group.Targets.Union(binding.Targets)],
                    Parts = part is 1 or not > 0 ? group.Parts : AddParts(group, binding.Targets.Except(group.Targets), part),
                };
            }
        }

        _groups.AddRange(groups.Where(static group => group.Targets.Count > 1));
    }

    private static Dictionary<LayoutItem, double> AddParts(ConstraintBinding group, IEnumerable<LayoutItem> targets, double part)
    {
        var parts = new Dictionary<LayoutItem, double>(group.Parts ?? new Dictionary<LayoutItem, double>());
        foreach (LayoutItem target in targets)
        {
            parts[target] = part;
        }

        return parts;
    }

    // A bound does not hold for an item in a line that is in a line, unless the item has it in its own list and no other list gives it the length (Windows 16.0.20729).
    private static bool IsNested(LayoutItem item)
    {
        return item.Parent is { Algorithm: AlgorithmType.Linear, Parent.Algorithm: AlgorithmType.Linear };
    }

    private double Compute(LayoutItem item, ConstraintType type)
    {
        ConstraintBinding? assignment = Store.FindAssignment(item, type);
        double value = Store.TryGetReplaced(item, type, out double replaced) ? replaced
            // A length that has no effect is not there for a reference to it either (Windows 16.0.20729).
            : assignment is not null && IsLength(type) && item.Parent is { Algorithm: AlgorithmType.Composite } && IsFromAfar(item, type) ? GetAfterShrinking(item, type) ?? GetDefault(item, type, inCycle: false)
            : assignment is not null && !IsOpen(assignment.Constraint) ? Evaluate(assignment, item)
            : GetDefault(item, type, inCycle: false);
        if (IsLength(type) && IsFlow(item.Parent))
        {
            Store.SetBeforeBounds(item, type, value);
        }

        value = Bound(item, type, value, assignment);

        if (IsLength(type) && item.Parent is { Algorithm: AlgorithmType.Composite } container)
        {
            value = Math.Min(value, GetGreatestTogether(item, container, type, assignment));
        }

        if (Store.TryGetShared(item, type, out double shared))
        {
            value = IsFontSize(type) ? Math.Min(value, shared) : Math.Max(value, shared);
        }

        if (Store.TryGetFitted(item, type, out double fitted))
        {
            value = IsFontSize(type) ? Math.Min(value, fitted) : fitted;
        }

        return IsFontSize(type) ? Math.Clamp(Math.Round(LayoutUnits.Bound(value), MidpointRounding.AwayFromZero), 1, 4000) : LayoutUnits.Bound(value);
    }

    // A grid keeps the rules of a line for the bounds of its items (Windows 16.0.20729).
    private static bool IsFlow(LayoutItem? item)
    {
        return item is { Algorithm: AlgorithmType.Linear or AlgorithmType.Snake };
    }

    // In a line a bound that refers to one of its items, the bounded one included, has no effect: only one that refers to the line or an item around it counts (Windows 16.0.20729,
    // Sub-Step Process, whose circles may not be wider than they are high).
    private bool IsInsideOfLine(ConstraintBinding bound, LayoutItem item)
    {
        if (bound.Declarer == item || item.Parent is not { } line || !IsFlow(line) || bound.Constraint is not { Type: ConstraintType.Width or ConstraintType.Height, ReferenceType: ConstraintType.Width or ConstraintType.Height }
            || FindReference(bound) is not { } reference)
        {
            return false;
        }

        for (LayoutItem? around = reference.Parent; around is not null; around = around.Parent)
        {
            if (around == line)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies the constraints with <c>lte</c> and <c>gte</c> to a value.</summary>
    internal double Bound(LayoutItem item, ConstraintType type, double value, ConstraintBinding? assignment = null)
    {
        foreach (ConstraintBinding bound in Store.GetBounds(item, type))
        {
            bool isRatio = IsRatio(bound, item) && IsInRatio(item);
            if (isRatio && (bound.Constraint.Operator == BoolOperator.GreaterThanOrEqual || !IsFirstRatio(bound, item)))
            {
                continue;
            }

            // PowerPoint leaves out a bound that refers to a name that no item has, and a bound of a width or height that refers to another kind of value, like a user variable or
            // a margin (Windows 16.0.20729).
            if (!isRatio && ((IsLength(type) && ((IsNested(item) && (bound.Declarer != item || (assignment is not null && assignment.Declarer != item))) || !IsLength(bound.Constraint.ReferenceType))) || !HasReference(bound) || IsLeftOut(bound, assignment) || IsInsideOfLine(bound, item) || IsAnswered(bound, item) || IsLeftOutInGrid(bound, item) || IsMutual(bound)))
            {
                continue;
            }

            if (RefersToNoLetters(bound))
            {
                continue;
            }

            double limit = Evaluate(bound, item);
            value = bound.Constraint.Operator == BoolOperator.LessThanOrEqual ? Math.Min(value, limit) : Math.Max(value, limit);
        }

        return type is ConstraintType.Width or ConstraintType.Height ? Math.Min(value, GetGreatestForOther(item, type == ConstraintType.Width ? ConstraintType.Height : ConstraintType.Width)) : value;
    }

    // An item that says that its width is at least a part of its height does not get wider: its height gets smaller until that is true, and the other way round
    // (Windows 16.0.20729, Circular Picture Callout).
    private double GetGreatestForOther(LayoutItem item, ConstraintType other)
    {
        double greatest = double.PositiveInfinity;
        foreach (ConstraintBinding bound in Store.GetBounds(item, other))
        {
            if (IsLeadingRatio(bound, item))
            {
                greatest = Math.Min(greatest, GetBeforeBounds(item, other) / bound.Constraint.Factor);
            }
        }

        return greatest;
    }

    /// <summary>Gets the size that an item of a line has after the line got smaller, or the root in its frame, when the item says that one of its lengths is at least a part of the other.</summary>
    internal (double Width, double Height) GetDrawnSize(LayoutItem item, double width, double height)
    {
        if (!IsInRatio(item))
        {
            return (width, height);
        }

        // Now all of the bounds count, one after the other.
        foreach (Constraint constraint in item.Instance.Constraints)
        {
            foreach (ConstraintBinding bound in Store.GetBounds(item, constraint.Type))
            {
                if (bound.Constraint == constraint && IsRatio(bound, item))
                {
                    bool isLower = constraint.Operator == BoolOperator.GreaterThanOrEqual;
                    (width, height) = (constraint.Type == ConstraintType.Width) == isLower
                        ? (width, Math.Min(height, isLower ? width / constraint.Factor : width * constraint.Factor))
                        : (Math.Min(width, isLower ? height / constraint.Factor : height * constraint.Factor), height);
                }
            }
        }

        return (width, height);
    }

    /// <summary>Gets what is left of the width, or the height, of an item that gives one of its children a length equal (<c>op="equ"</c>) to its own or to a part of it: the length keeps equal to the drawn one.</summary>
    /// <param name="item">The container.</param>
    /// <param name="type">The width or the height.</param>
    /// <param name="blocks">The blocks of the children, in their order.</param>
    /// <param name="whole">The lengths of children that had another one than their constraint says in the first layout, or 0; they count with it, times the scale.</param>
    /// <param name="scale">The scale.</param>
    /// <returns>The part that is left; 1 when no child refers to the length.</returns>
    internal double GetLeftPart(LayoutItem item, ConstraintType type, List<LayoutBlock> blocks, List<double>? whole = null, double scale = 1)
    {
        for (int i = 0; i < item.Children.Count; i++)
        {
            LayoutItem child = item.Children[i];
            if (Store.FindAssignment(child, type) is { Constraint: { Operator: BoolOperator.Equal, ReferenceFor: ConstraintRelationship.Self } constraint } assignment && assignment.Declarer == item && constraint.ReferenceType == type
                && Get(child, type) is var declared and > 0)
            {
                double drawn = type == ConstraintType.Width ? blocks[i].Width : blocks[i].Height;
                return Math.Min(1, Math.Max(drawn, whole is null ? 0 : whole[i] * scale) / declared);
            }
        }

        return 1;
    }

    /// <summary>Whether the list of an item says that another one, or itself, is at most a part of its own width high. A container can say it as a lower bound of the width too.</summary>
    internal bool IsFlat(LayoutItem item, LayoutItem declarer)
    {
        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Height))
        {
            if (bound.Declarer == declarer && bound.Constraint is { Operator: BoolOperator.LessThanOrEqual, ReferenceType: ConstraintType.Width } && FindReference(bound) is { } reference
                && (reference == item || (declarer != item && reference.Parent == declarer)))
            {
                return true;
            }
        }

        if (declarer == item)
        {
            return false;
        }

        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Width))
        {
            if (bound.Declarer == declarer && bound.Constraint.Operator == BoolOperator.GreaterThanOrEqual && IsRatio(bound, item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the largest height that an item may have with a width: by an upper bound of the height or a lower bound of the width in its own list, or by a bound with the width of its composite.</summary>
    internal double GetHeightLimit(LayoutItem item, double width)
    {
        double limit = double.PositiveInfinity;
        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Height))
        {
            if (bound.Constraint is not { Operator: BoolOperator.LessThanOrEqual, ReferenceType: ConstraintType.Width })
            {
                continue;
            }

            // The width of the container that declares the bound is the smaller one already.
            LayoutItem? reference = FindReference(bound);
            limit = bound.Declarer == item && reference == item && !HasPointType(bound.Constraint) ? Math.Min(limit, width * bound.Constraint.Factor)
                : bound.Declarer != item && reference == bound.Declarer && reference == item.Parent ? Math.Min(limit, Get(reference, ConstraintType.Width) * bound.Constraint.Factor)
                : limit;
        }

        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Width))
        {
            limit = bound.Declarer == item && bound.Constraint is { Operator: BoolOperator.GreaterThanOrEqual, Factor: > 0 } && IsRatio(bound, item) ? Math.Min(limit, width / bound.Constraint.Factor) : limit;
        }

        return limit;
    }

    /// <summary>
    /// Fixes the size of an item whose own list makes its height a part of its width, and its width at most a part of its height. PowerPoint starts with the width without the bound and
    /// goes around twice; the width is the one of the first turn (Windows 16.0.20729).
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="room">The width of its container.</param>
    /// <param name="isWhole">Whether the container has its full width. In a narrower one the item starts with the height that it had before.</param>
    /// <param name="hasHeightRule">Whether the container has a rule for a height: then the item goes around again in a narrower one.</param>
    internal void Settle(LayoutItem item, double room, bool isWhole, bool hasHeightRule)
    {
        if (Store.FindAssignment(item, ConstraintType.Height) is not { Constraint: { ReferenceType: ConstraintType.Width, Factor: > 0 and var heightFactor } } height || height.Declarer != item || FindReference(height) != item
            || GetOwnWidthFactor(item) is not { } widthFactor)
        {
            return;
        }

        double most = Store.FindAssignment(item, ConstraintType.Width) is { } assignment && !IsOpen(assignment.Constraint) ? Evaluate(assignment, item) : room;
        double tall = isWhole ? most * heightFactor : item.WholeHeight;
        double wide = Math.Min(most, tall * widthFactor);
        if (isWhole || hasHeightRule)
        {
            double next = Math.Min(most, wide * heightFactor * widthFactor);
            (wide, tall) = (isWhole ? wide : next, next * heightFactor);
        }

        Store.Fix(item, ConstraintType.Width, wide);
        Store.Fix(item, ConstraintType.Height, tall);
    }

    /// <summary>Whether the height of an item gets smaller each time that it goes around as <see cref="Settle"/> says.</summary>
    internal bool GoesAround(LayoutItem item)
    {
        return Store.FindAssignment(item, ConstraintType.Height) is { Constraint: { ReferenceType: ConstraintType.Width, Factor: > 0 and var heightFactor } } height && height.Declarer == item && FindReference(height) == item
            && heightFactor * (GetOwnWidthFactor(item) ?? double.PositiveInfinity) < 1;
    }

    // Whether a text makes its item higher and cannot get smaller itself: then the height does not go around.
    private static bool GrowsWithText(LayoutItem item)
    {
        bool grows = false;
        foreach (Rule rule in item.Instance.Rules)
        {
            if (rule.For != ConstraintRelationship.Self || !RuleApplier.IsUsable(rule))
            {
                continue;
            }

            if (IsFontSize(rule.Type))
            {
                return false;
            }

            grows |= rule.Type == ConstraintType.Height;
        }

        return grows;
    }

    // The part of its height that an item may be wide, by an upper bound in its own list. A bound by the whole height follows another rule, which is not known yet.
    private double? GetOwnWidthFactor(LayoutItem item)
    {
        if (GrowsWithText(item))
        {
            return null;
        }

        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Width))
        {
            if (bound.Declarer == item && bound.Constraint is { Operator: BoolOperator.LessThanOrEqual, Factor: not 1 } && IsRatio(bound, item))
            {
                return bound.Constraint.Factor;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the list of an item itself says that it is at most a part of its width high, with a type of point in the constraint (<c>ptType</c> or
    /// <c>refPtType</c>). Such a bound is no proportion of the item (Windows 16.0.20729).
    /// </summary>
    internal bool IsFlatByType(LayoutItem item)
    {
        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Height))
        {
            if (bound.Declarer == item && bound.Constraint is { Operator: BoolOperator.LessThanOrEqual, ReferenceType: ConstraintType.Width } && HasPointType(bound.Constraint) && FindReference(bound) == item)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the list of an item itself gives it a height that is a part of its width.</summary>
    internal bool TakesHeightFromWidth(LayoutItem item)
    {
        // The height may take the way over free variables of the same list, each of them once.
        ConstraintType type = ConstraintType.Height;
        for (int i = 0; i <= ConstraintType.UserZ - ConstraintType.UserA + 1; i++)
        {
            if (Store.FindAssignment(item, type) is not { } assignment || assignment.Declarer != item || FindReference(assignment) != item)
            {
                return false;
            }

            type = assignment.Constraint.ReferenceType;
            if (type is < ConstraintType.UserA or > ConstraintType.UserZ)
            {
                return type == ConstraintType.Width;
            }
        }

        return false;
    }

    // Whether one of the bounds between the two lengths of an item is a lower one: then only the first of them counts.
    private bool IsInRatio(LayoutItem item)
    {
        return HasLower(Store.GetBounds(item, ConstraintType.Width)) || HasLower(Store.GetBounds(item, ConstraintType.Height));

        bool HasLower(List<ConstraintBinding> bounds)
        {
            foreach (ConstraintBinding bound in bounds)
            {
                if (bound.Constraint.Operator == BoolOperator.GreaterThanOrEqual && IsRatio(bound, item))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private bool IsLeadingRatio(ConstraintBinding bound, LayoutItem item)
    {
        return bound.Constraint.Operator == BoolOperator.GreaterThanOrEqual && IsRatio(bound, item) && IsFirstRatio(bound, item);
    }

    private bool IsFirstRatio(ConstraintBinding bound, LayoutItem item)
    {
        List<Constraint> list = bound.Declarer.Instance.Constraints;
        int index = list.IndexOf(bound.Constraint);
        return !HasEarlier(ConstraintType.Width) && !HasEarlier(ConstraintType.Height);

        bool HasEarlier(ConstraintType type)
        {
            foreach (ConstraintBinding other in Store.GetBounds(item, type))
            {
                if (other.Declarer == bound.Declarer && IsRatio(other, item) && list.IndexOf(other.Constraint) < index)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // A bound of one length of an item by the other one, from its own list or that of a composite around it.
    private bool IsRatio(ConstraintBinding bound, LayoutItem item)
    {
        return (bound.Declarer == item || (bound.Declarer == item.Parent && item.Parent is { Algorithm: AlgorithmType.Composite })) && bound.Constraint is { Factor: > 0, Type: ConstraintType.Width or ConstraintType.Height, ReferenceType: ConstraintType.Width or ConstraintType.Height } constraint
            && constraint.Type != constraint.ReferenceType && !HasPointType(constraint) && FindReference(bound) == item;
    }

    // A constraint of an item for itself may name a type of point, for itself or for its reference. Only "all" says nothing.
    private static bool HasPointType(Constraint constraint)
    {
        return constraint.For == ConstraintRelationship.Self && (constraint.PointType != ElementTypeFilter.All || constraint.ReferencePointType != ElementTypeFilter.All);
    }

    /// <summary>Gets the width that an item of a line is drawn with when it may not be wider than its height, or a part of it, says.</summary>
    /// <remarks>The line counts with the whole width, also where the height was cut (Windows 16.0.20729).</remarks>
    internal double GetDrawnWidth(LayoutItem item, double width, double height)
    {
        foreach (ConstraintBinding bound in Store.GetBounds(item, ConstraintType.Width))
        {
            if (bound.Declarer == item && bound.Constraint is { Operator: BoolOperator.LessThanOrEqual, ReferenceType: ConstraintType.Height } && FindReference(bound) == item && !IsAnswered(bound, item) && !IsNested(item)
                && (item.Parent is not { Algorithm: AlgorithmType.Snake } || IsFirstBound(bound, item)))
            {
                width = Math.Min(width, LayoutUnits.Bound(bound.Constraint.Factor) * height);
            }
        }

        return width;
    }

    // A container in a grid that bounds its own height by its width, or its own width by its height after another bound of either, is laid out as without the bound. One that has only
    // the bound of its width follows it, but not when the height is that of its content, because the grid had to shrink: then only what is drawn gets narrower, see GetDrawnWidth
    // (Windows 16.0.20729).
    private bool IsLeftOutInGrid(ConstraintBinding bound, LayoutItem item)
    {
        return bound.Declarer == item && item is { Parent.Algorithm: AlgorithmType.Snake, Children.Count: > 0 } && IsLength(bound.Constraint.Type) && IsLength(bound.Constraint.ReferenceType)
            && bound.Constraint.Type != bound.Constraint.ReferenceType && FindReference(bound) == item && (!IsFirstBound(bound, item) || Store.TryGetReplaced(item, ConstraintType.Width, out _));
    }

    private bool IsFirstBound(ConstraintBinding bound, LayoutItem item)
    {
        return bound.Constraint.Type == ConstraintType.Width && IsBeforeAll(bound, item, Store.GetBounds(item, ConstraintType.Width)) && IsBeforeAll(bound, item, Store.GetBounds(item, ConstraintType.Height));
    }

    private static bool IsBeforeAll(ConstraintBinding bound, LayoutItem item, List<ConstraintBinding> others)
    {
        List<Constraint> own = item.Instance.Constraints;
        foreach (ConstraintBinding other in others)
        {
            if (other.Constraint != bound.Constraint && (other.Declarer != item || own.IndexOf(other.Constraint) < own.IndexOf(bound.Constraint)))
            {
                return false;
            }
        }

        return true;
    }

    // In a line, an item whose width and height bound each other keeps its width (Windows 16.0.20729).
    private bool IsAnswered(ConstraintBinding bound, LayoutItem item)
    {
        if (bound.Declarer != item || bound.Constraint is not { Type: ConstraintType.Width, ReferenceType: ConstraintType.Height } || !IsFlow(item.Parent) || FindReference(bound) != item
            || item is { Parent.Algorithm: AlgorithmType.Snake, Children.Count: > 0 })
        {
            return false;
        }

        foreach (ConstraintBinding other in Store.GetBounds(item, ConstraintType.Height))
        {
            if (other.Declarer == item && other.Constraint.ReferenceType == ConstraintType.Width && FindReference(other) == item)
            {
                return true;
            }
        }

        return false;
    }

    // A width or height that comes from the one of an item in the same container may not know the bounds of that one (Windows 16.0.20729). In a line it never does. In a composite it
    // knows them when the other item comes first; with lte and the same length of the container every item but the first one knows them.
    private bool IsBeforeBounds(Constraint constraint, LayoutItem reference, LayoutItem target)
    {
        // The distance of the lines of a grid does not know them either.
        bool isDistance = constraint.Type == ConstraintType.Spacing && target.Algorithm == AlgorithmType.Snake && reference.Parent == target;
        if (constraint is not { Operator: BoolOperator.None, Type: ConstraintType.Width or ConstraintType.Height or ConstraintType.Spacing, ReferenceType: ConstraintType.Width or ConstraintType.Height }
            || reference.Parent is not { } parent || (isDistance ? target : target.Parent) != parent || (constraint.Type == ConstraintType.Spacing && !isDistance) || Store.GetBounds(reference, constraint.ReferenceType) is not { Count: > 0 } bounds
            || Store.TryGetReplaced(reference, constraint.ReferenceType, out _) || Store.TryGetShared(reference, constraint.ReferenceType, out _) || Store.TryGetFitted(reference, constraint.ReferenceType, out _))
        {
            return false;
        }

        if (IsFlow(parent))
        {
            return true;
        }

        if (parent.Algorithm != AlgorithmType.Composite || reference.Index < target.Index)
        {
            return false;
        }

        for (int i = 0; i < bounds.Count; i++)
        {
            if (bounds[i].Constraint is { Operator: BoolOperator.LessThanOrEqual } bound && bound.ReferenceType == bound.Type)
            {
                return target != reference && parent.Children[0] == target;
            }
        }

        return true;
    }

    private double GetBeforeBounds(LayoutItem item, ConstraintType type)
    {
        if (_open >= MaxChain || !Count() || !Store.TryOpen(item, type, _open))
        {
            return Get(item, type);
        }

        _open++;
        try
        {
            return Store.FindAssignment(item, type) is { } assignment && !IsOpen(assignment.Constraint) ? Evaluate(assignment, item) : GetDefault(item, type, inCycle: false);
        }
        finally
        {
            _open--;
            Store.Close(item, type);
        }
    }

    private double Evaluate(ConstraintBinding binding, LayoutItem target)
    {
        Constraint constraint = binding.Constraint;
        if (constraint is { Operator: BoolOperator.Equal, ReferenceType: ConstraintType.Diameter } && Ring is { } ring && FindReference(binding) == ring.Item)
        {
            // With op="equ" the circle that was drawn counts, not the diameter that its constraint gives (Windows 16.0.20729).
            return LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * ring.Diameter);
        }

        // A reference to an item further down reads what the list says about that item: also when a value of the same list for des came before it, and when a list nearer to the
        // item gives it another value. One to the item of the list itself reads the value that the item got, which a list around it may set (Windows 16.0.20729, Process 7).
        if (_declared.TryGetValue(binding, out (ConstraintBinding Binding, int Depth) said) && FindReference(binding) is { } child
            && Store.FindAssignment(child, constraint.ReferenceType) is { } assigned
            && (ValueStore.IsForAll(assigned, said.Binding) || (constraint.ReferenceFor != ConstraintRelationship.Self && assigned.Declarer != binding.Declarer)))
        {
            return LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * Evaluate(said.Binding, child));
        }

        return constraint.ReferenceType == ConstraintType.None ? IsUnsized(binding, target) ? DefaultSize : LayoutUnits.Bound(constraint.Value)
            : constraint.ReferenceType != ConstraintType.Unknown && FindReference(binding) is { } reference && (reference != target || constraint.ReferenceType != constraint.Type)
                ? LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * (binding.Declarer != reference && IsBeforeBounds(constraint, reference, target) ? GetBeforeBounds(reference, constraint.ReferenceType)
                    : Get(reference, constraint.ReferenceType, asDeclared: reference != binding.Declarer)))
            // No item has the name, so what the constraints before this one say about the name counts.
            : _declared.TryGetValue(binding, out (ConstraintBinding Binding, int Depth) declared) && FindReference(binding) is null
                ? LayoutUnits.Bound(LayoutUnits.Bound(constraint.Factor) * Evaluate(declared.Binding, target))
            : LayoutUnits.Bound(constraint.Value);
    }

    // A text that says itself that its width or height is 0 has the default one (Windows 16.0.20729, Horizontal Action List). Other items do have no size then, and so does a text when a
    // list around it says so.
    internal static bool IsUnsized(ConstraintBinding? binding, LayoutItem target)
    {
        return binding is { Constraint: { Value: 0, ReferenceType: ConstraintType.None, Type: ConstraintType.Width or ConstraintType.Height } } && binding.Declarer == target && target.Algorithm == AlgorithmType.Text;
    }

    // Two lengths that bound each other are both the smaller one: each sees the other without the bound by itself (Windows 16.0.20729, Horizontal Picture List).
    private bool IsMutual(ConstraintBinding bound)
    {
        if (bound.Constraint.ReferenceType == ConstraintType.None || FindReference(bound) is not { } reference || !Store.TryGetOpen(reference, bound.Constraint.ReferenceType, out int depth))
        {
            return false;
        }

        _provisional = Math.Min(_provisional, depth);
        return true;
    }

    // A height that is equal to the width of the same item (op="equ"), or the other way round, keeps to it when the box of a composite cuts one of them: a circle stays round
    // (Windows 16.0.20729, Target List and Vertical Picture List).
    private double GetGreatestTogether(LayoutItem item, LayoutItem container, ConstraintType type, ConstraintBinding? assignment)
    {
        ConstraintType other = type == ConstraintType.Width ? ConstraintType.Height : ConstraintType.Width;
        return assignment is not null && IsEqualTo(assignment, item, other) ? GetRoom(type)
            : Store.FindAssignment(item, other) is { } equal && IsEqualTo(equal, item, type) ? GetRoom(other) / equal.Constraint.Factor
            : double.PositiveInfinity;

        // A container without a size of its own is as large as its content and cuts nothing.
        double GetRoom(ConstraintType size)
        {
            return container.Parent is null || IsSet(container, size) ? Get(container, size) : double.PositiveInfinity;
        }
    }

    private bool IsEqualTo(ConstraintBinding binding, LayoutItem item, ConstraintType type)
    {
        return binding.Constraint is { Operator: BoolOperator.Equal, Factor: > 0 } constraint && constraint.ReferenceType == type && FindReference(binding) == item;
    }

    private bool HasReference(ConstraintBinding binding)
    {
        return binding.Constraint.ReferenceType == ConstraintType.None || FindReference(binding) is not null;
    }

    /// <summary>Finds the item that a constraint refers to. The first match counts, as in PowerPoint.</summary>
    internal LayoutItem? FindReference(ConstraintBinding binding)
    {
        if (binding.Constraint.ReferenceFor == ConstraintRelationship.Self)
        {
            return binding.Declarer;
        }

        if (!_references.TryGetValue(binding, out LayoutItem? found))
        {
            Constraint constraint = binding.Constraint;
            IReadOnlyList<LayoutItem> items = ConstraintCollector.Select(binding.Declarer, constraint.ReferenceFor, constraint.ReferenceForName, constraint.ReferencePointType, Count);
            // Space without a shape counts only when the constraint names it (Windows 16.0.20729, Equation).
            _references.Add(binding, found = (string.IsNullOrEmpty(constraint.ReferenceForName) ? items.FirstOrDefault(static item => item is not { Algorithm: AlgorithmType.Space, Instance.HasShape: false }) : null) ?? (items.Count > 0 ? items[0] : null));
        }

        return found;
    }

    internal static bool IsFontSize(ConstraintType type)
    {
        return type is ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize;
    }

    private static Dictionary<LayoutItem, List<ConstraintBinding>> Index(List<ConstraintBinding> bindings)
    {
        var index = new Dictionary<LayoutItem, List<ConstraintBinding>>();
        foreach (ConstraintBinding binding in bindings)
        {
            if (!index.TryGetValue(binding.Declarer, out List<ConstraintBinding>? own))
            {
                index.Add(binding.Declarer, own = []);
            }

            own.Add(binding);
        }

        return index;
    }

    private List<ConstraintBinding> Find(Dictionary<LayoutItem, List<ConstraintBinding>> index, LayoutItem declarer)
    {
        return index.TryGetValue(declarer, out List<ConstraintBinding>? found) ? found : _none;
    }

    private static bool IsLength(ConstraintType type)
    {
        return type is ConstraintType.Height or ConstraintType.Width;
    }

    private double GetDefault(LayoutItem item, ConstraintType type, bool inCycle)
    {
        switch (type)
        {
            case ConstraintType.PrimaryFontSize:
                return DefaultPrimaryFontSize;
            case ConstraintType.PyramidAccentRatio:
                return DefaultPyramidRatio;
            case ConstraintType.Diameter when Ring is { } ring && ring.Item == item:
                return ring.Diameter;
            case ConstraintType.ConnectorDistance:
                return Connection is { } connection && connection.Item == item ? connection.Distance : 0;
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
            ConstraintType.Left when IsSet(item, ConstraintType.Width) => GetStart(item, ConstraintType.Right, ConstraintType.CenterX, ConstraintType.Width),
            ConstraintType.Top when IsSet(item, ConstraintType.Height) => GetStart(item, ConstraintType.Bottom, ConstraintType.CenterY, ConstraintType.Height),
            ConstraintType.Width when IsSet(item, ConstraintType.Left) && IsSet(item, ConstraintType.Right) => Get(item, ConstraintType.Right) - Get(item, ConstraintType.Left),
            ConstraintType.Height when IsSet(item, ConstraintType.Top) && IsSet(item, ConstraintType.Bottom) => Get(item, ConstraintType.Bottom) - Get(item, ConstraintType.Top),
            ConstraintType.Width or ConstraintType.Height => item.Algorithm != AlgorithmType.Connector && item.Parent is { Algorithm: AlgorithmType.Composite or AlgorithmType.Unknown } parent ? Get(parent, type)
                : item.Algorithm is AlgorithmType.Space or AlgorithmType.Connector ? 0
                // val="INF" leaves a text without a width.
                : type == ConstraintType.Width && item.Algorithm == AlgorithmType.Text && Store.FindAssignment(item, type) is { } open && IsOpen(open.Constraint) ? 0
                : DefaultSize,
            ConstraintType.Right => Get(item, ConstraintType.Left) + Get(item, ConstraintType.Width),
            ConstraintType.Bottom => Get(item, ConstraintType.Top) + Get(item, ConstraintType.Height),
            ConstraintType.CenterX => Get(item, ConstraintType.Left) + (Get(item, ConstraintType.Width) / 2),
            ConstraintType.CenterY => Get(item, ConstraintType.Top) + (Get(item, ConstraintType.Height) / 2),
            ConstraintType.BeginPadding => Get(item, ConstraintType.ConnectorDistance) * DefaultBeginPadding,
            ConstraintType.EndPadding => Get(item, ConstraintType.ConnectorDistance) * DefaultEndPadding,
            _ => 0,
        };
    }

    // The edge at the start of an item that has a size and either its other edge or its center; an item without them begins at the corner.
    private double GetStart(LayoutItem item, ConstraintType end, ConstraintType center, ConstraintType size)
    {
        return IsSet(item, end) ? Get(item, end) - Get(item, size)
            : IsSet(item, center) ? Get(item, center) - (Get(item, size) / 2)
            : 0;
    }
}
