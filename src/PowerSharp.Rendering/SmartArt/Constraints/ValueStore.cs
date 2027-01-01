// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>What is known about the values of all items: the constraints that give them, and what rules and shared sizes made of them.</summary>
internal sealed class ValueStore
{
    private const int TypeCount = (int)ConstraintType.Unknown + 1;

    // By the index of the item and the type. A layout asks for values hundreds of thousands of times, so each has a place of its own (NFR-SMA-003).
    private readonly List<Entry?[]?> _entries = [];

    // A computed value counts while its number is this one.
    private int _version = 1;

    // Nobody adds to it.
    private readonly List<ConstraintBinding> _none = [];

    /// <summary>Adds a constraint to one of its targets.</summary>
    internal void Add(LayoutItem target, ConstraintBinding binding)
    {
        Entry entry = GetEntry(target, binding.Constraint.Type);
        Constraint constraint = binding.Constraint;
        bool hasReference = constraint.ReferenceType != ConstraintType.None;
        switch (constraint.Operator)
        {
            // A bound without a reference has no effect in PowerPoint.
            case BoolOperator.GreaterThanOrEqual or BoolOperator.LessThanOrEqual:
                if (hasReference)
                {
                    (entry.Bounds ??= []).Add(binding);
                }

                break;
            case BoolOperator.Equal when !hasReference && constraint.Value == 0:
                break;

            // Without a value it only names the distance that the connector finds itself.
            case BoolOperator.None when !hasReference && constraint.Type == ConstraintType.ConnectorDistance && constraint.Value == 0:
                break;
            case BoolOperator.Equal when hasReference && binding.Declarer == target
                && (target.Parent is not { Algorithm: AlgorithmType.Linear or AlgorithmType.Snake } || constraint.ReferenceType is not (ConstraintType.Width or ConstraintType.Height)):
                entry.Enforced = binding;
                break;
            default:
                entry.IsOwn |= binding.Declarer == target;

                // The nearest ancestor wins, and the item itself comes last. In one list the later constraint wins.
                // A value for a group gives way to the values of the same list for its members.
                int least = constraint.Operator == BoolOperator.Equal ? 1 : 0;
                if (entry.Assignment is not { } existing || IsForAll(binding, existing) || (Rank(binding.Declarer, target) + least <= Rank(existing.Declarer, target) && !IsForAll(existing, binding)))
                {
                    entry.Assignment = binding;
                }

                break;
        }
    }

    /// <summary>Gets the constraint that sets a value, or <see langword="null"/>.</summary>
    internal ConstraintBinding? FindAssignment(LayoutItem item, ConstraintType type)
    {
        return Find(item, type) is { } entry ? entry.Enforced ?? entry.Assignment : null;
    }

    /// <summary>Whether the item itself has a constraint that sets a value, also when one of an ancestor comes before it.</summary>
    internal bool HasOwn(LayoutItem item, ConstraintType type)
    {
        return Find(item, type) is { IsOwn: true };
    }

    /// <summary>Gets the constraints that bound a value.</summary>
    internal List<ConstraintBinding> GetBounds(LayoutItem item, ConstraintType type)
    {
        return Find(item, type)?.Bounds ?? _none;
    }

    /// <summary>Gets the value that a rule put in the place of the constraints.</summary>
    internal bool TryGetReplaced(LayoutItem item, ConstraintType type, out double value)
    {
        return TryGet(Find(item, type)?.Replaced, out value);
    }

    /// <summary>Replaces a value, or takes the replacement away with <see langword="null"/>.</summary>
    internal void Replace(LayoutItem item, ConstraintType type, double? value)
    {
        if (FindForChange(item, type, value) is { } entry && entry.Replaced != value)
        {
            entry.Replaced = value;
            Forget();
        }
    }

    /// <summary>Gets the value that a group shares: the least font size, or the greatest height or width.</summary>
    internal bool TryGetShared(LayoutItem item, ConstraintType type, out double value)
    {
        return TryGet(Find(item, type)?.Shared, out value);
    }

    /// <summary>Sets the value that a group shares, or takes it away with <see langword="null"/>.</summary>
    internal void Share(LayoutItem item, ConstraintType type, double? value)
    {
        if (FindForChange(item, type, value) is { } entry && entry.Shared != value)
        {
            entry.Shared = value;
            Forget();
        }
    }

    /// <summary>Gets the font size at which the text of an item fits, or the length that follows a drawn one.</summary>
    internal bool TryGetFitted(LayoutItem item, ConstraintType type, out double value)
    {
        return TryGet(Find(item, type)?.Fitted, out value);
    }

    /// <summary>Sets the font size at which the text of an item fits or the length that follows a drawn one, or takes it away with <see langword="null"/>.</summary>
    internal void Fit(LayoutItem item, ConstraintType type, double? value)
    {
        if (FindForChange(item, type, value) is { } entry && entry.Fitted != value)
        {
            entry.Fitted = value;
            Forget();
        }
    }

    /// <summary>Fixes a value whatever the constraints and their bounds say, or lets them decide again with <see langword="null"/>.</summary>
    internal void Fix(LayoutItem item, ConstraintType type, double? value)
    {
        if (FindForChange(item, type, value) is { } entry && entry.Fixed != value)
        {
            entry.Fixed = value;
            Forget();
        }
    }

    /// <summary>Gets a value that is fixed.</summary>
    internal bool TryGetFixed(LayoutItem item, ConstraintType type, out double value)
    {
        return TryGet(Find(item, type)?.Fixed, out value);
    }

    /// <summary>Gets a value that is fixed or was computed since the last change.</summary>
    internal bool TryGetKnown(LayoutItem item, ConstraintType type, out double value)
    {
        Entry? entry = Find(item, type);
        if (entry?.Version == _version && entry.Fixed is null)
        {
            value = entry.Known;
            return true;
        }

        return TryGet(entry?.Fixed, out value);
    }

    /// <summary>Remembers a value until the next change.</summary>
    internal void Remember(LayoutItem item, ConstraintType type, double value)
    {
        Entry entry = GetEntry(item, type);
        (entry.Known, entry.Version) = (value, _version);
    }

    /// <summary>Begins to compute a value.</summary>
    /// <param name="item">The item.</param>
    /// <param name="type">The type of the value.</param>
    /// <param name="depth">How many other values are being computed.</param>
    /// <returns><see langword="false"/> when it is being computed already.</returns>
    internal bool TryOpen(LayoutItem item, ConstraintType type, int depth)
    {
        Entry entry = GetEntry(item, type);
        if (entry.IsOpen)
        {
            return false;
        }

        (entry.IsOpen, entry.OpenDepth, entry.BeforeBounds) = (true, depth, double.NaN);
        return true;
    }

    /// <summary>Keeps what a value is before its bounds while they are evaluated.</summary>
    internal void SetBeforeBounds(LayoutItem item, ConstraintType type, double value)
    {
        GetEntry(item, type).BeforeBounds = value;
    }

    /// <summary>Gets what a value that is being computed is before its bounds, or NaN when it is not known yet.</summary>
    internal double GetBeforeBounds(LayoutItem item, ConstraintType type)
    {
        return Find(item, type) is { IsOpen: true } entry ? entry.BeforeBounds : double.NaN;
    }

    /// <summary>Gets how many others were being computed when the computation of a value began.</summary>
    /// <returns><see langword="false"/> when it is not being computed.</returns>
    internal bool TryGetOpen(LayoutItem item, ConstraintType type, out int depth)
    {
        Entry? entry = Find(item, type);
        depth = entry?.OpenDepth ?? 0;
        return entry is { IsOpen: true };
    }

    /// <summary>Ends what <see cref="TryOpen"/> began.</summary>
    internal void Close(LayoutItem item, ConstraintType type)
    {
        GetEntry(item, type).IsOpen = false;
    }

    /// <summary>Forgets the computed values, because something they depend on changed.</summary>
    internal void Forget()
    {
        _version++;
    }

    private static bool TryGet(double? found, out double value)
    {
        value = found.GetValueOrDefault();
        return found.HasValue;
    }

    private Entry? Find(LayoutItem item, ConstraintType type)
    {
        return item.Index < _entries.Count && _entries[item.Index] is { } entries ? entries[(int)type] : null;
    }

    // Nothing has to be taken away from a value that nobody knows.
    private Entry? FindForChange(LayoutItem item, ConstraintType type, double? value)
    {
        return value is null ? Find(item, type) : GetEntry(item, type);
    }

    private Entry GetEntry(LayoutItem item, ConstraintType type)
    {
        while (_entries.Count <= item.Index)
        {
            _entries.Add(null);
        }

        return (_entries[item.Index] ??= new Entry?[TypeCount])[(int)type] ??= new Entry();
    }

    /// <summary>Whether a width or height for <c>des</c> meets one for <c>ch</c> in the same list. The one for <c>des</c> counts, whatever their order is (Windows 16.0.20729).</summary>
    internal static bool IsForAll(ConstraintBinding binding, ConstraintBinding other)
    {
        return binding.Declarer == other.Declarer && binding.Constraint is { For: ConstraintRelationship.Descendant, Type: ConstraintType.Width or ConstraintType.Height }
            && other.Constraint.For == ConstraintRelationship.Child;
    }

    private static int Rank(LayoutItem declarer, LayoutItem target)
    {
        return declarer == target ? int.MaxValue / 2 : target.Depth - declarer.Depth;
    }

    private sealed class Entry
    {
        internal ConstraintBinding? Assignment { get; set; }

        // op="equ" with a reference, of the item itself: PowerPoint keeps it whatever the parent says.
        internal ConstraintBinding? Enforced { get; set; }

        // Whether the item itself sets the value.
        internal bool IsOwn { get; set; }

        internal List<ConstraintBinding>? Bounds { get; set; }

        internal double? Replaced { get; set; }

        internal double? Shared { get; set; }

        internal double? Fitted { get; set; }

        internal double? Fixed { get; set; }

        internal double Known { get; set; }

        internal int Version { get; set; }

        // Whether the value is being computed, so that a reference to it closes a circle.
        internal bool IsOpen { get; set; }

        internal int OpenDepth { get; set; }

        internal double BeforeBounds { get; set; } = double.NaN;
    }
}
