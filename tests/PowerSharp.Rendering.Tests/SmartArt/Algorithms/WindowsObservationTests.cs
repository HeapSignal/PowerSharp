// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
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
    [Requirement("FR-SMA-154")]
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

    /// <summary>
    /// Equation with three nodes in 800 by 420 pt: circles of 178.3 pt with spaces of 14.5 pt beside the signs. The constraint of the spaces refers to the first item of the transition, which is such a
    /// space, and takes the width that the constraint before it gave to all items of the transition. Without that the spaces have no width and the circles 192.2 pt.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SMA-153")]
    public void LengthThatRefersToItsOwnItems_TakesTheValueOfTheConstraintBefore()
    {
        using var diagram = new TestDiagram(
            """
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" ptType="node" refType="w"/><constr type="w" for="ch" ptType="sibTrans" refType="w" refFor="ch" refPtType="node" fact="0.58"/>
            <constr type="w" for="ch" forName="space" refType="w" refFor="ch" refPtType="sibTrans" fact="0.14"/></constrLst><forEach axis="ch" ptType="node">
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/><presOf axis="self"/><constrLst><constr type="h" refType="w"/></constrLst></layoutNode>
            <forEach axis="followSib" ptType="sibTrans" cnt="1"><layoutNode name="space"><alg type="sp"/></layoutNode><layoutNode name="sign"><alg type="sp"/><shape type="rect"/><constrLst><constr type="h" refType="w"/></constrLst></layoutNode>
            <layoutNode name="space"><alg type="sp"/></layoutNode></forEach></forEach></layoutNode>
            """,
            TestDiagram.Nodes(3));

        OutputShape[] shapes = [.. diagram.Run(800 * 25.4 / 72, 420 * 25.4 / 72)];

        Assert.AreEqual("a sign a sign a", string.Join(' ', shapes.Select(static shape => shape.Item.Name)));
        foreach (OutputShape circle in shapes.Where(static shape => shape.Item.Name == "a"))
        {
            Assert.AreEqual(178.3, circle.Bounds.Width.Emu / 12700.0, 0.1);
        }

        for (int i = 1; i < shapes.Length; i++)
        {
            Assert.AreEqual(14.5, (shapes[i].Bounds.X - shapes[i - 1].Bounds.X - shapes[i - 1].Bounds.Width).Emu / 12700.0, 0.1);
        }
    }

    /// <summary>Arrow Ribbon and Balance: an <c>sp</c> item without a size in a <c>composite</c> is as large as the box, also for a length that refers to it.</summary>
    [TestMethod]
    [Requirement("FR-SMA-153")]
    public void SpaceInAComposite_HasTheSizeOfTheBox()
    {
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" forName="a" refType="h" refFor="ch" refForName="a" fact="0.5"/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);

        Assert.AreEqual("a 55 0 50 100", string.Join('|', shapes));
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

    /// <summary>Vertical Box List: a container with the height INF is as high as its content.</summary>
    [TestMethod]
    [Requirement("FR-SMA-153")]
    public void InfiniteHeight_IsThatOfTheContent()
    {
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"><param type="linDir" val="fromT"/></alg><constrLst><constr type="w" for="ch" val="20"/><constr type="h" for="ch" forName="row" val="INF"/>
            <constr type="h" for="des" forName="a" val="30"/><constr type="h" for="ch" forName="b" val="10"/></constrLst>
            <layoutNode name="row"><alg type="lin"/><layoutNode name="a"><alg type="sp"/><shape type="rect"/><constrLst><constr type="w" val="20"/></constrLst></layoutNode></layoutNode>
            <layoutNode name="b"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);

        Assert.AreEqual("a 70 30 20 30|b 70 60 20 10", string.Join('|', shapes));
    }

    /// <summary>Vertical Box List and Accent Process: a length that follows a font size keeps to it, whatever a bound says that refers to an item further down.</summary>
    [TestMethod]
    [Requirement("FR-SMA-154")]
    [DataRow("refType=\"primFontSz\" refFor=\"ch\" refForName=\"a\"", 40)]
    [DataRow("val=\"40\"", 10)]
    public void LengthOfAFontSize_IsNotBoundByAnItemBelow(string height, double expected)
    {
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="20"/><constr type="primFontSz" for="ch" forName="a" val="40"/><constr type="h" for="ch" forName="a" val="20"/>
            <constr type="h" for="ch" forName="b" {height}/><constr type="h" for="ch" forName="b" refType="h" refFor="des" refForName="a" op="lte" fact="0.5"/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode><layoutNode name="b"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);

        Assert.EndsWith(FormattableString.Invariant($" 20 {expected}"), shapes[1]);
    }

    /// <summary>Target List and Vertical Picture List: a circle whose height is equal to its width stays round when the box cuts its height. A plain reference does not hold it.</summary>
    [TestMethod]
    [Requirement("FR-SMA-154")]
    [DataRow("op=\"equ\"", "a 30 0 100 100")]
    [DataRow("", "a 20 0 120 100")]
    public void EqualSides_AreCutTogether(string op, string expected)
    {
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="120"/><constr type="h" for="ch" refType="w" refFor="ch" refForName="a" {op}/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);

        Assert.AreEqual(expected, string.Join('|', shapes));
    }

    /// <summary>Horizontal Picture List: two sides that bound each other are both as long as the shorter one.</summary>
    [TestMethod]
    [Requirement("FR-SMA-155")]
    [DataRow(60, 30)]
    [DataRow(30, 60)]
    public void SidesThatBoundEachOther_AreBothTheShorter(double width, double height)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="{width}"/><constr type="h" for="ch" val="{height}"/>
            <constr type="h" for="ch" refType="w" refFor="ch" refForName="a" op="lte"/><constr type="w" for="ch" refType="h" refFor="ch" refForName="a" op="lte"/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            TestDiagram.Nodes(1));

        Assert.AreEqual("a 65 35 30 30", string.Join('|', diagram.Lay()));
        Assert.AreEqual(string.Empty, diagram.Codes);
    }

    /// <summary>Vertical Picture List and Alternating Flow: a row that shrinks counts what is in a composite, not the box that the content leaves free.</summary>
    [TestMethod]
    [Requirement("FR-SMA-171")]
    public void ShrinkingRow_CountsTheContentOfAComposite()
    {
        // 2 x 60 + 40 mm of content in 100 mm; the boxes are 100 mm high each.
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"><param type="linDir" val="fromT"/></alg><constrLst><constr type="w" for="ch" val="50"/><constr type="h" for="ch" forName="box" val="100"/>
            <constr type="h" for="ch" forName="gap" val="40"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="box"><alg type="composite"/><constrLst><constr type="h" for="ch" refType="w" op="equ" fact="1.2"/><constr type="h" for="ch" refType="h" op="lte"/></constrLst>
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            <forEach axis="followSib" ptType="sibTrans" cnt="1"><layoutNode name="gap"><alg type="sp"/><shape/></layoutNode></forEach></forEach></layoutNode>
            """,
            2);

        Assert.AreEqual("a 55 0 50 37.5|a 55 62.5 50 37.5", string.Join('|', shapes));
    }

    /// <summary>Basic Pyramid: a level in a container gets its trapezoid also when no node has text beside the pyramid.</summary>
    [TestMethod]
    [Requirement("FR-SMA-174")]
    public void PyramidLevel_InAContainerHasItsPartWithoutAccents()
    {
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="pyra"><param type="linDir" val="fromB"/><param type="txDir" val="fromT"/><param type="pyraAcctPos" val="aft"/><param type="pyraLvlNode" val="level"/><param type="pyraAcctBkgdNode" val="back"/></alg><constrLst><constr type="pyraAcctRatio" val="0"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="part"><alg type="composite"/><layoutNode name="level"><alg type="sp"/><shape type="trapezoid"/></layoutNode></layoutNode></forEach></layoutNode>
            """,
            2);

        Assert.AreEqual("level 40 0 80 50|level 0 50 160 50", string.Join('|', shapes));
    }

    /// <summary>Organization charts, Repeating Bending Process and Diverging Radial: connectors of lines have the labels of lines, and the text of a connector has the label of the connector.</summary>
    [TestMethod]
    [Requirement("FR-SMA-140")]
    [DataRow("<param type=\"dim\" val=\"1D\"/>", "", "sibTrans1D1 sibTrans1D1")]
    [DataRow("", "", "sibTrans2D1 sibTrans2D1")]
    [DataRow("", "styleLbl=\"bgSibTrans2D1\"", "bgSibTrans2D1 bgSibTrans2D1")]
    public void Connector_HasTheLabelOfItsDimension(string dimension, string label, string expected)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst><forEach axis="ch" ptType="node">
            <layoutNode name="a"><alg type="sp"/><shape type="rect"/><presOf axis="self"/></layoutNode>
            <forEach axis="followSib" ptType="sibTrans" cnt="1"><layoutNode name="line" {label}><alg type="conn">{dimension}</alg><shape type="conn"/><presOf axis="self"/>
            <layoutNode name="words"><alg type="tx"/><shape type="rect" hideGeom="1"/><presOf axis="self"/></layoutNode></layoutNode></forEach></forEach></layoutNode>
            """,
            TestDiagram.Nodes(2));

        LayoutItem line = diagram.Run().First(static shape => shape.Item.Name == "line").Item;
        Assert.AreEqual(expected, $"{line.Instance.StyleLabel} {line.Children[0].Instance.StyleLabel}");
    }

    /// <summary>Upward Arrow Process: a layout node that hides its geometry only in one branch of a condition is filled in the other one.</summary>
    [TestMethod]
    [Requirement("FR-SMA-113")]
    [DataRow("0", false)]
    [DataRow("1", true)]
    public void ShapeOfTheOtherBranch_IsFilled(string count, bool isHidden)
    {
        using var deck = new SmartArtTestDeck();
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="composite"/><forEach axis="ch" ptType="node"><layoutNode name="a" styleLbl="node1"><alg type="tx"/><choose><if axis="self" ptType="node" func="cnt" op="equ" val="{count}">
            <shape type="rect" hideGeom="1"/></if><else><shape type="rect"/></else></choose><presOf axis="self"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(1));
        SmartArtDefinitions own = diagram.Diagram.Definitions!;
        SmartArtDefinitions styled = deck.Diagram.Definitions!;
        diagram.Diagram.Definitions = new SmartArtDefinitions(() => own.Layout, () => styled.QuickStyle, () => styled.Colors);

        Assert.IsTrue(diagram.Diagram.TryRefreshDrawing(new SmartArtLayoutService(), out _, CancellationToken.None));
        Assert.AreEqual(isHidden, diagram.Diagram.Drawing!.Shapes.Single().Properties.Fill is NoFill);
    }
}
