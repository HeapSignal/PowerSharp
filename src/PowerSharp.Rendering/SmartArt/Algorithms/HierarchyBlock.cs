// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>What the items of one hierarchy share while it is laid out: everything has the same scale.</summary>
/// <param name="Pass">The layout.</param>
/// <param name="Slot">The box of the outermost item.</param>
/// <param name="Scale">The scale of all sizes and distances.</param>
/// <param name="Probe">Whether only the sizes matter.</param>
internal readonly record struct HierarchyScale(LayoutPass Pass, LayoutSlot Slot, double Scale, bool Probe)
{
    /// <summary>Gets a distance at the scale.</summary>
    internal double Get(LayoutItem item, PowerSharp.SmartArt.ConstraintType type)
    {
        return Pass.Solver.Get(item, type) * Scale;
    }

    /// <summary>Lays out an item that is no part of the hierarchy algorithms, such as the box of a node.</summary>
    internal LayoutBlock Arrange(LayoutItem item)
    {
        (double width, double height) = Pass.SizeOf(item, Slot, Scale, Scale, cuts: false);
        (width, height) = (Math.Max(0, width), Math.Max(0, height));
        if (item.Algorithm != AlgorithmType.Composite)
        {
            return Probe && !item.FollowsText ? Pass.Pool.Block(item, 0, 0, width, height) : Pass.Arrange(item, new LayoutSlot(width, height, width, height, Probe));
        }

        if (Scale < 1 && item.ContentSize is { } content)
        {
            // A tree shrinks from the size that content which was too large for its box had at first (Windows 16.0.20729, Name and Title Organizational Chart).
            (width, height) = (Math.Min(width, content.Width * Scale), Math.Min(height, content.Height * Scale));
        }

        LayoutBlock block = Probe && !item.FollowsText ? Pass.Pool.Block(item, 0, 0, width, height) : Pass.Arrange(item, new LayoutSlot(width, height, width, height, Probe));
        if (Scale == 1)
        {
            item.ContentSize = (block.Squeeze.X < 1 ? block.Width : double.PositiveInfinity, block.Squeeze.Y < 1 ? block.Height : double.PositiveInfinity);
        }

        return block;
    }
}

/// <summary>A part of a hierarchy after its layout, in coordinates of its own.</summary>
internal sealed class HierarchyBlock
{
    internal LayoutItem Item { get; private set; } = null!;

    /// <summary>Gets the children. Connectors have no place until the root that they start from has one.</summary>
    internal List<PlacedBlock> Children { get; private set; } = [];

    /// <summary>Gets the rectangle around all boxes.</summary>
    internal BlockBounds Bounds { get; private set; }

    internal HierarchyOutline Outline { get; private set; } = HierarchyOutline.Empty;

    /// <summary>Gets the place of the root box of a unit, or of the item itself.</summary>
    internal BlockBounds Root { get; set; }

    /// <summary>Gets the item whose box is <see cref="Root"/>.</summary>
    internal LayoutItem RootItem { get; set; } = null!;

    /// <summary>Gets the units of a child block in the order of the presentation tree.</summary>
    internal IReadOnlyList<HierarchyUnit> Units { get; set; } = [];

    /// <summary>Gets the point above which a root is centered: the middle between the first and the last root, or that between two columns.</summary>
    internal (double X, double Y) Axis { get; set; }

    /// <summary>Gets which coordinates of <see cref="Axis"/> are the middle between two columns or rows.</summary>
    internal (bool X, bool Y) HasPairs { get; set; }

    /// <summary>Makes the block of an item that is no unit with children.</summary>
    internal static HierarchyBlock Of(LayoutPass pass, LayoutBlock block)
    {
        var bounds = new BlockBounds(block.X, block.Y, block.X + block.Width, block.Y + block.Height);
        List<PlacedBlock> children = pass.Pool.Placed(1);
        children.Add(new PlacedBlock(block, 0, 0));
        HierarchyOutline outline = pass.Pool.Outline();
        outline.Add(bounds);
        HierarchyBlock part = pass.Pool.Part(block.Item, children, bounds, outline);
        (part.Root, part.RootItem) = (bounds, block.Item);
        return part;
    }

    /// <summary>Makes a part new again: only what the arguments say is known of it (<see cref="LayoutPool"/>).</summary>
    internal HierarchyBlock Set(LayoutItem item, List<PlacedBlock> children, BlockBounds bounds, HierarchyOutline outline)
    {
        (Item, Children, Bounds, Outline) = (item, children, bounds, outline);
        (Root, RootItem, Units, Axis, HasPairs) = (default, null!, [], default, default);
        return this;
    }

    /// <summary>Makes the block of the item for the layout.</summary>
    internal LayoutBlock ToBlock(LayoutPass pass)
    {
        return Children.Count == 1 && Children[0].Block.Item == Item
            ? Children[0].Block
            : pass.Pool.Block(Item, Bounds.Left, Bounds.Top, Bounds.Width, Bounds.Height, Children);
    }

    internal static BlockBounds Union(BlockBounds one, BlockBounds other)
    {
        return new BlockBounds(Math.Min(one.Left, other.Left), Math.Min(one.Top, other.Top), Math.Max(one.Right, other.Right), Math.Max(one.Bottom, other.Bottom));
    }

    internal static BlockBounds Move(BlockBounds bounds, double x, double y)
    {
        return new BlockBounds(bounds.Left + x, bounds.Top + y, bounds.Right + x, bounds.Bottom + y);
    }
}

/// <summary>A subtree in the block of the children of its parent.</summary>
/// <param name="Block">The subtree.</param>
/// <param name="X">How far it was moved.</param>
/// <param name="Y">How far it was moved.</param>
internal readonly record struct HierarchyUnit(HierarchyBlock Block, double X, double Y)
{
    internal BlockBounds Root => HierarchyBlock.Move(Block.Root, X, Y);

    internal BlockBounds Bounds => HierarchyBlock.Move(Block.Bounds, X, Y);
}

/// <summary>
/// How far the boxes of a subtree reach at every height and at every width. It lets a subtree stand under the edge of its neighbor, and takes less work than the
/// comparison of every box with every other one.
/// </summary>
internal sealed class HierarchyOutline
{
    private const double Tolerance = 1e-6;

    private readonly List<Part> _rows = [];
    private readonly List<Part> _columns = [];
    private readonly Scratch _scratch;

    /// <summary>Makes an outline without a box.</summary>
    /// <param name="scratch">The memory for joining, which all outlines of a layout share.</param>
    internal HierarchyOutline(Scratch scratch)
    {
        _scratch = scratch;
    }

    /// <summary>Gets the outline of nothing. Nobody adds to it.</summary>
    internal static HierarchyOutline Empty { get; } = Create();

    internal static HierarchyOutline Create()
    {
        return new HierarchyOutline(new Scratch());
    }

    internal static HierarchyOutline Of(BlockBounds box)
    {
        HierarchyOutline outline = Create();
        outline.Add(box);
        return outline;
    }

    /// <summary>Takes everything out of the outline.</summary>
    internal void Clear()
    {
        _rows.Clear();
        _columns.Clear();
    }

    /// <summary>Adds a box to an outline without anything in it.</summary>
    internal void Add(BlockBounds box)
    {
        if (box.Width > 0 && box.Height > 0)
        {
            _rows.Add(new Part(box.Top, box.Bottom, box.Left, box.Right));
            _columns.Add(new Part(box.Left, box.Right, box.Top, box.Bottom));
        }
    }

    /// <summary>Joins a moved outline into this one, which only its owner may do. It takes memory for the parts that the other one touches, not for all, so that a line of many subtrees takes memory in proportion to them (NFR-SMA-007).</summary>
    internal void Add(HierarchyOutline other, double x, double y)
    {
        Add(_rows, other._rows, y, x);
        Add(_columns, other._columns, x, y);
    }

    /// <summary>Gets how far another outline has to move so that it begins after this one: to the right or down, or to the left or up when it is reversed.</summary>
    /// <param name="next">The other outline.</param>
    /// <param name="isRow">Whether it moves to the side.</param>
    /// <param name="isReversed">Whether it moves to the left or up.</param>
    /// <param name="shift">How far it is already moved across.</param>
    /// <param name="gap">The distance between boxes that overlap across.</param>
    /// <returns>The distance, or <see langword="null"/> when no boxes stand side by side.</returns>
    internal double? FindOffset(HierarchyOutline next, bool isRow, bool isReversed, double shift, double gap)
    {
        List<Part> one = isRow ? _rows : _columns;
        List<Part> other = isRow ? next._rows : next._columns;
        double? offset = null;
        for (int i = 0, j = 0; i < one.Count && j < other.Count;)
        {
            Part first = one[i];
            Part second = other[j];
            if (Math.Min(first.To, second.To + shift) - Math.Max(first.From, second.From + shift) > Tolerance)
            {
                double needed = isReversed ? first.Least - second.Most - gap : first.Most - second.Least + gap;
                offset = offset is not { } known ? needed : isReversed ? Math.Min(known, needed) : Math.Max(known, needed);
            }

            if (first.To < second.To + shift)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return offset;
    }

    private void Add(List<Part> all, List<Part> other, double shift, double move)
    {
        if (other.Count == 0)
        {
            return;
        }

        // The parts are in order and do not overlap. Those that only touch count too, because equal ones become one part.
        (double begin, double end) = (other[0].From + shift, other[^1].To + shift);
        int first = 0;
        while (first < all.Count && all[first].To < begin)
        {
            first++;
        }

        int count = 0;
        while (first + count < all.Count && all[first + count].From <= end)
        {
            count++;
        }

        Join(CollectionsMarshal.AsSpan(all).Slice(first, count), other, shift, move);
        all.RemoveRange(first, count);
        all.InsertRange(first, _scratch.Joined);
    }

    private void Join(ReadOnlySpan<Part> one, List<Part> other, double shift, double move)
    {
        List<Part> moved = _scratch.Moved;
        List<double> edges = _scratch.Edges;
        List<Part> joined = _scratch.Joined;
        moved.Clear();
        edges.Clear();
        joined.Clear();
        foreach (Part part in one)
        {
            edges.Add(part.From);
            edges.Add(part.To);
        }

        foreach (Part part in other)
        {
            moved.Add(new Part(part.From + shift, part.To + shift, part.Least + move, part.Most + move));
            edges.Add(moved[^1].From);
            edges.Add(moved[^1].To);
        }

        edges.Sort();
        (int i, int j) = (0, 0);
        for (int k = 1; k < edges.Count; k++)
        {
            (double from, double to) = (edges[k - 1], edges[k]);
            if (to - from <= 0)
            {
                continue;
            }

            double middle = (from + to) / 2;
            while (i < one.Length && one[i].To < middle)
            {
                i++;
            }

            while (j < moved.Count && moved[j].To < middle)
            {
                j++;
            }

            bool hasOne = i < one.Length && one[i].From <= middle;
            bool hasOther = j < moved.Count && moved[j].From <= middle;
            if (!hasOne && !hasOther)
            {
                continue;
            }

            double least = Math.Min(hasOne ? one[i].Least : double.PositiveInfinity, hasOther ? moved[j].Least : double.PositiveInfinity);
            double most = Math.Max(hasOne ? one[i].Most : double.NegativeInfinity, hasOther ? moved[j].Most : double.NegativeInfinity);
            if (joined.Count > 0 && joined[^1] is var last && last.To == from && last.Least == least && last.Most == most)
            {
                joined[^1] = last with { To = to };
            }
            else
            {
                joined.Add(new Part(from, to, least, most));
            }
        }
    }

    // Between two places across, the first and the last place that a box covers.
    internal readonly record struct Part(double From, double To, double Least, double Most);

    /// <summary>What <see cref="Join"/> needs for a moment: an outline moved to its place, the places where something begins or ends, and the result.</summary>
    internal sealed class Scratch
    {
        internal List<Part> Moved { get; } = [];

        internal List<double> Edges { get; } = [];

        internal List<Part> Joined { get; } = [];
    }
}
