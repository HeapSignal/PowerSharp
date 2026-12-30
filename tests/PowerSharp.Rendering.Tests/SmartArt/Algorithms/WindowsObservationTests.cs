// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

/// <summary>
/// What the drawings of all layouts of PowerPoint for Windows (16.0.20729, the deck of T18.27.01) say about the engine beyond the observations of single definitions. The definitions here are our
/// own and as small as the rule allows; each test names the layouts that showed it.
/// </summary>
[TestClass]
[Requirement("TR-SMA-006")]
public sealed class WindowsObservationTests
{
    /// <summary>Segmented Process and the arrows between shapes: a length with <c>op="equ"</c> shrinks once with the flow that both items are in, not twice.</summary>
    [TestMethod]
    [Requirement("FR-SMA-194")]
    public void EqualLength_ShrinksOnceWithTheFlowOfBoth()
    {
        // 100 and 150 mm in 100 mm, of which up to 0.3 mm can stay free.
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"><param type="linDir" val="fromT"/></alg><constrLst><constr type="w" for="ch" val="20"/><constr type="h" for="ch" forName="a" refType="h"/>
            <constr type="h" for="ch" forName="b" refType="h" refFor="ch" refForName="a" op="equ" fact="1.5"/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode><layoutNode name="b"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);

        Assert.AreEqual("a 70 0.1 20 39.9|b 70 40 20 59.9", string.Join('|', shapes));
    }

    /// <summary>Bending Picture Accent List and Segmented Process: a hidden text goes into the shape after it when none before it shows its node.</summary>
    [TestMethod]
    [Requirement("FR-SMA-181")]
    [DataRow("<layoutNode name=\"t\">{0}</layoutNode><layoutNode name=\"a\">{1}</layoutNode><layoutNode name=\"b\">{1}</layoutNode>", "a:t b:")]
    [DataRow("<layoutNode name=\"a\">{1}</layoutNode><layoutNode name=\"t\">{0}</layoutNode><layoutNode name=\"b\">{1}</layoutNode>", "a:t b:")]
    [DataRow("<layoutNode name=\"a\">{1}</layoutNode><layoutNode name=\"b\">{1}</layoutNode><layoutNode name=\"t\">{0}</layoutNode>", "a: b:t")]
    public void HiddenText_GoesIntoTheNearestShapeThatShowsItsNode(string children, string expected)
    {
        children = children.Replace("{0}", "<alg type=\"tx\"/><shape type=\"rect\" hideGeom=\"1\"/><presOf axis=\"self\"/>", StringComparison.Ordinal)
            .Replace("{1}", "<alg type=\"sp\"/><shape type=\"rect\"/><presOf axis=\"self\"/>", StringComparison.Ordinal);
        using var diagram = new TestDiagram($"<layoutNode name=\"root\"><alg type=\"composite\"/><forEach axis=\"ch\" ptType=\"node\">{children}</forEach></layoutNode>", TestDiagram.Nodes(1));

        Assert.AreEqual(expected, string.Join(' ', diagram.Run().Select(static shape => $"{shape.Item.Name}:{shape.TextItem?.Name}")));
    }

    /// <summary>
    /// Gear, Segmented Cycle and Vertical Curved List: a connector finds both of its named ends in its container, also when both stand before it, and is drawn without a transition of its own.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SMA-177")]
    [DataRow("srcNode=from dstNode=to", "<presOf/>", 1)]
    [DataRow("srcNode=from dstNode=to", "<presOf axis=\"self\"/>", 1)]
    [DataRow("srcNode=from", "<presOf/>", 0)]
    [DataRow("", "<presOf/>", 0)]
    public void Connector_WithTwoNamedEndsIsDrawn(string names, string shows, int count)
    {
        string parameters = string.Concat(names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static name => name.Split('=')).Select(static name => $"<param type=\"{name[0]}\" val=\"{name[1]}\"/>"));
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="10"/><constr type="h" for="ch" val="10"/><constr type="l" for="ch" forName="to" val="90"/>
            <constr type="l" for="ch" forName="other" val="40"/><constr type="t" for="ch" forName="other" val="50"/></constrLst>
            <layoutNode name="from"><alg type="sp"/><shape type="rect"/></layoutNode><layoutNode name="to"><alg type="sp"/><shape type="rect"/></layoutNode>
            <layoutNode name="other"><alg type="sp"/><shape type="rect"/><presOf axis="ch" ptType="node" cnt="1"/></layoutNode>
            <layoutNode name="line"><alg type="conn">{parameters}<param type="begPts" val="midR"/><param type="endPts" val="midL"/></alg><shape type="conn"/>{shows}
            <constrLst><constr type="begPad"/><constr type="endPad"/></constrLst></layoutNode></layoutNode>
            """,
            1);

        string[] lines = [.. shapes.Where(static shape => shape.StartsWith("line", StringComparison.Ordinal))];
        Assert.HasCount(count, lines);
        if (count > 0)
        {
            // From the right side of the first shape to the left side of the second.
            Assert.Contains(" 80 ", lines[0]);
        }
    }
}
