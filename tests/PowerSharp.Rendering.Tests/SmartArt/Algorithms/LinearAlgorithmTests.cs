// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-171")]
public sealed class LinearAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/linear");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/linear", name);
    }

    // Three items of 30 by 20 mm in a box of 160 by 100 mm.
    [TestMethod]
    [DataRow("fromL", "35 40|65 40|95 40")]
    [DataRow("fromR", "95 40|65 40|35 40")]
    [DataRow("fromT", "65 20|65 40|65 60")]
    [DataRow("fromB", "65 60|65 40|65 20")]
    public void Direction_OrdersTheItems(string direction, string expected)
    {
        Assert.AreEqual(expected, Places(Lay($"<param type=\"linDir\" val=\"{direction}\"/>", 30, 20, 3)));
    }

    [TestMethod]
    [DataRow("l", "t", "0 0|30 0")]
    [DataRow("ctr", "mid", "50 40|80 40")]
    [DataRow("r", "b", "100 80|130 80")]
    public void Alignment_PlacesTheRowInTheBox(string horizontal, string vertical, string expected)
    {
        Assert.AreEqual(expected, Places(Lay($"<param type=\"horzAlign\" val=\"{horizontal}\"/><param type=\"vertAlign\" val=\"{vertical}\"/>", 30, 20, 2)));
    }

    // The first is 20 mm high and the second 60 mm.
    [TestMethod]
    [DataRow("t", "50 20|80 20")]
    [DataRow("ctr", "50 40|80 20")]
    [DataRow("b", "50 60|80 20")]
    public void ChildAlignment_PlacesTheItemsAcrossTheRow(string alignment, string expected)
    {
        Assert.AreEqual(expected, Places(TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="lin"><param type="nodeVertAlign" val="{(alignment == "ctr" ? "mid" : alignment)}"/></alg>
            <constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" forName="a" val="20"/><constr type="h" for="ch" forName="b" val="60"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode><layoutNode name="b"><alg type="tx"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1)));
    }

    [TestMethod]
    [DataRow("2D", 40)]
    [DataRow("1D", 50)]
    public void Overflow_ScalesBothDimensionsOrTheLengthAlone(string fallback, double height)
    {
        // Two items of 100 by 50 mm. As in PowerPoint, up to 0.3 mm of the box can stay free.
        double[] second = [.. Lay($"<param type=\"fallback\" val=\"{fallback}\"/>", 100, 50, 2)[1].Split(' ')[1..].Select(static value => double.Parse(value, CultureInfo.InvariantCulture))];
        Assert.AreEqual(80, second[0], 0.2);
        Assert.AreEqual((100 - height) / 2, second[1], 0.2);
        Assert.AreEqual(80, second[2], 0.2);
        Assert.AreEqual(height, second[3], 0.2);
    }

    /// <summary>
    /// A container without a width takes that of its content in a row (macOS 16.118.1, Table Hierarchy). Sizes that an item above the composite gives to the content have no effect, so
    /// nothing is left to draw then (Windows 16.0.20729).
    /// </summary>
    [TestMethod]
    [DataRow("", "<constr type=\"w\" for=\"ch\" forName=\"a\" val=\"30\"/><constr type=\"h\" for=\"ch\" forName=\"a\" val=\"20\"/>", "50 40|80 40")]
    [DataRow("<constr type=\"w\" for=\"des\" forName=\"a\" val=\"30\"/><constr type=\"h\" for=\"des\" forName=\"a\" val=\"20\"/>", "", "")]
    public void Row_GivesAContainerWithoutAWidthThatOfItsContent(string ofTheRoot, string ofTheGroup, string expected)
    {
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="lin"/><constrLst>{ofTheRoot}</constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="group"><alg type="composite"/><constrLst>{ofTheGroup}</constrLst><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></layoutNode></forEach></layoutNode>
            """,
            2);
        Assert.AreEqual(expected, Places(shapes));
    }

    /// <summary>
    /// A height with <c>op="equ"</c> follows the one that another item was drawn with, when that item comes first (macOS 16.118.1, the bands of Labeled Hierarchy). Without
    /// <c>op</c> it follows the declared one.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SMA-193")]
    [DataRow(" op=\"equ\"", 25)]
    [DataRow("", 50)]
    public void EqualHeight_FollowsTheDrawnHeightOfAnEarlierItem(string operation, double expected)
    {
        string[] shapes = TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" forName="row" val="60"/><constr type="h" for="ch" forName="row" val="50"/>
            <constr type="w" for="des" forName="a" val="60"/><constr type="h" for="des" forName="a" val="50"/>
            <constr type="l" for="ch" forName="b" val="70"/><constr type="w" for="ch" forName="b" val="20"/><constr type="h" for="ch" forName="b" refType="h" refFor="des" refForName="a"{operation}/></constrLst>
            <layoutNode name="row"><alg type="lin"><param type="linDir" val="fromT"/></alg><forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            <layoutNode name="b"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            2);
        Assert.AreEqual(expected, double.Parse(shapes[^1].Split(' ')[4], System.Globalization.CultureInfo.InvariantCulture), 0.5);
    }

    private static string[] Lay(string parameters, double width, double height, int nodes)
    {
        return TestDiagram.Lay(
            FormattableString.Invariant(
                $"""
                <layoutNode name="root"><alg type="lin">{parameters}</alg><constrLst><constr type="w" for="ch" val="{width}"/><constr type="h" for="ch" val="{height}"/></constrLst>
                <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
                """),
            nodes);
    }

    private static string Places(string[] shapes)
    {
        return string.Join('|', shapes.Select(static shape => string.Join(' ', shape.Split(' ')[1..3])));
    }
}
