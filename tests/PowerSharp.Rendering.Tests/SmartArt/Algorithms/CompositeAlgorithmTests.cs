// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-170")]
public sealed class CompositeAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/composite");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/composite", name);
    }

    [TestMethod]
    [DataRow("l=10 t=20 w=40 h=30", "a 10 20 40 30")]
    [DataRow("l=10 t=20 r=50 b=50", "a 10 20 40 30")]
    [DataRow("r=50 b=50 w=40 h=30", "a 10 20 40 30")]
    [DataRow("ctrX=30 ctrY=35 w=40 h=30", "a 10 20 40 30")]
    [DataRow("l=10 ctrX=30 t=20 ctrY=35", "a 10 20 40 30")]
    [DataRow("r=60 rOff=-10 b=60 bOff=-10 w=40 h=30", "a 10 20 40 30")]
    [DataRow("w=40 h=30", "a 0 0 40 30")]
    [DataRow("", "a 0 0 160 100")]
    public void Edges_CentersAndSizes_GiveTheBox(string constraints, string expected)
    {
        string list = string.Concat(constraints.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static constraint =>
            $"<constr type=\"{constraint.Split('=')[0]}\" for=\"ch\" forName=\"a\" val=\"{constraint.Split('=')[1]}\"/>"));

        // The second child fills the box, so the content does not move when the children are aligned.
        string[] shapes = TestDiagram.Lay(
            $"<layoutNode name=\"root\"><alg type=\"composite\"/><constrLst>{list}</constrLst><layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode><layoutNode name=\"b\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode></layoutNode>",
            1);
        Assert.AreEqual(expected + "|b 0 0 160 100", string.Join('|', shapes));
    }

    [TestMethod]
    [Requirement("FR-SMA-182")]
    [DataRow(160, 100, "a 30 0 100 100", DisplayName = "wide")]
    [DataRow(60, 100, "a 0 20 60 60", DisplayName = "tall")]
    [DataRow(80, 80, "a 0 0 80 80", DisplayName = "square")]
    public void AspectRatio_IsKeptInTheMiddleOfTheFrame(double width, double height, string expected)
    {
        Assert.AreEqual(expected, TestDiagram.Lay(
            "<layoutNode name=\"root\"><alg type=\"composite\"><param type=\"ar\" val=\"1\"/></alg><layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode></layoutNode>", 1, width, height).Single());
    }

    [TestMethod]
    [Requirement("FR-SMA-182")]
    [DataRow(100, "a 0 20 60 60", DisplayName = "the frame has room for more than the box")]
    [DataRow(45, "a 15 7.5 30 30", DisplayName = "the frame is lower than the content, which goes back into the box (Windows 16.0.20729)")]
    public void AspectRatio_LetsTheContentUseTheRestOfTheFrame(double height, string expected)
    {
        Assert.AreEqual(expected, TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="composite"><param type="ar" val="2"/></alg><constrLst><constr type="w" for="ch" val="60"/><constr type="h" for="ch" val="60"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1,
            60,
            height).Single());
    }

    [TestMethod]
    [DataRow(0.3, false, DisplayName = "the height of the header is bounded by its width: the lower parts keep the scale of the full width")]
    [DataRow(1.1, false, DisplayName = "the bound is above the base, but below the height at the full width: the rule applies")]
    [DataRow(1.3, true, DisplayName = "the bound is above the height at the full width: the rule does not apply")]
    public void EqualPartsOfEqualUnits_KeepTheirScaleOnlyWithATightBound(double bound, bool isSame)
    {
        string[] plain = LayUnits(bound, string.Empty, string.Empty);
        string[] equal = LayUnits(bound, " op=\"equ\"", "<constr type=\"h\" for=\"des\" forName=\"low\" op=\"equ\"/>");
        Assert.HasCount(6, equal);
        Assert.AreEqual(isSame, plain.SequenceEqual(equal), string.Join('|', plain) + " / " + string.Join('|', equal));
    }

    [TestMethod]
    [DataRow(100, 60, 2, 100, 50)]
    [DataRow(100, 20, 2, 40, 20)]
    [DataRow(100, 20, 0, 100, 20)]
    [DataRow(100, 20, double.NaN, 100, 20)]
    public void FitAspect_GivesTheLargestBox(double width, double height, double ratio, double expectedWidth, double expectedHeight)
    {
        Assert.AreEqual((expectedWidth, expectedHeight), FrameFitter.FitAspect(width, height, ratio));
    }

    [TestMethod]
    [Requirement("FR-SMA-178")]
    public void Space_TakesPlaceAndDrawsNothing()
    {
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode><layoutNode name="gap"><alg type="sp"/></layoutNode><layoutNode name="b"><alg type="tx"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);
        Assert.AreEqual("a 35 40 30 20|b 95 40 30 20", string.Join('|', shapes));
    }

    private static string[] LayUnits(double bound, string equal, string group)
    {
        return TestDiagram.Lay(
            $"""
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" forName="unit" refType="w"/><constr type="h" for="ch" forName="unit" refType="h"{equal}/>{group}</constrLst>
            <forEach name="each" axis="ch" ptType="node"><layoutNode name="unit"><alg type="composite"/>
            <constrLst><constr type="w" for="ch" refType="w"/><constr type="t" for="ch" forName="head"/><constr type="h" for="ch" forName="low" refType="h" fact="0.75"/><constr type="t" for="ch" forName="low" refType="b" refFor="ch" refForName="head"/></constrLst>
            <layoutNode name="head"><alg type="sp"/><shape type="rect"/><constrLst><constr type="h" refType="w" fact="0.4"/><constr type="h" refType="w" op="lte" fact="{bound.ToString(CultureInfo.InvariantCulture)}"/></constrLst></layoutNode>
            <layoutNode name="low"><alg type="sp"/><shape type="rect"/></layoutNode></layoutNode></forEach></layoutNode>
            """,
            3,
            800,
            420);
    }
}
