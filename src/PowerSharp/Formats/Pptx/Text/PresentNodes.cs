// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// The nodes of a text body whose optional element was in the source, compared by reference (SR-TXT-122). A load only adds to it, once for nearly every run, and most presentations that
/// are loaded never ask: so it is a list, and the set for looking nodes up is made by the first question (NFR-TXT-005).
/// </summary>
/// <remarks>Nodes are added by one thread, before the set is shared; after that it can be asked from several threads.</remarks>
internal sealed class PresentNodes
{
    // Up to this many nodes are compared one by one.
    private const int MaxCompared = 8;

    private readonly List<ModelNode> _nodes = [];
    private HashSet<ModelNode>? _set;

    /// <summary>Adds a node. A node that is there already changes nothing.</summary>
    /// <param name="node">The node.</param>
    public void Add(ModelNode node)
    {
        _nodes.Add(node);
        _set = null;
    }

    /// <summary>Tells whether a node was added.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Contains(ModelNode node)
    {
        if (_nodes.Count <= MaxCompared)
        {
            foreach (ModelNode known in _nodes)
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
            set = new HashSet<ModelNode>(_nodes, ReferenceEqualityComparer.Instance);
            Volatile.Write(ref _set, set);
        }

        return set.Contains(node);
    }
}
