// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.SmartArt.Tracing;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Places the children of a container; a struct, so that a layout inside of a search makes no object for it (NFR-SMA-007).</summary>
internal interface IPlacer
{
    /// <summary>Places the children.</summary>
    /// <param name="scale">The scale of the container.</param>
    /// <param name="probe">Whether only the sizes matter.</param>
    LayoutBlock Place(double scale, bool probe);
}

/// <summary>The size phase of a layout: every item arranges its children in the box that it gets (spec 18 section 6.8, phases 3 to 7).</summary>
internal sealed class LayoutPass(ConstraintSolver solver, TextMeasurer text, int maxRelayouts, CancellationToken cancellationToken)
{
    /// <summary>Lengths that differ by less count as equal, in millimeters.</summary>
    internal const double Tolerance = 1e-6;

    /// <summary>Content that is larger than its box by less still fits, in millimeters.</summary>
    internal const double FitTolerance = 0.01;

    // PowerPoint ends its search for a scale when no more than this is left, in millimeters.
    internal const double EnoughSlack = 0.3;

    // How often the scale is halved at most. In a hierarchy PowerPoint does it up to 17 times, as the shapes of an organization chart are first ten times as wide as the frame.
    private const int ScaleSteps = 12;
    private const int HierarchyScaleSteps = 20;

    // What is nested deeper takes its box as it is.
    internal const int MaxDepth = 120;

    private int _relayouts;

    // Whether the layout belongs to a search for a scale, which only needs to know how much room it takes.
    private bool _isSearching;

    internal ConstraintSolver Solver => solver;

    internal TextMeasurer Text => text;

    /// <summary>Gets the blocks and lists that the layouts of a search share.</summary>
    internal LayoutPool Pool { get; init; } = new();

    /// <summary>Gets what is called before each layout of a search, with its container and its number from 0, or <see langword="null"/>. A benchmark counts there (TR-SMA-019).</summary>
    internal Action<LayoutItem, int>? Searching { get; init; }

    /// <summary>Gets the recorder of the steps, or <see langword="null"/> when no trace was asked for.</summary>
    internal LayoutTraceRecorder? Trace { get; init; }

    /// <summary>Gets a value indicating whether rules asked for more layouts than <c>SmartArtMaxRelayouts</c> allows.</summary>
    internal bool IsOutOfRelayouts => _relayouts > maxRelayouts;

    /// <summary>Gets or sets a value indicating whether something was laid out in another way than the definition says.</summary>
    internal bool Approximated { get; set; }

    /// <summary>Counts a layout that a rule asks for.</summary>
    /// <returns>Whether the limit allows it.</returns>
    internal bool CountRelayout()
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ++_relayouts <= maxRelayouts && !solver.IsExhausted;
    }

    /// <summary>Lays an item out in its box.</summary>
    internal LayoutBlock Arrange(LayoutItem item, LayoutSlot slot)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (solver.IsExhausted)
        {
            return Pool.Block(item, 0, 0, 0, 0);
        }

        if (item.Depth > MaxDepth)
        {
            Approximated = true;
            return Pool.Block(item, 0, 0, slot.Width, slot.Height);
        }

        (double width, double height) = (item.GivenWidth, item.GivenHeight);
        solver.Give(item, slot.HasNoWidth ? 0 : slot.Width, slot.HasNoHeight ? 0 : slot.Height);
        try
        {
            if (item.Algorithm is AlgorithmType.Text or AlgorithmType.Space or AlgorithmType.Connector)
            {
                return ArrangeLeaf(item, slot);
            }

            if (item.Children.Count == 0)
            {
                return Pool.Block(item, slot.Width / 2, slot.Height / 2, 0, 0);
            }

            LayoutBlock block = ArrangeContainer(item, slot);
            if (item.GrowsHigher && (block.IsScaled || !block.Fits) && slot.MaxHeight > slot.Height + Tolerance)
            {
                solver.Give(item, slot.Width, slot.MaxHeight);
                block = ArrangeContainer(item, slot with { Height = slot.MaxHeight });
            }

            return block;
        }
        finally
        {
            item.Arranged = (item.GivenWidth, item.GivenHeight);
            solver.Give(item, width, height);
        }
    }

    /// <summary>Lays a child out in the box that its parent chose.</summary>
    internal LayoutBlock ArrangeChild(LayoutItem child, double width, double height, LayoutSlot parent, bool probe)
    {
        bool grows = child.Parent is { GrowsHigher: true };
        return Arrange(child, Within(child, new LayoutSlot(width, height, Math.Max(width, parent.Width), Math.Max(height, grows ? parent.MaxHeight : parent.Height), probe && !child.FollowsText, parent.Unscaled), parent.IsInRow));
    }

    /// <summary>Gets the box of a child with what the child and the row that it is in say about it.</summary>
    internal LayoutSlot Within(LayoutItem child, LayoutSlot slot, bool isInRow)
    {
        // A composite without a size, or a line without one in a row, has the room of its container, but what is in it sees no size (Windows 16.0.20729).
        bool isLine = isInRow && child is { Algorithm: AlgorithmType.Linear, Children.Count: > 0 };
        bool isOpen = child is { Algorithm: AlgorithmType.Composite, Children.Count: > 0, Parent.Algorithm: AlgorithmType.Linear or AlgorithmType.Cycle or AlgorithmType.Snake } && child.Parameters.GetDouble(ParameterId.AspectRatio, 0) <= 0;
        return slot with
        {
            IsInRow = isInRow && child.Algorithm == AlgorithmType.Linear,
            HasNoWidth = (isOpen || isLine) && !solver.HasOwn(child, ConstraintType.Width),
            HasNoHeight = isOpen && !solver.IsSet(child, ConstraintType.Height),
        };
    }

    /// <summary>Gets the size of a child in a container that lets its children flow, from the constraints and the scale of the container.</summary>
    /// <param name="child">The child.</param>
    /// <param name="slot">The box of the container; no child is larger.</param>
    /// <param name="scaleX">The scale of widths.</param>
    /// <param name="scaleY">The scale of heights.</param>
    /// <param name="cuts">Whether a child is at most as large as the container; a container that scales both directions scales the full size instead.</param>
    /// <param name="isRow">Whether the children stand in a row, or below each other; a line cuts them only across its direction.</param>
    internal (double Width, double Height) SizeOf(LayoutItem child, LayoutSlot slot, double scaleX, double scaleY, bool cuts = true, bool? isRow = null)
    {
        // Members of a group with equal sizes get the size of the first when the container has to scale.
        bool isScaled = scaleX != 1 || scaleY != 1;
        LayoutItem container = child.Parent!;
        (double width, double height) = GetSize(isScaled ? Lead(child, ConstraintType.Width) : child, container, slot, scaleX, scaleY, cuts, isRow);
        if (isScaled && Lead(child, ConstraintType.Height) is var leader && leader != Lead(child, ConstraintType.Width))
        {
            height = GetSize(leader, container, slot, scaleX, scaleY, cuts, isRow).Height;
        }

        (child.ScaleX, child.ScaleY) = (container.ScaleX * scaleX, container.ScaleY * scaleY);
        (width, height) = (width * child.Led.X, height * child.Led.Y);
        child.Flowed = (width, height);
        return CustomPlacementApplier.Resize(child, width, height, scaleX, scaleY);
    }

    // Space keeps its own part of the flow when it shares a length with the shapes beside it.
    private LayoutItem Lead(LayoutItem child, ConstraintType type)
    {
        return SpaceAlgorithm.IsGap(child) ? child : solver.GetLeader(child, type);
    }

    /// <summary>
    /// Gets the scale of a length that an item above the container declares: the constraint knows the size before the containers between them shrank, and what is in
    /// a container shrinks with it. A length that the container itself declares follows its smaller size already, and one from a font size follows the smaller text.
    /// </summary>
    internal double GetInheritedScale(LayoutItem child, LayoutItem container, ConstraintType type, bool isWidth)
    {
        return (isWidth ? container.ScaleX : container.ScaleY) is var scale && scale != 1
            && solver.Store.FindAssignment(child, type) is { Declarer: var declarer, Constraint.ReferenceType: var reference }
            && !ConstraintSolver.IsFontSize(reference) && declarer != container && declarer.Depth < container.Depth
            && (isWidth ? declarer.ScaleX : declarer.ScaleY) is > 0 and var known ? scale / known : 1;
    }

    private (double Width, double Height) GetSize(LayoutItem child, LayoutItem container, LayoutSlot slot, double scaleX, double scaleY, bool cuts, bool? isRow)
    {
        // A row is too long, not its children: they shrink from their full widths (Windows 16.0.20729).
        bool cutsWidth = cuts && isRow != true;
        bool cutsHeight = cuts && isRow != false;
        double full = solver.Get(child, ConstraintType.Width) * GetInheritedScale(child, container, ConstraintType.Width, isWidth: true);
        full = cutsWidth ? Cut(full, slot.Width) : full;
        double inherited = GetInheritedScale(child, container, ConstraintType.Height, isWidth: false);

        // In a row that shrinks, a height that is equal to the width of a shape beside it shrinks like that width (Windows 16.0.20729, Alternating Process).
        scaleY = inherited * (isRow == true && solver.FollowsSibling(child, ConstraintType.Height, ConstraintType.Width) ? scaleX : scaleY);
        double width = full * scaleX;
        double height = HeightFor(child, full);
        if (scaleX != 1 || scaleY != 1)
        {
            // A height that follows the width of the child itself is scaled with it already.
            double scaled = HeightFor(child, width);
            bool followsWidth = Math.Abs(scaled - height) > Tolerance;
            double whole = height;
            height = followsWidth ? scaled : height * scaleY;

            // So is a width that follows the height, where only heights are scaled.
            if (scaleX == 1 && !followsWidth && WidthFor(child, whole) is var own && WidthFor(child, height) is var following && Math.Abs(following - own) > Tolerance)
            {
                width = cutsWidth ? Cut(following, slot.Width) : following;
            }
        }

        return (width, cutsHeight ? Cut(height, slot.Height) : height);
    }

    /// <summary>Lays children out so that they fit: first as they are, then after the rules of the container, and then at the largest scale.</summary>
    /// <param name="item">The container.</param>
    /// <param name="slot">Its box.</param>
    /// <param name="place">Places the children.</param>
    internal LayoutBlock Flow<TPlacer>(LayoutItem item, LayoutSlot slot, TPlacer place)
        where TPlacer : struct, IPlacer
    {
        PoolMark mark = Pool.Mark();
        RuleApplier.Reset(this, item);
        bool hasRules = RuleApplier.HasRulesForContent(item);
        LayoutBlock block = SharedSizeGroups.Arrange(this, item, place, 1, slot.Probe && !hasRules);
        if (hasRules && !block.AllFits)
        {
            block = RuleApplier.Apply(this, item, block, place);
        }

        bool isColumn = item is { Algorithm: AlgorithmType.Linear, Parent.Algorithm: AlgorithmType.Linear } && !Reversal.OfLinear(item, DiagramLinearDirection.FromLeft).IsRow;
        bool isWhole = item.ScaleX == 1 && item.ScaleY == 1;
        item.WholeScale = isColumn && isWhole && block.Fits ? 1 : item.WholeScale;
        if (isColumn && !isWhole && item.WholeScale < 1 && HasFlatItem(item) && block.Fits && !slot.Unscaled)
        {
            // The item is lower now and all would fit, but the column keeps the scale that it needed at its full width (Windows 16.0.20729).
            Pool.Release(mark);
            block = SharedSizeGroups.Arrange(this, item, place, item.WholeScale, slot.Probe);
            block.IsScaled = true;
            return block;
        }

        if (block.Fits || slot.Unscaled)
        {
            Trace?.FrameFit(item, (double?)null);
            return block;
        }

        // At least one half, so that nothing disappears when even the smallest scale does not fit.
        (double low, double high) = (0, 1);
        int steps = item.Algorithm is AlgorithmType.HierarchyRoot or AlgorithmType.HierarchyChild ? HierarchyScaleSteps : ScaleSteps;
        bool isInner = _isSearching;
        _isSearching = true;
        bool isMeasured = isInner && item.Algorithm == AlgorithmType.Linear;
        (double scale, double slack) known = (1, block.Slack);
        double room = Reversal.OfLinear(item, DiagramLinearDirection.FromLeft).IsRow ? slot.Width : slot.Height;
        double guess = isMeasured ? (room - (EnoughSlack / 2)) / (room - known.slack) : 0;
        for (int i = 0; i < steps && !solver.IsExhausted; i++)
        {
            double middle = guess > low && guess < high ? guess : (low + high) / 2;
            guess = 0;
            Pool.Release(mark);
            Searching?.Invoke(item, i);
            block = SharedSizeGroups.Arrange(this, item, place, middle, probe: true);
            if (isMeasured)
            {
                // The length of a line follows its scale, so two layouts say where it fits. Lines in lines would each search in full otherwise.
                double slope = (known.slack - block.Slack) / (known.scale - middle);
                guess = middle + (((EnoughSlack / 2) - block.Slack) / slope);
                known = (middle, block.Slack);
            }

            if (!block.Fits)
            {
                high = middle;
                continue;
            }

            low = middle;
            if (block.Slack <= EnoughSlack)
            {
                break;
            }
        }

        _isSearching = isInner;
        double scale = low > 0 ? low : high;
        if ((!slot.Probe && !isMeasured) || scale != low || !block.Fits)
        {
            Pool.Release(mark);
            block = SharedSizeGroups.Arrange(this, item, place, scale, slot.Probe);
        }

        item.WholeScale = isColumn && isWhole ? scale : item.WholeScale;
        block.IsScaled = true;
        Trace?.FrameFit(item, (double?)scale);
        return block;
    }

    // Whether an item of a line says itself that it is at most a part of its width high.
    private bool HasFlatItem(LayoutItem item)
    {
        foreach (LayoutItem child in item.Children)
        {
            if (solver.IsFlat(child, child))
            {
                return true;
            }
        }

        return false;
    }

    private LayoutBlock ArrangeContainer(LayoutItem item, LayoutSlot slot)
    {
        foreach (LayoutItem child in item.Children)
        {
            (child.ScaleX, child.ScaleY) = (item.ScaleX, item.ScaleY);
        }

        switch (item.Algorithm)
        {
            case AlgorithmType.Linear:
                return LinearAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Snake:
                return SnakeAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Cycle:
                return CycleAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Pyramid:
                return PyramidAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.HierarchyChild or AlgorithmType.HierarchyRoot:
                return HierarchyChildAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Unknown:
                Approximated = true;
                return CompositeAlgorithm.Arrange(this, item, slot);
            default:
                return CompositeAlgorithm.Arrange(this, item, slot);
        }
    }

    private LayoutBlock ArrangeLeaf(LayoutItem item, LayoutSlot slot)
    {
        if (item.Algorithm != AlgorithmType.Text || item.Instance.PresentationOf.Count == 0 || slot.Probe)
        {
            return Pool.Block(item, 0, 0, slot.Width, slot.Height, ArrangeInside(item, slot.Width, slot.Height));
        }

        (double width, double height, double overflow, double greatestWidth, bool grewWider, double askedWidth) = TextFitter.Fit(this, item, slot);
        LayoutBlock block = Pool.Block(item, 0, 0, width, height, ArrangeInside(item, width, height));
        block.OverflowPt = overflow;
        block.PrimaryPt = solver.Get(item, ConstraintType.PrimaryFontSize);
        block.SecondaryPt = solver.Get(item, ConstraintType.SecondaryFontSize);
        block.Margins = text.GetMargins(item);
        block.GrewHigher = height > slot.Height + Tolerance;
        block.GrewWider = grewWider;
        block.GreatestWidth = greatestWidth;
        block.AskedWidth = askedWidth;
        return block;
    }

    /// <summary>Lays out what a leaf contains, such as the text of a connector: it has the box of the leaf.</summary>
    internal IReadOnlyList<PlacedBlock> ArrangeInside(LayoutItem item, double width, double height)
    {
        if (item.Children.Count == 0)
        {
            return [];
        }

        List<PlacedBlock> inside = Pool.Placed(item.Children.Count);
        foreach (LayoutItem child in item.Children)
        {
            inside.Add(new PlacedBlock(Arrange(child, new LayoutSlot(width, height, width, height)), 0, 0));
        }

        return inside;
    }

    /// <summary>Gets the height that a child has with a width; one that does not follow the width stays as it is.</summary>
    internal double HeightAt(LayoutItem child, double width, double height)
    {
        double followed = HeightFor(child, width);
        return Math.Abs(HeightFor(child, width * 2) - followed) > Tolerance ? followed : height;
    }

    private double HeightFor(LayoutItem child, double width)
    {
        (double givenWidth, double givenHeight) = (child.GivenWidth, child.GivenHeight);
        solver.Give(child, width, givenHeight);
        double height = solver.Get(child, ConstraintType.Height);
        solver.Give(child, givenWidth, givenHeight);
        return height;
    }

    private double WidthFor(LayoutItem child, double height)
    {
        (double givenWidth, double givenHeight) = (child.GivenWidth, child.GivenHeight);
        solver.Give(child, givenWidth, height);
        double width = solver.Get(child, ConstraintType.Width);
        solver.Give(child, givenWidth, givenHeight);
        return width;
    }

    // Only space can be negative; it makes its neighbors overlap.
    private static double Cut(double value, double available)
    {
        return Math.Min(value, Math.Max(0, available));
    }
}
