// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>A shape of a laid-out diagram (FR-SMA-181), in EMU from the corner of the frame.</summary>
/// <param name="Item">The item.</param>
/// <param name="Block">Its layout.</param>
/// <param name="Bounds">The box of the shape before its rotation.</param>
/// <param name="Rotation">The rotation around the center.</param>
/// <param name="Geometry">The geometry.</param>
/// <param name="Text">The paragraphs that it shows.</param>
internal sealed record OutputShape(LayoutItem Item, LayoutBlock Block, Rect2D Bounds, Angle Rotation, ShapeGeometry Geometry, IReadOnlyList<ShownParagraph> Text)
{
    /// <summary>Gets the place of the text, or <see langword="null"/> when the shape has none.</summary>
    internal ShownTextFrame? TextFrame { get; init; }

    /// <summary>Gets the hidden item whose text the shape shows, or <see langword="null"/> when the text is its own.</summary>
    internal LayoutItem? TextItem { get; init; }

    /// <summary>Gets the font size of paragraphs without a bullet, in points.</summary>
    internal double PrimaryPt { get; init; }

    /// <summary>Gets the font size of paragraphs with a bullet.</summary>
    internal double SecondaryPt { get; init; }

    /// <summary>Gets a value indicating whether the user mirrored the shape from left to right.</summary>
    internal bool FlipHorizontal => Item.Custom?.FlipHorizontal == true;

    /// <summary>Gets a value indicating whether the user mirrored the shape from top to bottom.</summary>
    internal bool FlipVertical => Item.Custom?.FlipVertical == true;

    /// <summary>Gets which ends of a connector without an area have an arrowhead. An arrow with an area has its heads in its geometry.</summary>
    internal (bool Begin, bool End) Arrowheads => Geometry is CustomGeometry && Item.Algorithm == AlgorithmType.Connector
        ? (ConnectorAlgorithm.HasArrow(Item, ParameterId.BeginArrowheadStyle), ConnectorAlgorithm.HasArrow(Item, ParameterId.EndArrowheadStyle))
        : default;

    /// <summary>Gets a value indicating whether only the text of the shape shows (<c>hideGeom</c>).</summary>
    internal bool HidesGeometry => Item.Instance.Shape!.HideGeometry;

    /// <summary>Gets a value indicating whether the text cannot be edited on the slide (<c>lkTxEntry</c>).</summary>
    internal bool LocksText => Item.Instance.Shape!.LockTextEntry;

    /// <summary>Gets a value indicating whether the shape is the place of the picture of its node (<c>blipPhldr</c>).</summary>
    internal bool IsPicturePlaceholder => Item.Instance.Shape!.PicturePlaceholder;

    /// <summary>Gets the relationship of the picture that the definition gives the shape (<c>r:blip</c>), or <see langword="null"/>.</summary>
    internal string? PictureRelationshipId => string.IsNullOrEmpty(Item.Instance.Shape!.BlipRelationshipId) ? null : Item.Instance.Shape.BlipRelationshipId;
}

/// <summary>Makes the output shapes of a layout, in z-order. Coordinates are rounded here and nowhere else (FR-SMA-185).</summary>
internal static class OutputShapeBuilder
{
    /// <summary>Builds the shapes.</summary>
    /// <param name="root">The root in its frame.</param>
    /// <param name="frameWidth">The width of the frame in millimeters.</param>
    /// <param name="frameHeight">The height of the frame.</param>
    /// <param name="text">Tells which items show text.</param>
    internal static List<OutputShape> Build(PlacedBlock root, double frameWidth, double frameHeight, TextMeasurer text)
    {
        var shapes = new List<OutputShape>();
        Add(root, 0, 0, 0);
        MergeHiddenTexts(shapes);
        return Order(root, shapes);

        // The depth is that of the presentation tree, which LayoutPass bounds.
        void Add(PlacedBlock placed, double originX, double originY, double turn)
        {
            LayoutBlock block = placed.Block;
            (double shiftX, double shiftY) = CustomPlacementApplier.GetShift(placed, originX + placed.ContentLeft, originY + placed.ContentTop, frameWidth, frameHeight);
            double x = originX + placed.X + shiftX;
            double y = originY + placed.Y + shiftY;
            turn += placed.Rotation;
            if (Create(block, x + block.X, y + block.Y, turn, text) is { } shape)
            {
                shapes.Add(shape);
            }

            foreach (PlacedBlock child in block.Children)
            {
                bool isConnected = block.Item.Algorithm is AlgorithmType.Connector or AlgorithmType.Text;
                Add(child, x, y, isConnected ? turn : 0);
            }
        }
    }

    private static OutputShape? Create(LayoutBlock block, double left, double top, double turn, TextMeasurer text)
    {
        LayoutItem item = block.Item;
        if (!item.Instance.HasShape || (block.Connector?.Draw() ?? OutputGeometry.Get(item, block.Adjustments)) is not { } geometry)
        {
            return null;
        }

        // A line is a shape too; a point is none.
        if (block.Width < 0 || block.Height < 0 || (block.Width == 0 && block.Height == 0) || (item.Instance.Shape!.HideGeometry && !ShowsNode(item) && !text.HasText(item)))
        {
            return null;
        }

        // PowerPoint draws only connectors of a transition of their own, and those that name both of their ends (Windows 16.0.20729, Vertical Curved List and Segmented Cycle).
        if (item.Algorithm == AlgorithmType.Connector && !ConnectorAlgorithm.NamesBothEnds(item) && !(item.Instance.Context.IsTransition && item.Instance.PresentationOf.Contains(item.Instance.Context)))
        {
            return null;
        }

        double own = item.Instance.Shape!.Rotation.Degrees;
        (double width, double height) = ShapeTurn.Fit(block.Width, block.Height, own);
        double x = left + ((block.Width - width) / 2);
        double y = top + ((block.Height - height) / 2);
        double degrees = turn + own + new Angle(item.Custom?.Angle ?? 0).Degrees;
        degrees = double.IsFinite(degrees) ? ((degrees % 360) + 360) % 360 : 0;
        var bounds = new Rect2D(LayoutUnits.ToLength(x), LayoutUnits.ToLength(y), LayoutUnits.ToLength(width), LayoutUnits.ToLength(height));
        IReadOnlyList<ShownParagraph> paragraphs = text.GetParagraphs(item);
        // Only the text algorithm fits text. What a container shows has the size of its constraints.
        (double primary, double secondary) = block.PrimaryPt > 0 || paragraphs.Count == 0 ? (block.PrimaryPt, block.SecondaryPt) : text.GetSizes(item);
        return new OutputShape(item, block, bounds, Angle.FromDegrees(degrees), geometry, paragraphs)
        {
            PrimaryPt = primary,
            SecondaryPt = secondary,
            TextFrame = paragraphs.Count == 0
                ? null
                : TextAlgorithm.Place(
                    item, bounds, degrees, text.GetRectangle(item, geometry, bounds.Width, bounds.Height), paragraphs.Any(static paragraph => paragraph.HasBullet), block.Margins ?? text.GetMargins(item)),
        };
    }

    // Measured in PowerPoint for macOS 16.118: a hidden text goes into the last visible shape before it that shows the same nodes, also in another
    // container. That shape keeps its geometry, and the text keeps its box.
    private static void MergeHiddenTexts(List<OutputShape> shapes)
    {
        // Before it means in the presentation tree, also where chOrder draws the shapes the other way round (macOS 16.118.1, Labeled Hierarchy).
        foreach (OutputShape hidden in shapes.Where(static shape => shape.HidesGeometry && shape.Item.Algorithm == AlgorithmType.Text).OrderByDescending(static shape => shape.Item.Index).ToArray())
        {
            // The last one before it, and without one the first after it (Windows 16.0.20729, Bending Picture Accent List and Segmented Process).
            int best = -1;
            for (int i = 0; i < shapes.Count; i++)
            {
                OutputShape shape = shapes[i];
                if (!shape.HidesGeometry && shape.TextItem is null && shape.Item.Algorithm == AlgorithmType.Space
                    && (best < 0 || IsNearer(shape.Item.Index, shapes[best].Item.Index, hidden.Item.Index))
                    && ShowsSame(shape, hidden))
                {
                    best = i;
                }
            }

            if (best < 0)
            {
                continue;
            }

            shapes[best] = TakeText(shapes[best], hidden);
            _ = shapes.RemoveAll(shape => ReferenceEquals(shape, hidden));
        }

        RepeatTexts(shapes);
    }

    // A shape or connector without the text algorithm that shows a node repeats the text of the shape that has it, with its box and its size (Windows 16.0.20729, Numbered Dots and Vertical
    // Action List).
    private static void RepeatTexts(List<OutputShape> shapes)
    {
        for (int i = 0; i < shapes.Count; i++)
        {
            OutputShape shape = shapes[i];
            if (shape.HidesGeometry || shape.TextItem is not null || shape.Item is not { Algorithm: AlgorithmType.Space or AlgorithmType.Connector, Instance.PresentationOf.Count: > 0 })
            {
                continue;
            }

            OutputShape? source = null;
            foreach (OutputShape other in shapes)
            {
                if (!other.HidesGeometry && other.Item.Algorithm == AlgorithmType.Text && (source is null || IsNearer(other.Item.Index, source.Item.Index, shape.Item.Index)) && ShowsSame(shape, other))
                {
                    source = other;
                }
            }

            if (source is not null)
            {
                shapes[i] = TakeText(shape, source);
            }
        }
    }

    // The first node decides: a title in front of a text with the nodes below it too shows all of them (Windows 16.0.20729, Numbered Title Card List).
    private static bool ShowsSame(OutputShape shape, OutputShape text)
    {
        IReadOnlyList<SmartArtPoint> shown = shape.Item.Instance.PresentationOf;
        IReadOnlyList<SmartArtPoint> all = text.Item.Instance.PresentationOf;
        return shown.Count == 0 || all.Count == 0 ? shown.Count == all.Count : shown[0] == all[0];
    }

    private static OutputShape TakeText(OutputShape shape, OutputShape source)
    {
        double turn = (source.TextFrame?.Rotation.Degrees ?? 0) + source.Rotation.Degrees - shape.Rotation.Degrees;
        return shape with
        {
            Text = source.Text,
            TextItem = source.Item,
            PrimaryPt = source.PrimaryPt,
            SecondaryPt = source.SecondaryPt,
            TextFrame = source.TextFrame is { } frame ? frame with { Rotation = Angle.FromDegrees(((turn % 360) + 360) % 360) } : null,
        };
    }

    // Whether an item is nearer to another one than the best so far: the last one before it, else the first after it.
    private static bool IsNearer(int index, int best, int item)
    {
        return index < item ? best > item || index > best : best > item && index < best;
    }

    // A hidden shape is there for the text of a node, also while the node has none.
    private static bool ShowsNode(LayoutItem item)
    {
        foreach (SmartArtPoint point in item.Instance.PresentationOf)
        {
            if (!point.IsTransition)
            {
                return item.Algorithm == AlgorithmType.Text;
            }
        }

        return false;
    }

    // The order in which PowerPoint draws them (16.0.20729): the shapes of the tree come one after the other, and what is in an item with chOrder="t" goes in front of the whole
    // list instead, so that it lies below. When all that is in an item is there and a child of it has a zOrderOff, the shapes that have not moved yet do so. They pass only what is
    // there already, and a shape without a text that is at the end of the list already waits for the next time. A hidden text that is drawn in another shape has no place.
    private static List<OutputShape> Order(PlacedBlock root, List<OutputShape> shapes)
    {
        var byItem = shapes.ToDictionary(static shape => shape.Item);
        var places = new List<OutputShape>(shapes.Count * 2);
        var waiting = new List<(OutputShape Shape, bool IsBelow)>();
        Add(root.Block, isBelow: false);
        return [.. places.Distinct(ReferenceEqualityComparer.Instance).Cast<OutputShape>()];

        // The depth is that of the presentation tree, which LayoutPass bounds.
        void Add(LayoutBlock block, bool isBelow)
        {
            if (byItem.TryGetValue(block.Item, out OutputShape? shape))
            {
                places.InsertRange(isBelow ? 0 : places.Count, Enumerable.Repeat(shape, HasText(shape) ? 2 : 1));
                if (GetOffset(block.Item) != 0)
                {
                    waiting.Add((shape, isBelow));
                }
            }

            isBelow |= block.Item.Instance.LayoutNode.ChildOrder == ChildOrder.Top;
            foreach (PlacedBlock child in block.Children)
            {
                Add(child.Block, isBelow);
            }

            if (block.Children.Any(static child => GetOffset(child.Block.Item) != 0))
            {
                _ = waiting.RemoveAll(move => Move(places, move.Shape, move.IsBelow));
            }
        }

        static int GetOffset(LayoutItem item)
        {
            return item.Instance.Shape?.ZOrderOffset ?? 0;
        }

        // A shape that shows no node has no text and one place, unless it has the algorithm tx and a presOf with an axis that found nothing (macOS 16.118.1).
        static bool HasText(OutputShape shape)
        {
            return shape.Item.Instance.PresentationOf.Count > 0
                || (shape.Item.Algorithm == AlgorithmType.Text && shape.Item.Instance.Selection is { Iteration.DeclaredAxis: not null });
        }
    }

    // Moves a shape with both of its places past zOrderOff places of the others, and tells whether it could.
    private static bool Move(List<OutputShape> places, OutputShape shape, bool isBelow)
    {
        int offset = shape.Item.Instance.Shape!.ZOrderOffset;
        if (isBelow)
        {
            places.Reverse();
        }

        int from = places.IndexOf(shape);
        bool canMove = offset < 0 ? places.LastIndexOf(shape) != 0 : from != places.Count - 1;
        if (canMove)
        {
            int count = places.RemoveAll(place => ReferenceEquals(place, shape));
            places.InsertRange((int)Math.Clamp((long)from + offset, 0, places.Count), Enumerable.Repeat(shape, count));
        }

        if (isBelow)
        {
            places.Reverse();
        }

        return canMove;
    }
}
