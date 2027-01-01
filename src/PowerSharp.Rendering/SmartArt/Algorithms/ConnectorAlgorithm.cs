// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>A shape that a connector can end at.</summary>
/// <param name="Box">Its place.</param>
/// <param name="Item">The item, whose shape decides where its outline is.</param>
internal readonly record struct ConnectorTarget(BlockBounds Box, LayoutItem Item);

/// <summary>
/// The algorithm <c>conn</c> (FR-SMA-177): a line, an arrow or another shape between two neighbors. It finds the shapes and the points at them;
/// <see cref="ConnectorRouting"/> draws the way between the points.
/// </summary>
internal static class ConnectorAlgorithm
{
    // Parts of the height that an arrow has without constraints of its own.
    private const double DefaultStem = 0.6;
    private const double DefaultHeadWidth = 0.5;

    private const double DefaultBendDistance = 0.5;

    // Boxes that overlap by less, in millimeters, still count as side by side.
    private const double SmallOverlap = 2.54;

    /// <summary>Adds the connectors of a container whose other children are placed.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="placed">The other children; the connectors are added in the order of the presentation tree.</param>
    /// <param name="isRing">Whether the last child is a neighbor of the first.</param>
    /// <param name="probe">Whether only the sizes matter.</param>
    /// <param name="center">The center of the circle that the children are on.</param>
    /// <param name="slot">The box of the container, for the sizes that it gives the connectors, or <see langword="null"/> for those of their constraints.</param>
    /// <param name="ringScale">How much the shapes on a circle shrank.</param>
    internal static void Add(
        LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing, bool probe, (double X, double Y)? center = null, LayoutSlot? slot = null, double ringScale = 1)
    {
        if (!IsConnected(item, probe))
        {
            return;
        }

        List<PlacedBlock> known = pass.Pool.Placed(placed.Count);
        known.AddRange(placed);
        placed.Clear();
        foreach (LayoutItem child in item.Children)
        {
            // The blocks are in the order of the children, except that one may be in the center.
            int at = 0;
            while (at < known.Count && known[at].Block.Item != child)
            {
                at++;
            }

            if (at < known.Count)
            {
                placed.Add(known[at]);
                known.RemoveAt(at);
            }
            else if (child.Algorithm == AlgorithmType.Connector)
            {
                (double width, double height) = slot is { } box ? CycleAlgorithm.SizeOfConnector(pass, child, box, ringScale) : default;
                placed.Add(new PlacedBlock(pass.Pool.Block(child, 0, 0, width, height), 0, 0));
            }
        }

        Connect(pass, item, placed, isRing, probe, center, ringScale);
    }

    // Whether the connectors of a container have to find their ways. Where only sizes matter they do not, unless one has text of its own: they never change the size of the container.
    private static bool IsConnected(LayoutItem item, bool probe)
    {
        foreach (LayoutItem child in item.Children)
        {
            if (child.Algorithm == AlgorithmType.Connector && (!probe || child.Children.Count > 0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts the connectors, which have the places that a shape there would have, between their neighbors.</summary>
    internal static void Connect(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing, bool probe, (double X, double Y)? center = null, double ringScale = 1)
    {
        if (!IsConnected(item, probe))
        {
            return;
        }

        List<PlacedBlock> before = pass.Pool.Placed(placed.Count);
        before.AddRange(placed);
        double shortest = FindShortest(pass, item, before, isRing, center);

        for (int i = 0; i < before.Count; i++)
        {
            LayoutItem connector = before[i].Block.Item;
            if (connector.Algorithm != AlgorithmType.Connector)
            {
                continue;
            }

            if (FindTargets(item, before, i, isRing) is not var (from, to))
            {
                placed[i] = Nothing(pass, connector);
                continue;
            }

            // What follows the width or height of the connector follows the size that the container left it.
            (double width, double height) = (connector.GivenWidth, connector.GivenHeight);
            pass.Solver.Give(connector, before[i].Block.Width > 0 ? before[i].Block.Width : width, before[i].Block.Height > 0 ? before[i].Block.Height : height);
            placed[i] = Connect(pass, connector, from, to, center: center, ringScale: ringScale, longest: SharesDistance(pass, connector) ? shortest : double.PositiveInfinity, probe: probe);
            pass.Solver.Give(connector, width, height);
        }
    }

    // Connectors whose container declares connDist with op="equ" all get the smallest of their distances.
    private static bool SharesDistance(LayoutPass pass, LayoutItem connector)
    {
        for (int i = 0; i < pass.Solver.Groups.Count; i++)
        {
            ConstraintBinding group = pass.Solver.Groups[i];
            if (group.Constraint.Type == ConstraintType.ConnectorDistance && group.Targets.Contains(connector))
            {
                return true;
            }
        }

        return false;
    }

    private static double FindShortest(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing, (double X, double Y)? center)
    {
        double shortest = double.PositiveInfinity;
        for (int i = 0; i < placed.Count; i++)
        {
            LayoutItem connector = placed[i].Block.Item;
            if (connector.Algorithm == AlgorithmType.Connector && SharesDistance(pass, connector) && FindTargets(item, placed, i, isRing) is var (from, to))
            {
                (ConnectorPoint begin, ConnectorPoint end) = FindPoints(connector, from, to, center);
                shortest = Math.Min(shortest, ConnectorRouting.Distance(begin, end));
            }
        }

        return shortest;
    }

    /// <summary>Finds the shapes that a connector is between, or <see langword="null"/> when it shows no data.</summary>
    /// <param name="item">The container.</param>
    /// <param name="placed">The children of the container.</param>
    /// <param name="index">Which of them the connector is.</param>
    /// <param name="isRing">Whether the last child is a neighbor of the first.</param>
    internal static (ConnectorTarget From, ConnectorTarget To)? FindTargets(LayoutItem item, IReadOnlyList<PlacedBlock> placed, int index, bool isRing)
    {
        // PowerPoint connects what shows data and has a shape; connectors count themselves.
        LayoutItem connector = placed[index].Block.Item;
        ConnectorTarget? source = FindNamed(connector, ParameterId.SourceNode, placed, index, -1, isRing);
        ConnectorTarget? destination = FindNamed(connector, ParameterId.DestinationNode, placed, index, 1, isRing);
        if (source is { } start && destination is { } finish)
        {
            return (start, finish);
        }

        bool isStop = IsStop(placed[index]);
        if (!isStop && !IsOfItsTransition(connector))
        {
            return null;
        }

        // A connector that shows data is one itself, so there is always a last one and a first one. Another one without a neighbor stays where it is (Windows 16.0.20729).
        int before = FindStop(placed, index - 1, -1);
        int after = FindStop(placed, index + 1, 1);
        before = before >= 0 ? before : isRing ? FindStop(placed, placed.Count - 1, -1) : index;
        after = after >= 0 ? after : isStop || isRing ? FindStop(placed, 0, 1) : index;
        ConnectorTarget from = Target(placed[before >= 0 ? before : index]);
        ConnectorTarget to = Target(placed[after >= 0 ? after : index]);
        if (FindParentAndChild(item, placed, connector) is { } family)
        {
            (from, to) = family;
        }
        else if (!isRing && GetChildOfTransition(connector) is { IsNode: true, Node.ParentNode: not null })
        {
            // The shapes may be in other containers. Without them the connector stays where it is (Windows 16.0.20729).
            from = to = Target(placed[index]);
        }

        return (source ?? from, destination ?? to);

        static int FindStop(IReadOnlyList<PlacedBlock> placed, int start, int step)
        {
            for (int i = start; i >= 0 && i < placed.Count; i += step)
            {
                if (IsStop(placed[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        static bool IsStop(PlacedBlock block)
        {
            return block.Block.Item.Instance is { HasShape: true, PresentationOf.Count: > 0 };
        }
    }

    // A connector for the transition from a parent goes from the shape of the parent to that of the child.
    private static (ConnectorTarget From, ConnectorTarget To)? FindParentAndChild(LayoutItem item, IReadOnlyList<PlacedBlock> placed, LayoutItem connector)
    {
        if (GetChildOfTransition(connector) is not { } child || Find(child.ModelId) is not { } to)
        {
            return null;
        }

        if (child.IsNode && child.Node.ParentNode is { } parent)
        {
            return Find(parent.ModelId) is { } from ? (from, to) : null;
        }

        // A child of the document has no such shape; PowerPoint starts at the container.
        return (new ConnectorTarget(new BlockBounds(0, 0, item.GivenWidth, item.GivenHeight), item), to);

        ConnectorTarget? Find(string modelId)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                PlacedBlock block = placed[i];
                if (block.Block.Item is { Algorithm: not AlgorithmType.Connector, Instance: { HasShape: true, PresentationOf: [var first, ..] } } && first.ModelId == modelId)
                {
                    return Target(block);
                }
            }

            return null;
        }
    }

    /// <summary>Gets the node that the transition of a connector leads to from its parent, or <see langword="null"/> for a connector of another transition.</summary>
    internal static SmartArtPoint? GetChildOfTransition(LayoutItem connector)
    {
        SmartArtPoint transition = connector.Instance.PresentationOf is [var first, ..] ? first : connector.Instance.Context;
        return transition is { Type: PointType.ParentTransition, OwningConnection.Destination: { } child } ? child : null;
    }

    /// <summary>Whether a connector belongs to the transition that it was made for. It does not have to show it (Windows 16.0.20729, Sub-Step Process).</summary>
    internal static bool IsOfItsTransition(LayoutItem connector)
    {
        PresentationInstance instance = connector.Instance;
        return instance.Context.IsTransition && (instance.PresentationOf.Count == 0 || instance.PresentationOf.Contains(instance.Context));
    }

    /// <summary>Finds the shape that a connector names in the box next to it, on a circle anywhere.</summary>
    internal static ConnectorTarget? FindNamed(LayoutItem connector, ParameterId id, IReadOnlyList<PlacedBlock> placed, int index, int step, bool isRing)
    {
        if (Name(connector, id) is not { } name)
        {
            return null;
        }

        // On a circle PowerPoint begins with the first shape of that name for srcNode, and goes on from the connector for dstNode (macOS 16.118.1, Radial Cycle).
        for (int i = 0; isRing && i < placed.Count; i++)
        {
            if (Find(placed[step < 0 ? i : (index + 1 + i) % placed.Count], name) is { } found)
            {
                return found;
            }
        }

        return isRing ? null
            : Neighbor(placed, index, step, isRing: false) is { } neighbor && Find(neighbor, name) is { } next ? next
            : FindSibling(placed, name, index, step) ?? FindSibling(placed, name, index, -step);
    }

    // The nearest child of the same container with a name, on one side of the connector. A composite can have both ends before or after the connector (Windows
    // 16.0.20729, Gear and Segmented Cycle).
    private static ConnectorTarget? FindSibling(IReadOnlyList<PlacedBlock> placed, string name, int index, int step)
    {
        for (int i = index + step; i >= 0 && i < placed.Count; i += step)
        {
            if (string.Equals(placed[i].Block.Item.Name, name, StringComparison.Ordinal))
            {
                return Target(placed[i]);
            }
        }

        return null;
    }

    /// <summary>Whether a connector names the shapes at both of its ends. It is drawn then whatever it presents.</summary>
    internal static bool NamesBothEnds(LayoutItem connector)
    {
        return Name(connector, ParameterId.SourceNode) is { Length: > 0 } && Name(connector, ParameterId.DestinationNode) is { Length: > 0 };
    }

    private static ConnectorTarget Target(PlacedBlock block)
    {
        return new ConnectorTarget(BlockBounds.Of(block), block.Block.Item);
    }

    /// <summary>Puts one connector between two shapes.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="connector">The connector.</param>
    /// <param name="from">The shape at its begin.</param>
    /// <param name="to">The shape at its end.</param>
    /// <param name="scale">How much a hierarchy shrank. The height of the connector shrinks with it, and other constraints only with <c>op="equ"</c>.</param>
    /// <param name="center">The center of the circle that the shapes are on.</param>
    /// <param name="ringScale">How much the shapes on a circle shrank. Constraints with <c>op="equ"</c> that follow a size shrink with them; the circle has its size already.</param>
    /// <param name="longest">The distance that connectors share: a longer connector stays in the middle between its shapes.</param>
    /// <param name="probe">Whether only the sizes matter.</param>
    internal static PlacedBlock Connect(
        LayoutPass pass, LayoutItem connector, ConnectorTarget from, ConnectorTarget to, double scale = 1, (double X, double Y)? center = null, double ringScale = 1,
        double longest = double.PositiveInfinity, bool probe = false)
    {
        (ConnectorPoint begin, ConnectorPoint end) = FindPoints(connector, from, to, center);
        double distance = ConnectorRouting.Distance(begin, end);
        if (distance > longest)
        {
            double cut = (1 - (longest / distance)) / 2;
            (double x, double y) = ((end.X - begin.X) * cut, (end.Y - begin.Y) * cut);
            (begin, end, distance) = (begin with { X = begin.X + x, Y = begin.Y + y }, end with { X = end.X - x, Y = end.Y - y }, longest);
        }

        pass.Solver.Connection = (connector, distance);
        pass.Solver.Store.Forget();
        double beginPadding = Get(ConstraintType.BeginPadding);
        double endPadding = Get(ConstraintType.EndPadding);
        double height = Math.Max(0, pass.Solver.Get(connector, ConstraintType.Height) * (pass.Solver.IsSet(connector, ConstraintType.Height) ? scale : 1));
        double bend = Get(ConstraintType.BendDistance, distance * DefaultBendDistance);
        SmartArtDrawnShape? shape = connector.Instance.Shape;
        var look = new ConnectorLook(
            connector.Parameters.GetEnum(ParameterId.ConnectorRouting, DiagramConnectorRouting.Straight),
            connector.Parameters.GetEnum(ParameterId.ConnectorDimension, DiagramConnectorDimension.TwoDimensional),
            shape is not null && PresetShapeTokens.TryParse(shape.Type, out PresetShape preset) ? preset : null,
            HasArrow(connector, ParameterId.BeginArrowheadStyle),
            HasArrow(connector, ParameterId.EndArrowheadStyle),
            height,
            Get(ConstraintType.StemThickness, height * DefaultStem),
            Get(ConstraintType.ArrowheadWidth, height * DefaultHeadWidth),
            Get(ConstraintType.ArrowheadHeight, height),
            connector.Parameters.GetEnum(ParameterId.BendPoint, DiagramBendPoint.Default),
            bend,
            pass.Solver.IsSet(connector, ConstraintType.Diameter) ? Get(ConstraintType.Diameter) : 0);
        pass.Solver.Connection = null;
        pass.Solver.Store.Forget();
        ConnectorRoute route = ConnectorRouting.Route(look, begin, end, beginPadding, endPadding, draws: false);
        LayoutBlock block = pass.Pool.Block(connector, 0, 0, route.Width, route.Height, pass.ArrangeInside(connector, route.Width, route.Height));
        block.Connector = probe ? null : new ConnectorPath(look, begin, end, beginPadding, endPadding);
        return new PlacedBlock(block, route.CenterX - (route.Width / 2), route.CenterY - (route.Height / 2)) { Rotation = route.Rotation };

        double Get(ConstraintType type, double? otherwise = null)
        {
            if (otherwise is { } value && !pass.Solver.IsSet(connector, type))
            {
                return value;
            }

            double own = pass.Solver.Get(connector, type);
            if ((scale == 1 && ringScale == 1) || pass.Solver.Store.FindAssignment(connector, type) is not { Constraint: { Operator: BoolOperator.Equal } constraint } binding)
            {
                return own;
            }

            // The connector itself has its scaled size already, and so has the circle.
            bool follows = constraint.ReferenceType is ConstraintType.Width or ConstraintType.Height && !(binding.Declarer == connector && constraint.ReferenceFor == ConstraintRelationship.Self);
            return own * scale * (follows ? ringScale : 1);
        }
    }

    /// <summary>Whether a line has an arrowhead at an end; without the parameter it has one at its end only.</summary>
    internal static bool HasArrow(LayoutItem connector, ParameterId end)
    {
        return connector.Parameters.GetEnum(end, DiagramArrowheadStyle.Automatic) switch
        {
            DiagramArrowheadStyle.Arrow => true,
            DiagramArrowheadStyle.NoArrow => false,
            _ => end == ParameterId.EndArrowheadStyle,
        };
    }

    /// <summary>Makes a connector without a size, as one that connects nothing.</summary>
    internal static PlacedBlock Nothing(LayoutPass pass, LayoutItem connector)
    {
        return new PlacedBlock(pass.Pool.Block(connector, 0, 0, 0, 0), 0, 0);
    }

    internal static string? Name(LayoutItem connector, ParameterId id)
    {
        return connector.Parameters.TryGetValue(id, out string? name) ? name : null;
    }

    /// <summary>Finds the item with a name in a placed block.</summary>
    internal static ConnectorTarget? Find(PlacedBlock neighbor, string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (string.Equals(neighbor.Block.Item.Name, name, StringComparison.Ordinal))
        {
            return new ConnectorTarget(BlockBounds.Of(neighbor), neighbor.Block.Item);
        }

        // Containers are at most as deep as LayoutPass.MaxDepth.
        for (int i = 0; i < neighbor.Block.Children.Count; i++)
        {
            if (Find(neighbor.Block.Children[i].Move(neighbor.X, neighbor.Y), name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Finds the shape that a connector of a hierarchy goes to: the first one in the box of a root that shows data.</summary>
    /// <param name="placed">The root with what belongs to it.</param>
    /// <param name="box">The item that is the box of the root.</param>
    internal static ConnectorTarget? FindShown(PlacedBlock placed, LayoutItem box)
    {
        return FindBox(placed, box) is { } inside ? FindShown(inside) : null;
    }

    private static PlacedBlock? FindBox(PlacedBlock placed, LayoutItem box)
    {
        if (placed.Block.Item == box)
        {
            return placed;
        }

        for (int i = 0; i < placed.Block.Children.Count; i++)
        {
            if (FindBox(placed.Block.Children[i].Move(placed.X, placed.Y), box) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static ConnectorTarget? FindShown(PlacedBlock placed)
    {
        if (placed.Block.Item.Instance is { HasShape: true, PresentationOf.Count: > 0 })
        {
            return new ConnectorTarget(BlockBounds.Of(placed), placed.Block.Item);
        }

        for (int i = 0; i < placed.Block.Children.Count; i++)
        {
            if (FindShown(placed.Block.Children[i].Move(placed.X, placed.Y)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static PlacedBlock? Neighbor(IReadOnlyList<PlacedBlock> placed, int index, int step, bool isRing)
    {
        for (int i = 1; i < placed.Count; i++)
        {
            int at = index + (i * step);
            if (at < 0 || at >= placed.Count)
            {
                if (!isRing)
                {
                    return null;
                }

                at = ((at % placed.Count) + placed.Count) % placed.Count;
            }

            if (!SpaceAlgorithm.IsGap(placed[at].Block.Item))
            {
                return placed[at];
            }
        }

        return null;
    }

    // Of the points that the parameters list, the two that are nearest to each other.
    private static (ConnectorPoint Begin, ConnectorPoint End) FindPoints(LayoutItem connector, ConnectorTarget from, ConnectorTarget to, (double X, double Y)? center)
    {
        (ConnectorPoint, ConnectorPoint) nearest = default;
        double least = double.PositiveInfinity;
        IReadOnlyList<DiagramConnectorPoint> begins = connector.BeginPoints;
        IReadOnlyList<DiagramConnectorPoint> ends = connector.EndPoints;
        for (int i = 0; i < Math.Max(1, begins.Count); i++)
        {
            ConnectorPoint begin = begins.Count == 0 ? Facing(from.Box, to.Box).Begin : PointAt(begins[i], from, to, center, isEnd: false);
            for (int j = 0; j < Math.Max(1, ends.Count); j++)
            {
                ConnectorPoint end = ends.Count == 0 ? Facing(from.Box, to.Box).End : PointAt(ends[j], to, from, center, isEnd: true);
                double distance = ConnectorRouting.Distance(begin, end);
                if (distance < least - LayoutPass.Tolerance)
                {
                    (nearest, least) = ((begin, end), distance);
                }
            }
        }

        return nearest;
    }

    private static ConnectorPoint PointAt(DiagramConnectorPoint point, ConnectorTarget from, ConnectorTarget to, (double X, double Y)? center, bool isEnd)
    {
        BlockBounds box = from.Box;
        double centerX = (box.Left + box.Right) / 2;
        double centerY = (box.Top + box.Bottom) / 2;
        return point switch
        {
            DiagramConnectorPoint.Center => new ConnectorPoint(centerX, centerY),
            DiagramConnectorPoint.BottomCenter => new ConnectorPoint(centerX, box.Bottom, ConnectorSide.Bottom),
            DiagramConnectorPoint.TopCenter => new ConnectorPoint(centerX, box.Top, ConnectorSide.Top),
            DiagramConnectorPoint.MiddleLeft => new ConnectorPoint(box.Left, centerY, ConnectorSide.Left),
            DiagramConnectorPoint.MiddleRight => new ConnectorPoint(box.Right, centerY, ConnectorSide.Right),
            DiagramConnectorPoint.BottomLeft => new ConnectorPoint(box.Left, box.Bottom),
            DiagramConnectorPoint.BottomRight => new ConnectorPoint(box.Right, box.Bottom),
            DiagramConnectorPoint.TopLeft => new ConnectorPoint(box.Left, box.Top),
            DiagramConnectorPoint.TopRight => new ConnectorPoint(box.Right, box.Top),
            DiagramConnectorPoint.Radial when center is { } middle => OnCircle(from, to, middle, isEnd),
            _ => Outline(from, ((to.Box.Left + to.Box.Right) / 2) - centerX, ((to.Box.Top + to.Box.Bottom) / 2) - centerY),
        };
    }

    // What PowerPoint takes without parameters: left and right when the boxes stand side by side; else the side of one and the top or bottom of the other when
    // one middle is beyond the edge of the other box; else top and bottom.
    private static (ConnectorPoint Begin, ConnectorPoint End) Facing(BlockBounds from, BlockBounds to)
    {
        (double fromX, double fromY) = ((from.Left + from.Right) / 2, (from.Top + from.Bottom) / 2);
        (double toX, double toY) = ((to.Left + to.Right) / 2, (to.Top + to.Bottom) / 2);
        bool isRight = toX >= fromX;
        bool isBelow = toY >= fromY;
        ConnectorPoint fromSide = isRight ? new(from.Right, fromY, ConnectorSide.Right) : new(from.Left, fromY, ConnectorSide.Left);
        ConnectorPoint toSide = isRight ? new(to.Left, toY, ConnectorSide.Left) : new(to.Right, toY, ConnectorSide.Right);
        ConnectorPoint fromEdge = isBelow ? new(fromX, from.Bottom, ConnectorSide.Bottom) : new(fromX, from.Top, ConnectorSide.Top);
        ConnectorPoint toEdge = isBelow ? new(toX, to.Top, ConnectorSide.Top) : new(toX, to.Bottom, ConnectorSide.Bottom);
        if (from == to)
        {
            return (new(fromX, from.Bottom), new(fromX, from.Bottom));
        }

        if (from.Left <= to.Left && from.Right >= to.Right && from.Top <= to.Top && from.Bottom >= to.Bottom)
        {
            return (new(to.Left, toY), new(to.Left, toY));
        }

        double overlap = isRight ? from.Right - to.Left : to.Right - from.Left;
        if (overlap < SmallOverlap)
        {
            return (fromSide, toSide);
        }

        // Boxes that overlap have no top and bottom that face each other.
        double least = (isBelow ? to.Top - from.Bottom : from.Top - to.Bottom) < 0 ? -LayoutPass.Tolerance : LayoutPass.Tolerance;
        bool endsAtSide = isRight ? to.Left > fromX + least : to.Right < fromX - least;
        bool beginsAtSide = isRight ? from.Right < toX - LayoutPass.Tolerance : from.Left > toX + LayoutPass.Tolerance;
        if (endsAtSide && beginsAtSide)
        {
            double difference = ConnectorRouting.Distance(fromEdge, toSide) - ConnectorRouting.Distance(fromSide, toEdge);
            beginsAtSide = difference > LayoutPass.Tolerance || (difference >= -LayoutPass.Tolerance && !isBelow);
            endsAtSide = !beginsAtSide;
        }

        return beginsAtSide ? (fromSide, toEdge) : endsAtSide ? (fromEdge, toSide) : (fromEdge, toEdge);
    }

    // Where the circle through the shapes leaves a circle as wide as the shape, toward the other one.
    private static ConnectorPoint OnCircle(ConnectorTarget target, ConnectorTarget other, (double X, double Y) center, bool isEnd)
    {
        (double x, double y) = Middle(target.Box);
        (double otherX, double otherY) = Middle(other.Box);
        (double fromX, double fromY) = (x - center.X, y - center.Y);
        double radius = Math.Sqrt((fromX * fromX) + (fromY * fromY));
        if (radius <= 0)
        {
            return new ConnectorPoint(x, y);
        }

        double turn = 2 * DeterministicMath.Asin(Math.Min(1, target.Box.Width / 4 / radius));

        // Two shapes on opposite sides are the same way apart in both directions; the connector then runs clockwise from the first to the second.
        double side = (fromX * (otherY - center.Y)) - (fromY * (otherX - center.X));
        bool isClockwise = Math.Abs(side) <= 1e-9 * radius * radius ? !isEnd : side > 0;
        (double sine, double cosine) = DeterministicMath.SinCos(isClockwise ? turn : -turn);
        return new ConnectorPoint(center.X + (fromX * cosine) - (fromY * sine), center.Y + (fromX * sine) + (fromY * cosine));

        static (double X, double Y) Middle(BlockBounds box)
        {
            return ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
        }
    }

    // Where a ray from the center leaves the shape. PowerPoint follows the outline of an ellipse; other shapes count as their box, and so does an ellipse that is a space (Windows 16.0.20729, Radial List).
    private static ConnectorPoint Outline(ConnectorTarget target, double x, double y)
    {
        BlockBounds box = target.Box;
        double centerX = (box.Left + box.Right) / 2;
        double centerY = (box.Top + box.Bottom) / 2;
        double halfWidth = box.Width / 2;
        double halfHeight = box.Height / 2;
        if ((x == 0 && y == 0) || halfWidth <= 0 || halfHeight <= 0)
        {
            return new ConnectorPoint(centerX, centerY);
        }

        double across = Math.Abs(x) / halfWidth;
        double down = Math.Abs(y) / halfHeight;
        bool isEllipse = target.Item is { Algorithm: not AlgorithmType.Space, Instance.Shape.Type: "ellipse" };
        double part = 1 / (isEllipse ? Math.Sqrt((across * across) + (down * down)) : Math.Max(across, down));
        ConnectorSide side = isEllipse ? ConnectorSide.None : across > down ? (x > 0 ? ConnectorSide.Right : ConnectorSide.Left) : y > 0 ? ConnectorSide.Bottom : ConnectorSide.Top;
        return new ConnectorPoint(centerX + (x * part), centerY + (y * part), side);
    }
}
