// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-173")]
public sealed class CycleAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/cycle");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/cycle", name);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void Items_ShareTheCircleClockwiseFromTheTop(int nodes)
    {
        AssertAngles(Run(string.Empty, nodes), nodes, 0, 360.0 / nodes);
    }

    [TestMethod]
    [DataRow(90, 360)]
    [DataRow(0, -360)]
    public void StartAndSpan_TurnTheItems(double start, double span)
    {
        AssertAngles(Run(FormattableString.Invariant($"<param type=\"stAng\" val=\"{start}\"/><param type=\"spanAng\" val=\"{span}\"/>"), 4), 4, start, span / 4);
    }

    [TestMethod]
    public void PartialSpan_EndsWithTheLastItem()
    {
        // From the left over the top to the right: the outer two are at the same height, with the circle's center between them.
        (double X, double Y)[] centers = [.. Run("<param type=\"stAng\" val=\"270\"/><param type=\"spanAng\" val=\"180\"/>", 3).Select(static shape => shape.Center)];
        Assert.AreEqual(centers[0].Y, centers[2].Y, 0.01);
        Assert.AreEqual((centers[0].X + centers[2].X) / 2, centers[1].X, 0.01);
        Assert.AreEqual((centers[2].X - centers[0].X) / 2, centers[0].Y - centers[1].Y, 0.01);
    }

    [TestMethod]
    public void FirstNode_CanBeInTheCenter()
    {
        List<((double X, double Y) Center, double Rotation)> shapes = Run("<param type=\"ctrShpMap\" val=\"fNode\"/>", 5);
        AssertAngles(shapes[1..], 4, 0, 90);
        Assert.AreEqual(shapes.Skip(1).Average(static shape => shape.Center.X), shapes[0].Center.X, 0.01);
        Assert.AreEqual(shapes.Skip(1).Average(static shape => shape.Center.Y), shapes[0].Center.Y, 0.01);
    }

    [TestMethod]
    public void RotationPath_TurnsTheItemsWithTheCircle()
    {
        Assert.AreSequenceEqual(new double[] { 0, 90, 180, 270 }, Run("<param type=\"rotPath\" val=\"alongPath\"/>", 4).Select(static shape => shape.Rotation).ToArray());
    }

    [TestMethod]
    public void NegativeSpacing_LetsNeighborsOverlap()
    {
        // Two boxes one above the other in 100 mm: 50 each, or 100 / 1.8 when they may share a fifth of a box.
        Assert.AreEqual(50, Width(string.Empty), 0.8);
        Assert.AreEqual(100 / 1.8, Width("<constr type=\"sibSp\" refType=\"w\" refFor=\"ch\" refForName=\"a\" fact=\"-0.2\"/>"), 0.8);

        static double Width(string spacing)
        {
            using var diagram = new TestDiagram(
                $"""
                <layoutNode name="root"><alg type="cycle"/><constrLst><constr type="w" for="ch" forName="a" val="200"/><constr type="h" for="ch" forName="a" val="200"/>{spacing}</constrLst>
                <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
                """,
                TestDiagram.Nodes(2));
            return diagram.Run()[0].Bounds.Width.Emu / LayoutUnits.EmuPerMillimeter;
        }
    }

    /// <summary>With a shape in the center a circle may be larger than the narrower side of its box (macOS 16.118.1, Diverging Radial).</summary>
    [TestMethod]
    public void CircleAroundAShape_MayBeLargerThanTheNarrowerSide()
    {
        List<((double X, double Y) Center, double Rotation)> shapes = Run("""<param type="ctrShpMap" val="fNode"/><param type="stAng" val="90"/><param type="spanAng" val="360"/>""", 3);
        Assert.AreEqual(75, shapes[1].Center.X - shapes[0].Center.X, 0.1);
        Assert.AreEqual(-75, shapes[2].Center.X - shapes[0].Center.X, 0.1);
    }

    /// <summary>Content that its container on a circle has no room for keeps its size until a later text needs a smaller font; then what was laid out before ends at the edge (macOS 16.118.1, Radial List).</summary>
    [TestMethod]
    [DataRow("A", "B", 1)]
    [DataRow("A", "Characters", 28 / 30.0)]
    [DataRow("Characters", "B", 1)]
    public void ContentWiderThanItsContainer_GetsSmallerWhenALaterTextDoes(string first, string second, double expected)
    {
        // The words begin 22 mm from the edge of a container of 50 mm and are 30 mm wide.
        using var diagram = new TestDiagram(
            """
            <layoutNode name="root"><alg type="cycle"/><constrLst><constr type="w" for="ch" forName="pod" val="50"/><constr type="primFontSz" for="des" forName="disc" val="20"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="pod"><alg type="composite"/><shape/><presOf/>
            <constrLst><constr type="w" for="ch" forName="disc" refType="w" fact="0.4"/><constr type="h" for="ch" forName="disc" refType="w" fact="0.4"/>
            <constr type="l" for="ch" forName="words" refType="w" fact="0.44"/><constr type="w" for="ch" forName="words" refType="w" fact="0.6"/><constr type="h" for="ch" forName="words" refType="w" fact="0.4"/></constrLst>
            <layoutNode name="disc"><alg type="tx"/><shape type="rect"/><presOf axis="self"/><ruleLst><rule type="primFontSz" val="5"/></ruleLst></layoutNode>
            <layoutNode name="words"><alg type="sp"/><shape type="rect"/><presOf/></layoutNode></layoutNode></forEach></layoutNode>
            """,
            [new SmartArtNodeSpec(first), new SmartArtNodeSpec(second)]);

        double[] widths = [.. diagram.Run(400, 400).Where(static shape => shape.Item.Name == "disc").Select(static shape => shape.Bounds.Width.Emu / LayoutUnits.EmuPerMillimeter)];

        Assert.HasCount(2, widths);
        Assert.AreEqual(expected, widths[0] / widths[1], 0.001);
        Assert.AreEqual(20, widths[1], 0.01);
    }

    private static void AssertAngles(List<((double X, double Y) Center, double Rotation)> shapes, int nodes, double start, double step)
    {
        Assert.HasCount(nodes, shapes);
        double x = shapes.Average(static shape => shape.Center.X);
        double y = shapes.Average(static shape => shape.Center.Y);
        double radius = y - shapes.Min(static shape => shape.Center.Y);
        if (nodes % 2 == 1)
        {
            radius = Math.Sqrt(Math.Pow(shapes[0].Center.X - x, 2) + Math.Pow(shapes[0].Center.Y - y, 2));
        }

        Assert.IsGreaterThan(5, radius);
        for (int i = 0; i < nodes; i++)
        {
            (double sin, double cos) = Math.SinCos((start + (i * step)) * Math.PI / 180);
            Assert.AreEqual(x + (radius * sin), shapes[i].Center.X, 0.01);
            Assert.AreEqual(y - (radius * cos), shapes[i].Center.Y, 0.01);
        }
    }

    private static List<((double X, double Y) Center, double Rotation)> Run(string parameters, int nodes)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="cycle">{parameters}</alg><constrLst><constr type="w" for="ch" val="10"/><constr type="h" for="ch" val="10"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(nodes));
        return [.. diagram.Run().Select(static shape => (
            ((shape.Bounds.X.Emu + (shape.Bounds.Width.Emu / 2.0)) / LayoutUnits.EmuPerMillimeter, (shape.Bounds.Y.Emu + (shape.Bounds.Height.Emu / 2.0)) / LayoutUnits.EmuPerMillimeter),
            shape.Rotation.Degrees))];
    }
}
