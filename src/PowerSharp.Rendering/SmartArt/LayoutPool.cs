// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.TextFit;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>The blocks and lists of one layout (NFR-SMA-007).</summary>
/// <remarks>
/// A container lays its content out again and again until it finds a scale or the values of its rules. What one try made is of no use for the next one, which takes the same objects again. A search
/// is always inside of another one or beside it, so a stack of marks is enough: <see cref="Mark"/> before the first try, <see cref="Release"/> before each further one.
/// </remarks>
internal sealed class LayoutPool
{
    private readonly Shelf<LayoutBlock> _blocks = new();
    private readonly Shelf<List<PlacedBlock>> _placed = new();
    private readonly Shelf<List<LayoutBlock>> _lists = new();
    private readonly Shelf<List<double>> _numbers = new();
    private readonly Shelf<List<(double, double)>> _points = new();
    private readonly Shelf<HierarchyBlock> _parts = new();
    private readonly Shelf<HierarchyOutline> _outlines = new();
    private readonly HierarchyOutline.Scratch _scratch = new();
    private readonly Shelf<List<HierarchyBlock>> _partLists = new();
    private readonly Shelf<List<HierarchyUnit>> _units = new();
    private readonly Shelf<Dictionary<LayoutItem, LayoutBlock>> _maps = new();
    private readonly Shelf<List<SnakeLine>> _lines = new();

    /// <summary>Gets what has been taken so far.</summary>
    internal PoolMark Mark()
    {
        return new PoolMark(_blocks.Used, _placed.Used, _lists.Used, _numbers.Used, _points.Used, _parts.Used, _outlines.Used, _partLists.Used, _units.Used, _maps.Used, _lines.Used);
    }

    /// <summary>Gives back all that was taken since a mark. Nobody may use it any longer.</summary>
    internal void Release(PoolMark mark)
    {
        (_blocks.Used, _placed.Used, _lists.Used, _numbers.Used, _points.Used) = (mark.Blocks, mark.Placed, mark.Lists, mark.Numbers, mark.Points);
        (_parts.Used, _outlines.Used, _partLists.Used, _units.Used, _maps.Used, _lines.Used) = (mark.Parts, mark.Outlines, mark.PartLists, mark.Units, mark.Maps, mark.Lines);
    }

    /// <summary>Takes a block.</summary>
    internal LayoutBlock Block(LayoutItem item, double x, double y, double width, double height, IReadOnlyList<PlacedBlock>? children = null)
    {
        return _blocks.TryTake(out LayoutBlock? block) ? block.Set(item, x, y, width, height, children) : _blocks.Add(new LayoutBlock(item, x, y, width, height, children));
    }

    /// <summary>Takes a list of placed blocks.</summary>
    internal List<PlacedBlock> Placed(int capacity)
    {
        return Empty(_placed, capacity);
    }

    /// <summary>Takes a list of blocks.</summary>
    internal List<LayoutBlock> Blocks(int capacity)
    {
        return Empty(_lists, capacity);
    }

    /// <summary>Takes a list with a number of zeros.</summary>
    internal List<double> Numbers(int count)
    {
        List<double> numbers = Empty(_numbers, count);
        CollectionsMarshal.SetCount(numbers, count);
        CollectionsMarshal.AsSpan(numbers).Clear();
        return numbers;
    }

    /// <summary>Takes a list of pairs of numbers.</summary>
    internal List<(double, double)> Points(int capacity)
    {
        return Empty(_points, capacity);
    }

    /// <summary>Takes a part of a hierarchy.</summary>
    internal HierarchyBlock Part(LayoutItem item, List<PlacedBlock> children, BlockBounds bounds, HierarchyOutline outline)
    {
        HierarchyBlock part = _parts.TryTake(out HierarchyBlock? known) ? known : _parts.Add(new HierarchyBlock());
        return part.Set(item, children, bounds, outline);
    }

    /// <summary>Takes an outline without a box.</summary>
    internal HierarchyOutline Outline()
    {
        if (_outlines.TryTake(out HierarchyOutline? outline))
        {
            outline.Clear();
            return outline;
        }

        return _outlines.Add(new HierarchyOutline(_scratch));
    }

    /// <summary>Takes a list of parts of a hierarchy.</summary>
    internal List<HierarchyBlock> Parts(int capacity)
    {
        return Empty(_partLists, capacity);
    }

    /// <summary>Takes a list of placed parts of a hierarchy.</summary>
    internal List<HierarchyUnit> Units(int capacity)
    {
        return Empty(_units, capacity);
    }

    /// <summary>Takes a list of lines.</summary>
    internal List<SnakeLine> Lines(int capacity)
    {
        return Empty(_lines, capacity);
    }

    /// <summary>Takes a map from items to their blocks.</summary>
    internal Dictionary<LayoutItem, LayoutBlock> Map()
    {
        if (_maps.TryTake(out Dictionary<LayoutItem, LayoutBlock>? map))
        {
            map.Clear();
            return map;
        }

        return _maps.Add([]);
    }

    private static List<T> Empty<T>(Shelf<List<T>> shelf, int capacity)
    {
        if (shelf.TryTake(out List<T>? list))
        {
            list.Clear();
            _ = list.EnsureCapacity(capacity);
            return list;
        }

        return shelf.Add(new List<T>(capacity));
    }

    /// <summary>Objects of one kind; those from <see cref="Used"/> on are free.</summary>
    private sealed class Shelf<T>
        where T : class
    {
        private readonly List<T> _all = [];

        internal int Used { get; set; }

        internal bool TryTake([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? free)
        {
            free = Used < _all.Count ? _all[Used++] : null;
            return free is not null;
        }

        internal T Add(T made)
        {
            _all.Add(made);
            Used++;
            return made;
        }
    }
}

/// <summary>How much of each kind a <see cref="LayoutPool"/> has given out.</summary>
internal readonly record struct PoolMark(int Blocks, int Placed, int Lists, int Numbers, int Points, int Parts, int Outlines, int PartLists, int Units, int Maps, int Lines);

/// <summary>What a layout can take over from an earlier one of the same diagram: its blocks and lists, and what it measured of the texts.</summary>
internal sealed class LayoutBuffers
{
    private readonly LayoutPool _pool = new();

    internal MeasuredTexts Texts { get; } = new();

    /// <summary>Gets the pool with everything given back.</summary>
    internal LayoutPool TakePool()
    {
        _pool.Release(default);
        return _pool;
    }
}
