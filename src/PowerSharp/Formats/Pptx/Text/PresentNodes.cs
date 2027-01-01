// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// The nodes of a text body whose optional element was in the source, compared by reference (SR-TXT-122). A load only adds to it, once for nearly every run, and most presentations that
/// are loaded never ask: so it is a list, and the set for looking nodes up is made by the first question (NFR-TXT-005).
/// </summary>
/// <remarks>It is part of the object that has it, which passes it on when nothing is added any more. Nodes are added by one thread, before the set is shared; after that it can be asked from several threads.</remarks>
internal struct PresentNodes
{
    // Up to this many nodes are compared one by one.
    private const int MaxCompared = 8;

    private ModelNode[]? _nodes;
    private int _count;
    private HashSet<ModelNode>? _set;

    /// <summary>Adds a node. A node that is there already changes nothing.</summary>
    /// <param name="node">The node.</param>
    public void Add(ModelNode node)
    {
        if (_nodes is null || _count == _nodes.Length)
        {
            Array.Resize(ref _nodes, Math.Max(2, 2 * _count));
        }

        _nodes[_count++] = node;
        _set = null;
    }

    /// <summary>Gets a value indicating whether no node was added.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Gives back the room that the reading left over. There is one of these for each text body.</summary>
    public void TrimExcess()
    {
        if (_nodes is not null && _count != _nodes.Length)
        {
            Array.Resize(ref _nodes, _count);
        }
    }

    /// <summary>Tells whether a node was added.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Contains(ModelNode node)
    {
        ReadOnlySpan<ModelNode> nodes = _nodes.AsSpan(0, _count);
        if (nodes.Length <= MaxCompared)
        {
            foreach (ModelNode known in nodes)
            {
                if (ReferenceEquals(known, node))
                {
                    return true;
                }
            }

            return false;
        }

        HashSet<ModelNode>? set = Volatile.Read(ref _set);
        if (set is null)
        {
            // Two threads may both make one; they are the same.
            set = new HashSet<ModelNode>(nodes.Length, ReferenceEqualityComparer.Instance);
            foreach (ModelNode known in nodes)
            {
                _ = set.Add(known);
            }

            Volatile.Write(ref _set, set);
        }

        return set.Contains(node);
    }
}
