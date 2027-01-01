// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>
/// Connects shapes that are not neighbors in one container (FR-SMA-177). PowerPoint looks for the name in <c>srcNode</c> backward in the presentation tree from the
/// connector, and forward when nothing before it has the name; it looks for the name in <c>dstNode</c> forward only. An end without a name of a connector for the
/// transition from a parent is the first shape that shows the parent or the child (docs/smartart/engine-notes.md).
/// </summary>
/// <remarks>Such a connector depends on places in other containers, so it is drawn after all sizes and places are known.</remarks>
internal static class DistantConnections
{
    /// <summary>Draws the connectors again whose names belong to items outside their neighborhood.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="root">The arranged root.</param>
    internal static LayoutBlock Apply(LayoutPass pass, LayoutBlock root)
    {
        if (!root.SelfAndDescendants().Any(static block => IsNamed(block.Item)))
        {
            return root;
        }

        var search = new Search(pass, root);
        return search.HasDistant ? search.Rebuild(root, 0, 0) : root;
    }

    private static bool IsNamed(LayoutItem item)
    {
        // Cycles and hierarchies find the ends of their connectors in their own way.
        return item.Algorithm == AlgorithmType.Connector && item.Parent is { Algorithm: AlgorithmType.Composite or AlgorithmType.Linear or AlgorithmType.Snake }
            && item.Instance.HasShape && (item.Instance.PresentationOf.Count > 0 || ConnectorAlgorithm.IsOfItsTransition(item) || ConnectorAlgorithm.NamesBothEnds(item))
            && (ConnectorAlgorithm.Name(item, ParameterId.SourceNode) is not null || ConnectorAlgorithm.Name(item, ParameterId.DestinationNode) is not null
                || ConnectorAlgorithm.GetChildOfTransition(item) is not null);
    }

    private sealed class Search
    {
        private readonly LayoutPass _pass;
        private readonly Dictionary<string, List<(int Order, ConnectorTarget Target)>> _named = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ConnectorTarget> _shown = new(StringComparer.Ordinal);
        private readonly Dictionary<LayoutItem, int> _orders = [];
        private readonly HashSet<LayoutItem> _distant = [];

        internal Search(LayoutPass pass, LayoutBlock root)
        {
            _pass = pass;
            Collect(root, 0, 0);
            foreach (LayoutBlock block in root.SelfAndDescendants())
            {
                PlacedBlock[] placed = [.. block.Children];
                for (int i = 0; i < placed.Length; i++)
                {
                    LayoutItem item = placed[i].Block.Item;
                    if (IsNamed(item) && (FindDistant(item, ParameterId.SourceNode, placed, i) is not null || FindDistant(item, ParameterId.DestinationNode, placed, i) is not null || FindFamily(item, placed) is not null))
                    {
                        _ = _distant.Add(item);
                    }
                }
            }
        }

        internal bool HasDistant => _distant.Count > 0;

        internal LayoutBlock Rebuild(LayoutBlock block, double x, double y)
        {
            if (block.Children.Count == 0)
            {
                return block;
            }

            // The constraints of the connectors refer to the sizes that the containers had.
            (double width, double height) = (block.Item.GivenWidth, block.Item.GivenHeight);
            _pass.Solver.Give(block.Item, block.Item.Arranged.Width, block.Item.Arranged.Height);
            PlacedBlock[] placed = [.. block.Children];
            var children = new PlacedBlock[placed.Length];
            for (int i = 0; i < placed.Length; i++)
            {
                LayoutItem item = placed[i].Block.Item;
                if (!_distant.Contains(item))
                {
                    children[i] = placed[i] with { Block = Rebuild(placed[i].Block, x + placed[i].X, y + placed[i].Y) };
                    continue;
                }

                (ConnectorTarget from, ConnectorTarget to) = ConnectorAlgorithm.FindTargets(block.Item, placed, i, isRing: false) ?? default;
                (ConnectorTarget From, ConnectorTarget To)? family = FindFamily(item, placed);
                from = FindDistant(item, ParameterId.SourceNode, placed, i) ?? (IsNear(item, ParameterId.SourceNode, placed, i) ? null : family?.From) ?? Move(from, x, y);
                to = FindDistant(item, ParameterId.DestinationNode, placed, i) ?? (IsNear(item, ParameterId.DestinationNode, placed, i) ? null : family?.To) ?? Move(to, x, y);
                children[i] = ConnectorAlgorithm.Connect(_pass, item, from, to).Move(-x, -y);
            }

            _pass.Solver.Give(block.Item, width, height);
            return block.With(children);
        }

        private void Collect(LayoutBlock block, double x, double y)
        {
            foreach (PlacedBlock child in block.Children)
            {
                PlacedBlock placed = child.Move(x, y);
                LayoutItem item = placed.Block.Item;
                _orders.TryAdd(item, _orders.Count);
                if (item.Name is { Length: > 0 } name)
                {
                    if (!_named.TryGetValue(name, out List<(int Order, ConnectorTarget Target)>? found))
                    {
                        _named.Add(name, found = []);
                    }

                    found.Add((_orders[item], new ConnectorTarget(BlockBounds.Of([placed]), item)));
                }

                if (item is { Algorithm: not AlgorithmType.Connector, Instance: { HasShape: true, PresentationOf: [var first, ..] } })
                {
                    _ = _shown.TryAdd(first.ModelId, new ConnectorTarget(BlockBounds.Of([placed]), item));
                }

                Collect(placed.Block, placed.X, placed.Y);
            }
        }

        // The shapes of the parent and the child, when they are not both beside the connector (Windows 16.0.20729, Sub-Step Process).
        private (ConnectorTarget From, ConnectorTarget To)? FindFamily(LayoutItem connector, PlacedBlock[] placed)
        {
            return ConnectorAlgorithm.GetChildOfTransition(connector) is { IsNode: true, Node.ParentNode: { } parent } child
                && _shown.TryGetValue(parent.ModelId, out ConnectorTarget from) && _shown.TryGetValue(child.ModelId, out ConnectorTarget to)
                && !(Array.Exists(placed, block => block.Block.Item == from.Item) && Array.Exists(placed, block => block.Block.Item == to.Item))
                ? (from, to) : null;
        }

        private static bool IsNear(LayoutItem connector, ParameterId id, PlacedBlock[] placed, int index)
        {
            return ConnectorAlgorithm.FindNamed(connector, id, placed, index, id == ParameterId.SourceNode ? -1 : 1, isRing: false) is not null;
        }

        private ConnectorTarget? FindDistant(LayoutItem connector, ParameterId id, PlacedBlock[] placed, int index)
        {
            bool isSource = id == ParameterId.SourceNode;
            if (ConnectorAlgorithm.Name(connector, id) is not { } name || !_named.TryGetValue(name, out List<(int Order, ConnectorTarget Target)>? found)
                || ConnectorAlgorithm.FindNamed(connector, id, placed, index, isSource ? -1 : 1, isRing: false) is not null)
            {
                return null;
            }

            int order = _orders[connector];
            int next = found.BinarySearch((order, default), Comparer<(int Order, ConnectorTarget Target)>.Create(static (a, b) => a.Order.CompareTo(b.Order)));
            next = next < 0 ? ~next : next + 1;
            return isSource && next > 0 ? found[next - 1].Target : next < found.Count ? found[next].Target : null;
        }

        private static ConnectorTarget Move(ConnectorTarget target, double x, double y)
        {
            return target with { Box = new BlockBounds(target.Box.Left + x, target.Box.Top + y, target.Box.Right + x, target.Box.Bottom + y) };
        }
    }
}
