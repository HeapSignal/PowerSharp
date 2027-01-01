// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>A presentation instance during one layout, with the size that its parent gave it.</summary>
internal sealed class LayoutItem
{
    private readonly List<LayoutItem> _children = [];

    private LayoutItem(PresentationInstance instance, LayoutItem? parent, int index)
    {
        Instance = instance;
        Parent = parent;
        Index = index;
        Depth = parent is null ? 0 : parent.Depth + 1;
        KeepsTextSize = Custom?.CustomText == true || instance.PresentationOf.Any(static point => point.PropertySet?.CustomPlacement?.CustomText == true);
        foreach (Rule rule in instance.Rules)
        {
            if (rule.For == ConstraintRelationship.Self && (rule.Value > 0 || rule.Factor > 0))
            {
                GrowsHigher |= rule.Type == ConstraintType.Height;
                GrowsWider |= rule.Type == ConstraintType.Width;
            }
        }
    }

    internal PresentationInstance Instance { get; }

    internal LayoutItem? Parent { get; }

    internal List<LayoutItem> Children => _children;

    /// <summary>Gets the position in the presentation tree.</summary>
    internal int Index { get; }

    internal int Depth { get; }

    /// <summary>Gets the points that a connector may begin at, in the order of its parameter.</summary>
    internal IReadOnlyList<DiagramConnectorPoint> BeginPoints => field ??= Parameters.GetConnectorPoints(ParameterId.BeginPoints);

    /// <summary>Gets the points that a connector may end at.</summary>
    internal IReadOnlyList<DiagramConnectorPoint> EndPoints => field ??= Parameters.GetConnectorPoints(ParameterId.EndPoints);

    internal string Name => Instance.LayoutNode.Name;

    internal AlgorithmType Algorithm => Instance.Algorithm?.Type ?? AlgorithmType.Composite;

    internal PointCustomPlacement? Custom => Instance.Existing?.PropertySet?.CustomPlacement;

    /// <summary>Gets a value indicating whether the text keeps the sizes that the user chose: a node that the item shows has <c>custT</c>, or its presentation point (FR-SMA-194).</summary>
    /// <remarks>PowerPoint writes it on the node and never on the presentation point (Windows 16.0.20729).</remarks>
    internal bool KeepsTextSize { get; }

    /// <summary>Gets or sets a value indicating whether the item was fitted as a text without letters: its size gets smaller with its own box, but no text with letters follows it (Windows 16.0.20729).</summary>
    internal bool HasNoLetters { get; set; }

    /// <summary>Gets a value indicating whether a rule of the item itself can make it higher.</summary>
    internal bool GrowsHigher { get; }

    /// <summary>Gets a value indicating whether a rule of the item itself can make it wider.</summary>
    internal bool GrowsWider { get; }

    /// <summary>Gets a value indicating whether the size of the item or of something in it follows its text.</summary>
    internal bool FollowsText { get; private set; }

    /// <summary>Gets or sets the size that the parent gave, while the item is laid out; NaN means none.</summary>
    internal double GivenWidth { get; set; } = double.NaN;

    /// <summary>Gets or sets the height that the parent gave.</summary>
    internal double GivenHeight { get; set; } = double.NaN;

    /// <summary>Gets or sets the size that the item had while its children were laid out the last time.</summary>
    internal (double Width, double Height) Arranged { get; set; } = (double.NaN, double.NaN);

    /// <summary>Gets or sets the size that the constraints and the scale of a flow gave to the item in the last layout; NaN means none.</summary>
    internal (double Width, double Height) Flowed { get; set; } = (double.NaN, double.NaN);

    /// <summary>Gets or sets a value indicating whether the item stands between two shapes of a line of a grid at each scale that was tried.</summary>
    internal bool StandsInLine { get; set; }

    /// <summary>Gets or sets how much the containers around the item shrank widths in it, 1 when all had room.</summary>
    internal double ScaleX { get; set; } = 1;

    /// <summary>Gets or sets how much the containers around the item shrank heights in it.</summary>
    internal double ScaleY { get; set; } = 1;

    /// <summary>Gets or sets how much its width and height shrink because of a line in which a size refers to its own with <c>op="equ"</c>.</summary>
    internal (double X, double Y) Led { get; set; } = (1, 1);

    /// <summary>Gets or sets the height that the item had before the container around its composite made that narrower.</summary>
    internal double WholeHeight { get; set; }

    /// <summary>Gets or sets the height that the content of the item needed before a container around it made it narrower.</summary>
    internal double WholeExtent { get; set; }

    /// <summary>Gets or sets the size of the box that a composite gave to the item last, whatever its content needs of it.</summary>
    internal (double Width, double Height) Box { get; set; }

    /// <summary>Gets or sets the width that the item had before a row around its container shrank them, or NaN.</summary>
    internal double FullWidth { get; set; } = double.NaN;

    /// <summary>Gets or sets the scale that a column or a <c>composite</c> needed before a row around it made it narrower, or 1.</summary>
    internal double WholeScale { get; set; } = 1;

    /// <summary>Gets or sets the width with which <see cref="WholeScale"/> was found, or 0.</summary>
    internal double WholeWidth { get; set; }

    /// <summary>Gets or sets the font size that rules found before a container around the item shrank it.</summary>
    internal double WholePt { get; set; } = double.PositiveInfinity;

    /// <summary>Gets or sets the size of the text of lower levels that rules found before a container around the item shrank it.</summary>
    internal double WholeSecondaryPt { get; set; } = double.PositiveInfinity;

    /// <summary>Gets or sets the angle by which a <c>cycle</c> with <c>rotPath</c> <c>alongPath</c> turns the item, in degrees.</summary>
    internal double PathTurn { get; set; }

    /// <summary>Gets or sets the first adjustment of its geometry that a pyramid decides and the geometry with it, which gives the box of the text, or <see langword="null"/>.</summary>
    internal (double Adjustment, PresetGeometry? Geometry)? Sloped { get; set; }

    /// <summary>Gets or sets the size that content which was too large for its box in a tree had before the tree got smaller, infinity where it was not, or <see langword="null"/>.</summary>
    internal (double Width, double Height)? ContentSize { get; set; }

    /// <summary>Gets or sets the part of its width that the text leaves free at each side, when a pyramid and not the geometry gives the box of the text, or <see langword="null"/>.</summary>
    internal double? TextInset { get; set; }

    /// <summary>Gets or sets the scale of the content of a <c>composite</c> that may be wider than its box, or <see langword="null"/> when the content has to fit (<see cref="Algorithms.WideContent"/>).</summary>
    internal double? ContentScale { get; set; }

    /// <summary>Gets or sets the containers in the lines of a <c>snake</c>, which every layout of it needs.</summary>
    internal Algorithms.SnakeTile[]? Tiles { get; set; }

    /// <summary>Gets or sets the levels of a pyramid, which every layout of it needs.</summary>
    internal Algorithms.PyramidParts? Pyramid { get; set; }

    /// <summary>Gets or sets the targets of each rule, which every layout of the item needs, or <see langword="null"/> before the first.</summary>
    internal IReadOnlyList<LayoutItem>?[]? RuleTargets { get; set; }

    /// <summary>Gets the algorithm, or an empty one when the layout node has none.</summary>
    internal AlgorithmElement Parameters => Instance.Algorithm ?? s_none;

    private static readonly AlgorithmElement s_none = new();

    /// <summary>Builds the items of a presentation tree.</summary>
    internal static LayoutItem Create(PresentationInstance root)
    {
        int index = 0;
        var first = new LayoutItem(root, null, index++);
        var pending = new Stack<LayoutItem>();
        var all = new List<LayoutItem>();
        pending.Push(first);
        while (pending.TryPop(out LayoutItem? item))
        {
            all.Add(item);
            foreach (PresentationInstance child in item.Instance.Children)
            {
                item._children.Add(new LayoutItem(child, item, index++));
            }

            for (int i = item._children.Count - 1; i >= 0; i--)
            {
                pending.Push(item._children[i]);
            }
        }

        // Children come after their parent, so the way back meets them first.
        for (int i = all.Count - 1; i >= 0; i--)
        {
            LayoutItem item = all[i];
            item.FollowsText |= item.GrowsHigher || item.GrowsWider;
            if (item.FollowsText && item.Parent is { } parent)
            {
                parent.FollowsText = true;
            }
        }

        return first;
    }

    /// <summary>Enumerates the items below this one, in the order of the presentation tree.</summary>
    internal IEnumerable<LayoutItem> Descendants()
    {
        var pending = new Stack<LayoutItem>();
        LayoutItem? item = this;
        do
        {
            if (item != this)
            {
                yield return item;
            }

            for (int i = item._children.Count - 1; i >= 0; i--)
            {
                pending.Push(item._children[i]);
            }
        }
        while (pending.TryPop(out item));
    }

    /// <summary>Enumerates this item and those below it.</summary>
    internal IEnumerable<LayoutItem> SelfAndDescendants()
    {
        yield return this;
        foreach (LayoutItem item in Descendants())
        {
            yield return item;
        }
    }
}
