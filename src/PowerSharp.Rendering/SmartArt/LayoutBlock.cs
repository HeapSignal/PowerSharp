// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>The size that an item gets from its parent.</summary>
/// <param name="Width">The width of its box in millimeters.</param>
/// <param name="Height">The height of its box.</param>
/// <param name="MaxWidth">How wide its own rules can make it.</param>
/// <param name="MaxHeight">How high its own rules can make it.</param>
/// <param name="Probe">Whether only the sizes matter; text whose size changes nothing is not fitted then.</param>
/// <param name="Unscaled">Whether content that is too large keeps its size, because a container farther up shrinks it.</param>
/// <param name="WidthsAreFree">Whether text can ask for more width than its container has, because the container shrinks everything in it together.</param>
/// <param name="HasNoWidth">Whether the item has all the room but no width of its own: a constraint in it that refers to the width sees 0.</param>
/// <param name="HasNoHeight">Whether the item has no height of its own.</param>
/// <param name="IsInRow">Whether a row around the item can shrink it: a row or column in it without a width is measured at its full size then.</param>
internal readonly record struct LayoutSlot(double Width, double Height, double MaxWidth, double MaxHeight, bool Probe = false, bool Unscaled = false, bool WidthsAreFree = false, bool HasNoWidth = false, bool HasNoHeight = false, bool IsInRow = false);

/// <summary>An item after its layout: the place of its content in its box, and the items in it.</summary>
/// <remarks>The content of a leaf is its box. The content of a container is the rectangle around its children, which is also where its own shape is drawn.</remarks>
internal sealed class LayoutBlock
{
    private double _overflowPt;

    internal LayoutBlock(LayoutItem item, double x, double y, double width, double height, IReadOnlyList<PlacedBlock>? children = null)
    {
        Item = item;
        Children = [];
        Set(item, x, y, width, height, children);
    }

    internal LayoutItem Item { get; private set; }

    /// <summary>Gets the distance of the content from the left edge of the box.</summary>
    internal double X { get; private set; }

    /// <summary>Gets the distance of the content from the top edge of the box.</summary>
    internal double Y { get; private set; }

    internal double Width { get; private set; }

    internal double Height { get; private set; }

    internal IReadOnlyList<PlacedBlock> Children { get; private set; }

    /// <summary>Gets a value indicating whether the content is not larger than the box.</summary>
    internal bool Fits { get; set; } = true;

    /// <summary>Gets a value indicating whether the content is smaller than its constraints say, because it did not fit.</summary>
    internal bool IsScaled { get; set; }

    /// <summary>Gets the space that is left where the children flow; a search for a scale ends when little is left.</summary>
    internal double Slack { get; set; } = double.PositiveInfinity;

    /// <summary>Gets a value indicating whether the text of the item and of all items in it fits.</summary>
    internal bool TextFits { get; private set; }

    /// <summary>Gets a value indicating whether the containers in the item had room without a smaller scale.</summary>
    internal bool ContentFits { get; private set; }

    /// <summary>Gets a value indicating whether the item and the containers in it had room without a smaller scale.</summary>
    internal bool IsWhole => Fits && !IsScaled && ContentFits;

    /// <summary>Gets a value indicating whether everything fits.</summary>
    internal bool AllFits => Fits && ContentFits && TextFits;

    /// <summary>Gets how much too high the text of the item itself is in points; infinity when a word is broken.</summary>
    internal double OverflowPt
    {
        get => _overflowPt;
        set
        {
            _overflowPt = value;
            TextFits &= value <= 0;
        }
    }

    /// <summary>Gets the size of the text of the first level in points, or 0 without text.</summary>
    internal double PrimaryPt { get; set; }

    /// <summary>Gets the size of the text of the lower levels in points.</summary>
    internal double SecondaryPt { get; set; }

    /// <summary>Gets the margins of the text, which can depend on its size and on that of its container, or <see langword="null"/> without text that was fitted.</summary>
    internal TextMargins? Margins { get; set; }

    /// <summary>Gets a value indicating whether a rule made the item higher.</summary>
    internal bool GrewHigher { get; set; }

    /// <summary>Gets a value indicating whether a rule made the item wider.</summary>
    internal bool GrewWider { get; set; }

    /// <summary>Gets the scales that made the content of a <c>composite</c> fit into its box, each direction alone; 1 when it did fit.</summary>
    internal (double X, double Y) Squeeze { get; set; } = (1, 1);

    /// <summary>Gets the width that the text had asked for before it got smaller, or 0 without text that was fitted.</summary>
    internal double GreatestWidth { get; set; }

    /// <summary>Gets the width that the text asked for, also where the constraints did not allow it, or 0 without text that was fitted.</summary>
    internal double AskedWidth { get; set; }

    /// <summary>Gets the values of the first adjustments of the geometry that the layout decides, as fractions, or <see langword="null"/>.</summary>
    internal IReadOnlyList<double>? Adjustments { get; set; }

    /// <summary>Gets the way of a connector, which decides all of its geometry, or <see langword="null"/>.</summary>
    /// <remarks>The geometry itself is made for the block that is drawn, and not for each one that the search for a scale tries (NFR-SMA-007).</remarks>
    internal ConnectorPath? Connector { get; set; }

    /// <summary>Makes a block new again: only what the arguments say is known of it (<see cref="LayoutPool"/>).</summary>
    internal LayoutBlock Set(LayoutItem item, double x, double y, double width, double height, IReadOnlyList<PlacedBlock>? children)
    {
        (Item, X, Y, Width, Height, Children) = (item, x, y, width, height, children ?? []);
        (Fits, IsScaled, Slack, _overflowPt, PrimaryPt, SecondaryPt, Margins) = (true, false, double.PositiveInfinity, 0, 0, 0, null);
        (GrewHigher, GrewWider, Squeeze, GreatestWidth, AskedWidth, Adjustments, Connector) = (false, false, (1, 1), 0, 0, null, null);
        (TextFits, ContentFits) = (true, true);
        for (int i = 0; i < Children.Count; i++)
        {
            LayoutBlock child = Children[i].Block;
            TextFits &= child.TextFits;
            ContentFits &= child.IsWhole;
        }

        return this;
    }

    /// <summary>Gets the block with other children in the same place.</summary>
    internal LayoutBlock With(IReadOnlyList<PlacedBlock> children)
    {
        return new LayoutBlock(Item, X, Y, Width, Height, children)
        {
            Fits = Fits,
            IsScaled = IsScaled,
            Slack = Slack,
            OverflowPt = OverflowPt,
            PrimaryPt = PrimaryPt,
            SecondaryPt = SecondaryPt,
            Margins = Margins,
            GrewHigher = GrewHigher,
            GrewWider = GrewWider,
            GreatestWidth = GreatestWidth,
            AskedWidth = AskedWidth,
            Squeeze = Squeeze,
            Adjustments = Adjustments,
            Connector = Connector,
        };
    }

    /// <summary>Enumerates the block and those in it.</summary>
    internal IEnumerable<LayoutBlock> SelfAndDescendants()
    {
        var pending = new Stack<LayoutBlock>();
        pending.Push(this);
        while (pending.TryPop(out LayoutBlock? block))
        {
            yield return block;
            for (int i = block.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(block.Children[i].Block);
            }
        }
    }
}

/// <summary>A block in the box of its parent.</summary>
/// <param name="Block">The block.</param>
/// <param name="X">The left edge of its box in the box of the parent.</param>
/// <param name="Y">The top edge of its box.</param>
internal readonly record struct PlacedBlock(LayoutBlock Block, double X, double Y)
{
    /// <summary>Gets how far the shape is turned clockwise around its center, in degrees.</summary>
    internal double Rotation { get; init; }

    /// <summary>Gets how far the user moved the item along its circle.</summary>
    internal (double X, double Y) RadialShift { get; init; }

    internal double ContentLeft => X + Block.X;

    internal double ContentTop => Y + Block.Y;

    internal double ContentRight => ContentLeft + Block.Width;

    internal double ContentBottom => ContentTop + Block.Height;

    internal double CenterX => ContentLeft + (Block.Width / 2);

    internal double CenterY => ContentTop + (Block.Height / 2);

    internal PlacedBlock Move(double x, double y)
    {
        return this with { X = X + x, Y = Y + y };
    }
}

/// <summary>A rectangle around placed blocks.</summary>
internal readonly record struct BlockBounds(double Left, double Top, double Right, double Bottom)
{
    internal double Width => Right - Left;

    internal double Height => Bottom - Top;

    /// <summary>Gets the rectangle around the content of blocks; it is empty without any.</summary>
    internal static BlockBounds Of(IReadOnlyList<PlacedBlock> blocks)
    {
        if (blocks.Count == 0)
        {
            return default;
        }

        BlockBounds bounds = Of(blocks[0]);
        for (int i = 1; i < blocks.Count; i++)
        {
            BlockBounds next = Of(blocks[i]);
            bounds = new BlockBounds(Math.Min(bounds.Left, next.Left), Math.Min(bounds.Top, next.Top), Math.Max(bounds.Right, next.Right), Math.Max(bounds.Bottom, next.Bottom));
        }

        return bounds;
    }

    /// <summary>Gets the rectangle around the content of one block.</summary>
    internal static BlockBounds Of(PlacedBlock block)
    {
        return new BlockBounds(block.ContentLeft, block.ContentTop, Math.Max(block.ContentLeft, block.ContentRight), Math.Max(block.ContentTop, block.ContentBottom));
    }

    /// <summary>Gets the bounds that count for the alignment: a container without anything in it has no part in them (Windows 16.0.20729, Accented Picture with one node and Phased Process).</summary>
    /// <param name="placed">The placed blocks.</param>
    internal static BlockBounds OfContent(List<PlacedBlock> placed)
    {
        BlockBounds? counted = null;
        bool hasEmpty = false;
        foreach (PlacedBlock block in placed)
        {
            if (!HasExtent(block.Block.Item))
            {
                hasEmpty = true;
                continue;
            }

            BlockBounds own = Of(block);
            counted = counted is { } others
                ? new BlockBounds(Math.Min(others.Left, own.Left), Math.Min(others.Top, own.Top), Math.Max(others.Right, own.Right), Math.Max(others.Bottom, own.Bottom))
                : own;
        }

        return hasEmpty && counted is { } bounds ? bounds : Of(placed);
    }

    // Space and text take room also without a shape, but space without one, or without a size, in a line, a grid or a ring only parts what is in it (Windows 16.0.20729).
    private static bool HasExtent(LayoutItem item)
    {
        if (item.Algorithm is AlgorithmType.Space or AlgorithmType.Text or AlgorithmType.Connector
            || (item.Instance is { HasShape: true } instance && (!instance.Shape!.HideGeometry || instance.PresentationOf.Count > 0)))
        {
            return true;
        }

        foreach (LayoutItem child in item.Children)
        {
            if (HasExtent(child) && (item.Algorithm == AlgorithmType.Composite || !SpaceAlgorithm.IsGap(child) || child is { Algorithm: AlgorithmType.Space, Instance.HasShape: true, Flowed: { Width: > 0, Height: > 0 } }))
            {
                return true;
            }
        }

        return false;
    }
}
