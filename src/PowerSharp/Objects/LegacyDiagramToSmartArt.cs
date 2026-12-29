// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Objects.Vml;
using PowerSharp.SmartArt;

namespace PowerSharp.Objects;

/// <summary>
/// Reads the nodes of a diagram of Office 2003 and earlier for a SmartArt diagram (spec 15 section 6.9, FR-MED-153). The nodes are the shapes with text and, in an organization chart, the empty boxes
/// that the relation table names; <c>o:relationtable</c> (ECMA-376 Part 4) says below which node each one is.
/// </summary>
internal static class LegacyDiagramToSmartArt
{
    private const int MaxLevels = 32;

    // The values of o:dgmnodekind, which the standard leaves to the application.
    private const string RootKind = "1";
    private const string AssistantKind = "2";

    /// <summary>Gives the layout for a kind of diagram.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The layout, or <see langword="null"/> for a kind that has none.</returns>
    internal static SmartArtLayout? LayoutOf(LegacyDiagramKind kind)
    {
        return kind switch
        {
            LegacyDiagramKind.OrganizationChart => SmartArtLayout.OrganizationChart,
            LegacyDiagramKind.Cycle => SmartArtLayout.BasicCycle,
            LegacyDiagramKind.Radial => SmartArtLayout.BasicRadial,
            LegacyDiagramKind.Pyramid => SmartArtLayout.BasicPyramid,
            LegacyDiagramKind.Venn => SmartArtLayout.BasicVenn,
            LegacyDiagramKind.Target => SmartArtLayout.BasicTarget,
            _ => null,
        };
    }

    /// <summary>Reads the nodes.</summary>
    /// <param name="diagram">The VML group of the diagram.</param>
    /// <param name="kind">Its kind.</param>
    /// <returns>The nodes of the first level with their children; empty when the diagram has no text.</returns>
    internal static IReadOnlyList<SmartArtNodeSpec> ReadNodes(VmlElement diagram, LegacyDiagramKind kind)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        bool hasLevels = kind is LegacyDiagramKind.OrganizationChart or LegacyDiagramKind.Radial;
        (List<Node> shapes, List<(string Source, string Destination)> relations) = ReadShapes(diagram);
        var byId = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (Node node in shapes)
        {
            foreach (string id in node.Ids)
            {
                _ = byId.TryAdd(id, node);
            }
        }

        // The relation table has the order of the nodes; what it does not name comes after it, in the order of the drawing.
        var nodes = new List<Node>();
        foreach ((string source, string destination) in relations)
        {
            if (byId.TryGetValue(source, out Node? child))
            {
                if (!child.IsListed)
                {
                    child.IsListed = true;
                    nodes.Add(child);
                }

                if (child.Parent is null && byId.TryGetValue(destination, out Node? parent) && !IsWithin(parent, child))
                {
                    child.Parent = parent;
                }
            }
        }

        nodes.AddRange(shapes.Where(static node => !node.IsListed));
        if (nodes.TrueForAll(static node => node.Text.Length == 0))
        {
            return [];
        }

        if (!hasLevels)
        {
            // The layouts of the other kinds show one level.
            Node[] flat = [.. nodes.Where(static node => node.Text.Length > 0)];
            return [.. (kind == LegacyDiagramKind.Pyramid ? FromTheTop(flat) : flat).Select(static node => new SmartArtNodeSpec(node.Text))];
        }

        // An empty box of an organization chart is one when the table names it; anything else without text is decoration.
        _ = nodes.RemoveAll(static node => node.Text.Length == 0 && !node.IsListed);
        if (kind == LegacyDiagramKind.Radial)
        {
            Node center = nodes.Find(static node => node.Kind == RootKind) ?? nodes.Find(node => nodes.Exists(other => other.Parent == node)) ?? nodes[0];
            center.Parent = null;
            foreach (Node node in nodes)
            {
                node.Parent ??= node == center ? null : center;
            }
        }

        return Build(nodes);
    }

    // The shapes of the diagram that can be nodes, and the relations, in the order of the file.
    private static (List<Node> Shapes, List<(string Source, string Destination)> Relations) ReadShapes(VmlElement diagram)
    {
        var shapes = new List<Node>();
        var relations = new List<(string, string)>();
        var pending = new Stack<VmlElement>();
        pending.Push(diagram);
        while (pending.TryPop(out VmlElement? element))
        {
            if (element is { Name: "shape" or "rect" or "roundrect" or "oval", IsOffice: false })
            {
                shapes.Add(new Node(element, element.Get("o:connectortype") is null ? VmlToDrawingMl.ReadText(element) : string.Empty));
                continue;
            }

            if (element is { Name: "rel", IsOffice: true })
            {
                if (element.Get("idsrc") is { } source)
                {
                    relations.Add((Normalize(source), Normalize(element.Get("iddest") ?? source)));
                }

                continue;
            }

            if (element.Name is "group" or "diagram" or "relationtable")
            {
                for (int i = element.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push(element.Children[i]);
                }
            }
        }

        return (shapes, relations);
    }

    // The bands of a pyramid stand below each other, whatever their order in the file.
    private static IEnumerable<Node> FromTheTop(Node[] nodes)
    {
        double[] tops = new double[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            if (!VmlValues.TryReadLength(VmlValues.ReadStyle(nodes[i].Element.Get("style")).GetValueOrDefault("top"), 1, out tops[i]))
            {
                return nodes;
            }
        }

        return Enumerable.Range(0, nodes.Length).OrderBy(i => tops[i]).Select(i => nodes[i]);
    }

    private static List<SmartArtNodeSpec> Build(List<Node> nodes)
    {
        var roots = new List<Node>();
        foreach (Node node in nodes)
        {
            // What is deeper than any diagram shows goes to the lowest level.
            Node? parent = node.Parent;
            for (int level = LevelOf(node); level >= MaxLevels && parent?.Parent is not null; level--)
            {
                parent = parent.Parent;
            }

            (parent?.Children ?? roots).Add(node);
        }

        return [.. roots.Select(static node => Spec(node, isRoot: true))];
    }

    // The levels are bounded above.
    private static SmartArtNodeSpec Spec(Node node, bool isRoot)
    {
        return new SmartArtNodeSpec(
            node.Text.Length == 0 ? null : node.Text,
            node.Children.Count == 0 ? null : [.. node.Children.Select(static child => Spec(child, isRoot: false))],
            IsAssistant: !isRoot && node.Kind == AssistantKind);
    }

    private static int LevelOf(Node node)
    {
        int level = 0;
        for (Node? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            level++;
        }

        return level;
    }

    private static bool IsWithin(Node node, Node ancestor)
    {
        for (Node? current = node; current is not null; current = current.Parent)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // The table names "#_s1028"; the shape has that ID, or "_x0000_s1028" as its o:spid.
    private static string Normalize(string id)
    {
        string name = id.TrimStart('#');
        return name.StartsWith("_x0000", StringComparison.Ordinal) ? name["_x0000".Length..] : name;
    }

    private sealed class Node(VmlElement element, string text)
    {
        internal VmlElement Element { get; } = element;

        internal string Text { get; } = text;

        internal string? Kind { get; } = element.Get("o:dgmnodekind")?.Trim();

        internal IEnumerable<string> Ids { get; } = new[] { element.Get("id"), element.Get("o:spid") }.OfType<string>().Select(Normalize);

        internal bool IsListed { get; set; }

        internal Node? Parent { get; set; }

        internal List<Node> Children { get; } = [];
    }
}
