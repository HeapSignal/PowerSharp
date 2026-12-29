// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

/// <summary>
/// What the processes and cycles of the catalog showed about the engine (T18.15.04 to T18.15.06), each in a small definition of our own: angles of shapes,
/// names that no item has, connectors between shapes of other containers, and connectors around a circle.
/// </summary>
[TestClass]
[Requirement("FR-SMA-152")]
[Requirement("FR-SMA-173")]
[Requirement("FR-SMA-177")]
public sealed class CatalogEngineTests
{
    private const string Box = """<alg type="tx"/><shape type="rect"/><presOf axis="self"/>""";

    [TestMethod]
    [DataRow("90", 5_400_000)]
    [DataRow("-45", 18_900_000)]
    [DataRow("725", 300_000)]
    public void AngleOfAShape_IsInDegrees(string value, long expected)
    {
        using var diagram = new TestDiagram(
            $"""<layoutNode name="root"><alg type="sp"/><shape type="pie"><adjLst><adj idx="1" val="{value}"/></adjLst></shape></layoutNode>""", TestDiagram.Nodes(1));
        var geometry = (PresetGeometry)diagram.Run().Single().Geometry!;
        Assert.AreEqual(expected, geometry.DescribeAdjustments()[0].Value);
    }

    // The first text comes before the one that it may not exceed: one letter fits at 65 pt, twenty in 40 mm do not.
    [TestMethod]
    [DataRow("late", true)]
    [DataRow("nobody", false)]
    public void FontBound_CountsAlsoForALaterText(string name, bool isBound)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst>
            <constr type="w" for="ch" val="40"/><constr type="h" for="ch" val="40"/><constr type="l" for="ch" forName="late" val="50"/>
            <constr type="primFontSz" for="ch" val="65"/><constr type="primFontSz" for="ch" forName="early" refType="primFontSz" refFor="ch" refForName="{name}" op="lte"/></constrLst>
            {Text("early", "1")}{Text("late", "2")}</layoutNode>
            """,
            [new SmartArtNodeSpec("a"), new SmartArtNodeSpec("bbbbbbbbbbbbbbbbbbbb")]);
        _ = diagram.Run();
        double[] sizes = [.. diagram.Fit.Select(static report => report.FontSizePt)];
        Assert.HasCount(2, sizes);
        Assert.IsLessThan(20.0, sizes[1]);
        Assert.AreEqual(isBound ? sizes[1] : 65, sizes[0]);
    }

    [TestMethod]
    public void NameThatNoItemHas_KeepsTheValueDeclaredForIt()
    {
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" forName="nobody" refType="w" fact="0.25"/>
            <constr type="w" for="ch" forName="n" refType="w" refFor="ch" refForName="nobody" fact="0.5"/><constr type="h" for="ch" forName="n" val="10"/></constrLst>
            <layoutNode name="n"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);
        Assert.AreEqual("n 70 45 20 10", shapes.Single());
    }

    // Each box is in a container of its own; the connector is between both containers in the tree, because the name of its end is searched forward only.
    [TestMethod]
    public void Connector_FindsShapesOfOtherContainers()
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst>
            <constr type="w" for="ch" val="40"/><constr type="h" for="ch" val="40"/><constr type="l" for="ch" forName="second" val="100"/>
            <constr type="w" for="ch" forName="link" val="30"/><constr type="h" for="ch" forName="link" val="4"/><constr type="begPad" for="ch" forName="link"/><constr type="endPad" for="ch" forName="link"/></constrLst>
            {Container("first", "one", "1")}
            <forEach axis="ch" ptType="sibTrans" cnt="1"><layoutNode name="link"><alg type="conn"><param type="dim" val="1D"/><param type="srcNode" val="one"/><param type="dstNode" val="two"/><param type="begPts" val="midR"/><param type="endPts" val="midL"/></alg><shape type="conn"/><presOf axis="self"/></layoutNode></forEach>
            {Container("second", "two", "2")}
            </layoutNode>
            """,
            TestDiagram.Nodes(2));
        OutputShape[] shapes = [.. diagram.Run()];
        OutputShape one = shapes.Single(static shape => shape.Item.Name == "one");
        OutputShape two = shapes.Single(static shape => shape.Item.Name == "two");
        OutputShape link = shapes.Single(static shape => shape.Item.Name == "link");
        Assert.AreEqual(one.Bounds.Right.Emu, link.Bounds.X.Emu, 5);
        Assert.AreEqual(two.Bounds.X.Emu, link.Bounds.Right.Emu, 5);
    }

    // Three boxes of different height on a circle have different distances; with op="equ" all arrows are as long as the shortest one.
    [TestMethod]
    [DataRow("", false)]
    [DataRow("""<constr type="connDist" for="ch" forName="c" op="equ"/>""", true)]
    public void SharedDistance_MakesArrowsOfOneLength(string constraint, bool isShared)
    {
        using var diagram = new TestDiagram(Ring(constraint, """<param type="begPts" val="auto"/><param type="endPts" val="auto"/>"""), TestDiagram.Nodes(3));
        double[] lengths = [.. diagram.Run().Where(static shape => shape.Item.Name == "c").Select(static shape => shape.Bounds.Width.Emu / 36000.0)];
        Assert.HasCount(3, lengths);
        Assert.AreEqual(isShared, lengths.Max() - lengths.Min() < 0.01, string.Join(' ', lengths));
    }

    // srcNode is the first shape of the name on the circle, dstNode the next one after the connector (macOS 16.118.1, Radial Cycle).
    [TestMethod]
    public void NamesOnACircle_AreFoundEverywhere()
    {
        using var named = new TestDiagram(Ring(string.Empty, """<param type="dstNode" val="n"/>"""), TestDiagram.Nodes(4));
        using var plain = new TestDiagram(Ring(string.Empty, string.Empty), TestDiagram.Nodes(4));
        Assert.AreSequenceEqual(plain.Lay(), named.Lay());

        using var first = new TestDiagram(Ring(string.Empty, """<param type="srcNode" val="n"/>"""), TestDiagram.Nodes(4));
        string[] expected = [.. plain.Lay().Where(static shape => shape[0] == 'c')];
        string[] found = [.. first.Lay().Where(static shape => shape[0] == 'c')];
        Assert.AreEqual(expected[0], found[0]);
        Assert.AreNotEqual(expected[1], found[1], "this one comes from the first shape too");
    }

    private static string Text(string name, string start)
    {
        return $"""
            <forEach axis="ch" ptType="node" st="{start}" cnt="1"><layoutNode name="{name}">{Box}
            <constrLst><constr type="lMarg"/><constr type="tMarg"/><constr type="rMarg"/><constr type="bMarg"/></constrLst><ruleLst><rule type="primFontSz" val="5"/></ruleLst></layoutNode></forEach>
            """;
    }

    private static string Container(string name, string inner, string start)
    {
        return $"""<layoutNode name="{name}"><alg type="composite"/><forEach axis="ch" ptType="node" st="{start}" cnt="1"><layoutNode name="{inner}">{Box}</layoutNode></forEach></layoutNode>""";
    }

    private static string Ring(string constraints, string parameters)
    {
        return $"""
            <layoutNode name="root"><alg type="cycle"/><constrLst><constr type="w" for="ch" forName="n" val="30"/><constr type="h" for="ch" forName="n" val="10"/>
            <constr type="sibSp" val="10"/><constr type="w" for="ch" forName="c" val="10"/><constr type="h" for="ch" forName="c" val="4"/>{constraints}</constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="n">{Box}</layoutNode>
            <forEach axis="followSib" ptType="sibTrans" cnt="1" hideLastTrans="0"><layoutNode name="c"><alg type="conn">{parameters}</alg><shape type="conn"/><presOf axis="self"/></layoutNode></forEach></forEach></layoutNode>
            """;
    }
}
