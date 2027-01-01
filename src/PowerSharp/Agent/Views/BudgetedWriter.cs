// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Cuts a view down to a token budget (spec 38 section 5.3, FR-AIX-012): first the outline of every slide, then the content of the slides in turn,
/// one node at a time, which cuts text at paragraph boundaries and tables at rows. A node that lost something says so with <c>truncated</c>.
/// </summary>
internal static class BudgetedWriter
{
    // The tokens of the field name and the punctuation that join a node to its parent.
    private const int JoinCost = 4;

    /// <summary>Returns a tree whose whole view, the JSON of what <paramref name="view"/> makes of it, fits the budget when its outline allows.</summary>
    internal static DeckViewNode Fit(DeckViewNode deck, int maxTokens, ITokenEstimator estimator, IReadOnlyList<string>? omissionOrder, Func<DeckViewNode, DeckView> view)
    {
        using var counter = new JsonTokenCounter(estimator);
        if (Fits(deck))
        {
            return deck;
        }

        // The details of animations give way before any text; effectCount and transition stay (spec 20 FR-ANI-903).
        foreach (string name in (string[])["animation", "appearsAtStep", "hiddenAtStep", .. omissionOrder ?? []])
        {
            // A tree that stays as it is does not fit either.
            if (IsUnchangedWithout(deck, name))
            {
                continue;
            }

            deck = Without(deck, name);
            if (Fits(deck))
            {
                return deck;
            }
        }

        // The parts are estimated one by one, which can be off by the joints; the target drops by what was too much until the whole fits.
        int target = maxTokens - counter.Count(view(new DeckViewNode(deck.Ref, [])));
        var root = Item.Tree(deck);
        while (true)
        {
            DeckViewNode cut = Cut(root, target, counter);
            int excess = counter.Count(view(cut)) - maxTokens;
            if (excess <= 0 || target <= 0)
            {
                return cut;
            }

            target -= excess;
            root.Reset();
        }

        bool Fits(DeckViewNode tree)
        {
            return counter.Count(view(tree)) <= maxTokens;
        }
    }

    private static DeckViewNode Cut(Item root, int budget, JsonTokenCounter counter)
    {
        long left = budget;
        var slides = new List<Item>();
        var others = new List<(Item Item, int Cost)>();
        root.Full = root.Kept = true;
        left -= ValuesCost(root);
        foreach (Item child in root.Children)
        {
            if (child.Under!.Name == "slides")
            {
                slides.Add(child);
            }
            else
            {
                others.AddRange(child.PreOrder().Select(item => (item, ValuesCost(item))));
            }
        }

        // What stands beside the slides, such as the layouts in full detail, is whole unless it takes the room of the outlines: then it gets what they
        // leave, but at least half.
        long share = left;
        if (others.Sum(static other => (long)other.Cost) > left / 2)
        {
            share = Math.Max(left / 2, left - slides.Sum(slide => (long)OutlineCost(slide)));
        }

        foreach ((Item item, int cost) in others)
        {
            if (cost <= share && item.Parent!.Kept)
            {
                item.Full = item.Kept = true;
                share -= cost;
                left -= cost;
            }
        }

        // The outlines of the slides come first, in order.
        foreach (Item slide in slides)
        {
            int cost = OutlineCost(slide);
            if (cost > left)
            {
                break;
            }

            slide.Kept = true;
            left -= cost;
        }

        // Then each slide in turn gets its next node, until it has all or the next one does not fit.
        var queues = new List<Queue<Item>>();
        foreach (Item slide in slides.Where(static slide => slide.Kept))
        {
            queues.Add(new Queue<Item>(slide.GroupChildrenLast()));
        }

        var tables = new List<Item>();
        bool progress = true;
        while (progress)
        {
            progress = false;
            foreach (Queue<Item> queue in queues)
            {
                if (!queue.TryPeek(out Item? next))
                {
                    continue;
                }

                // A slide is there with its outline; its turn completes its fields.
                int cost = next.Kept ? ValuesCost(next) - OutlineCost(next) : ValuesCost(next);
                // A table that is larger than the share of its slide waits: it can give up rows, which other nodes cannot (FR-TBL-432).
                if (TableViewContributor.RowsOf(next.Source) > 1 && cost > left / (tables.Count + queues.Count(static other => other.Count > 0)))
                {
                    tables.Add(queue.Dequeue());
                    progress = true;
                    continue;
                }

                if (cost > left)
                {
                    queue.Clear();
                    continue;
                }

                _ = queue.Dequeue();
                next.Full = next.Kept = true;
                left -= cost;
                progress = true;
            }
        }

        // The tables that waited share what is left.
        for (int i = 0; i < tables.Count; i++)
        {
            left -= Shorten(tables[i], left / (tables.Count - i));
        }

        return root.Build();

        // Keeps as many of the first rows of a table as a number of tokens allows, and nothing of it without room for one row; returns what the node costs.
        int Shorten(Item item, long room)
        {
            int whole = ValuesCost(item);
            if (whole <= room)
            {
                item.Full = item.Kept = true;
                return whole;
            }

            int fits = 0;
            int tooMany = TableViewContributor.RowsOf(item.Source);
            while (fits + 1 < tooMany)
            {
                int middle = fits + ((tooMany - fits) / 2);
                if (Cost(TableViewContributor.WithRows(item.Source, middle), static _ => true) <= room)
                {
                    fits = middle;
                }
                else
                {
                    tooMany = middle;
                }
            }

            if (fits == 0)
            {
                return 0;
            }

            item.Shorten(TableViewContributor.WithRows(item.Source, fits));
            return ValuesCost(item);
        }

        // A node costs the same in each round, so it is written once.
        int ValuesCost(Item item)
        {
            return item.ValuesCost ??= Cost(item.Source, static _ => true);
        }

        int OutlineCost(Item item)
        {
            return item.OutlineCost ??= Cost(item.Source, static field => field.Level == DetailLevel.Outline);
        }

        int Cost(DeckViewNode node, Func<DeckViewField, bool> includes)
        {
            return counter.Count(node, field => !field.HoldsNodes && includes(field)) + JoinCost;
        }
    }

    // Whether Without returns an equal tree: no node has the field, and each has its parts in the order in which Item.Build puts them, its values, then that it is cut, then its nodes.
    private static bool IsUnchangedWithout(DeckViewNode deck, string name)
    {
        var pending = new Stack<DeckViewNode>();
        pending.Push(deck);
        while (pending.TryPop(out DeckViewNode? node))
        {
            int last = 0;
            foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
            {
                int part = field.HoldsNodes ? 2 : ReferenceEquals(field, DeckViewField.Truncated) ? 1 : 0;
                if (part < last || field.Name == name)
                {
                    return false;
                }

                last = part;
                if (!field.HoldsNodes)
                {
                    continue;
                }

                foreach (DeckViewValue child in value.Kind == DeckViewValueKind.Node ? [value] : value.AsArray())
                {
                    pending.Push(child.AsNode());
                }
            }
        }

        return true;
    }

    // The tree without the fields of one name; a node that had one says that it is cut.
    private static DeckViewNode Without(DeckViewNode deck, string name)
    {
        var root = Item.Tree(deck);
        foreach (Item item in root.PreOrder())
        {
            item.Kept = item.Parent is null || item.Under!.Name != name;
            item.Full = true;
            item.Omitted = name;
        }

        root.Kept = root.Full = true;
        root.Omitted = name;
        return root.Build();
    }

    private sealed class Item
    {
        private readonly DeckViewNode _whole;
        private bool _isShortened;
        private DeckViewNode? _built;

        private Item(DeckViewNode source, Item? parent, DeckViewField? under)
        {
            _whole = source;
            Source = source;
            Parent = parent;
            Under = under;
        }

        internal DeckViewNode Source { get; private set; }

        internal Item? Parent { get; }

        internal DeckViewField? Under { get; }

        internal List<Item> Children { get; } = [];

        // Whether the node is in the result at all, and whether it has all of its value fields or only its outline.
        internal bool Kept { get; set; }

        internal bool Full { get; set; }

        internal string? Omitted { get; set; }

        // What the value fields of the node and those of its outline cost, once they are counted.
        internal int? ValuesCost { get; set; }

        internal int? OutlineCost { get; set; }

        // Without recursion: the depth of a tree of grouped shapes is the file's choice.
        internal static Item Tree(DeckViewNode deck)
        {
            var root = new Item(deck, null, null);
            var pending = new Stack<Item>();
            pending.Push(root);
            while (pending.TryPop(out Item? item))
            {
                foreach ((DeckViewField field, DeckViewValue value) in item.Source.Fields)
                {
                    if (!field.HoldsNodes)
                    {
                        continue;
                    }

                    foreach (DeckViewValue child in value.Kind == DeckViewValueKind.Node ? [value] : value.AsArray())
                    {
                        var added = new Item(child.AsNode(), item, field);
                        item.Children.Add(added);
                        pending.Push(added);
                    }
                }
            }

            return root;
        }

        // Takes back what was decided about the nodes, for another round.
        internal void Reset()
        {
            foreach (Item item in PreOrder())
            {
                item.Full = item.Kept = false;
                if (item._isShortened)
                {
                    item._isShortened = false;
                    item.Source = item._whole;
                    item.ValuesCost = null;
                }
            }
        }

        internal IEnumerable<Item> PreOrder()
        {
            var pending = new Stack<Item>();
            pending.Push(this);
            while (pending.TryPop(out Item? item))
            {
                yield return item;
                for (int i = item.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push(item.Children[i]);
                }
            }
        }

        // The order in which the nodes of a slide are taken: the shapes of a group come after everything that is not inside one, so that a budget drops
        // them before top-level shapes (spec 09 FR-SHP-443). Nested groups come after their parents' shapes in the same way.
        internal IEnumerable<Item> GroupChildrenLast()
        {
            var waiting = new Queue<Item>();
            waiting.Enqueue(this);
            var pending = new Stack<Item>();
            while (waiting.TryDequeue(out Item? start))
            {
                pending.Push(start);
                while (pending.TryPop(out Item? item))
                {
                    yield return item;
                    for (int i = item.Children.Count - 1; i >= 0; i--)
                    {
                        if (!ReferenceEquals(item.Children[i].Under, ContentContributor.ShapeChildren))
                        {
                            pending.Push(item.Children[i]);
                        }
                    }

                    foreach (Item child in item.Children)
                    {
                        if (ReferenceEquals(child.Under, ContentContributor.ShapeChildren))
                        {
                            waiting.Enqueue(child);
                        }
                    }
                }
            }
        }

        // Takes a node with less in its value fields, which says that it is cut.
        internal void Shorten(DeckViewNode source)
        {
            Source = source;
            Full = Kept = true;
            ValuesCost = null;
            _isShortened = true;
        }

        // The node with what is kept of it. What is cut costs nothing: most of a large deck is.
        internal DeckViewNode Build()
        {
            // Each node after the nodes that hold it.
            var kept = new List<Item>();
            var pending = new Stack<Item>();
            pending.Push(this);
            while (pending.TryPop(out Item? item))
            {
                kept.Add(item);
                foreach (Item child in item.Children)
                {
                    if (child.Kept)
                    {
                        pending.Push(child);
                    }
                }
            }

            for (int i = kept.Count - 1; i >= 0; i--)
            {
                kept[i]._built = kept[i].BuildOne();
            }

            return _built!;
        }

        private DeckViewNode BuildOne()
        {
            var fields = new List<KeyValuePair<DeckViewField, DeckViewValue>>(Source.Fields.Count + 1);
            List<KeyValuePair<DeckViewField, DeckViewValue>>? lists = null;
            bool cut = _isShortened;

            // The children stand in the order of the fields that hold them.
            int next = 0;
            foreach ((DeckViewField field, DeckViewValue value) in Source.Fields)
            {
                if (ReferenceEquals(field, DeckViewField.Truncated))
                {
                    cut = true;
                    continue;
                }

                if (!field.HoldsNodes)
                {
                    if (field.Name == Omitted || (!Full && field.Level != DetailLevel.Outline))
                    {
                        cut = true;
                    }
                    else
                    {
                        fields.Add(new(field, value));
                    }

                    continue;
                }

                int count = value.Kind == DeckViewValueKind.Node ? 1 : value.AsArray().Count;
                var kept = new List<DeckViewValue>();
                foreach (Item child in Children.GetRange(next, count))
                {
                    if (child.Kept)
                    {
                        kept.Add(DeckViewValue.FromNode(child._built!));
                    }
                }

                next += count;
                cut |= kept.Count < count || field.Name == Omitted;
                if (field.Name != Omitted && (kept.Count > 0 || count == 0))
                {
                    (lists ??= []).Add(new(field, value.Kind == DeckViewValueKind.Node ? kept[0] : DeckViewValue.FromArray(kept)));
                }
            }

            if (cut)
            {
                fields.Add(new(DeckViewField.Truncated, DeckViewValue.FromBoolean(true)));
            }

            return new DeckViewNode(Source.Ref, [.. fields, .. lists ?? []]);
        }
    }
}
