// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.TextFit;

[TestClass]
[Requirement("FR-SMA-193")]
[Requirement("FR-SMA-194")]
public sealed class SharedSizeTests
{
    private const string Group = """<constr type="w" for="ch" val="40"/><constr type="h" for="ch" val="50"/><constr type="primFontSz" for="ch" op="equ" val="65"/>""";
    private const string Shrinks = """<rule type="primFontSz" val="5"/>""";

    // 40 mm are 113.39 pt, which is 5 times 22.7.
    [TestMethod]
    public void Group_TakesTheSmallestSize()
    {
        using TestDiagram diagram = Create();
        _ = diagram.Run();
        Assert.AreEqual("22 22 22", Sizes(diagram));
    }

    // The text of the second shape keeps its 30 pt, and the others are as large as the first of them allows: 4 characters in 113.39 pt.
    [TestMethod]
    public void TextWithASizeOfItsOwn_IsInNoGroup()
    {
        using TestDiagram diagram = Create();
        SmartArtItem node = diagram.Diagram.GetAllNodes()[1];
        FitTestDeck.SetSize(node.Text, 30);
        SmartArtPoint point = PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Instances.Where(static instance => instance.LayoutNode.Name == "t").ElementAt(1).Existing!;
        point.PropertySet!.CustomPlacement = new PointCustomPlacement { CustomText = true };
        _ = diagram.Run();
        Assert.AreEqual("56 30 56", Sizes(diagram));
        Assert.IsTrue(diagram.Fit[1].Overflows);
    }

    // PowerPoint writes custT on the node and not on the presentation point.
    [TestMethod]
    public void TextOfANodeWithASizeOfItsOwn_IsInNoGroup()
    {
        using TestDiagram diagram = Create();
        KeepSize(diagram.Diagram.GetAllNodes()[1], 30);
        _ = diagram.Run();
        Assert.AreEqual("56 30 56", Sizes(diagram));
    }

    // Measured in PowerPoint for Windows 16.0.20729: beside a text with a size of its own, one without has 36 pt whatever the constraints say, and the shape is in no group.
    [TestMethod]
    public void TextBesideOneWithASizeOfItsOwn_HasTheDefaultSize()
    {
        using var diagram = new TestDiagram(
            Row(Group, Shrinks).Replace("axis=\"self\"", "axis=\"desOrSelf\" ptType=\"node\"", StringComparison.Ordinal),
            [new SmartArtNodeSpec("aaaa", [new SmartArtNodeSpec("bb"), new SmartArtNodeSpec("cc")]), new SmartArtNodeSpec("dddd")]);
        KeepSize(diagram.Diagram.GetAllNodes()[1], 12);
        IReadOnlyList<OutputShape> shapes = diagram.Run();
        Assert.AreEqual("36 12 36", string.Join(' ', shapes[0].Text.Select(static paragraph => FormattableString.Invariant($"{paragraph.Source.Inlines[0].Style.SizePt}"))));
        Assert.AreEqual("36 56", Sizes(diagram));
    }

    private static void KeepSize(SmartArtItem node, double size)
    {
        FitTestDeck.SetSize(node.Text, size);
        (node.Point.PropertySet ??= new PointPropertySet()).CustomPlacement = new PointCustomPlacement { CustomText = true };
    }

    private static TestDiagram Create()
    {
        return new TestDiagram(Row(Group, Shrinks), [new SmartArtNodeSpec("aaaa"), new SmartArtNodeSpec("bbbbbbbbbb"), new SmartArtNodeSpec("cc")]);
    }

    private static string Sizes(TestDiagram diagram)
    {
        return string.Join(' ', diagram.Fit.Select(static report => FormattableString.Invariant($"{report.FontSizePt}")));
    }
    // Shapes beside each other, with margins of 0.
    private static string Row(string constraints, string rules)
    {
        return $"""
            <layoutNode name="root"><alg type="lin"/><constrLst>{constraints}</constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="t"><alg type="tx"/><shape type="rect"/><presOf axis="self"/>
            <constrLst><constr type="lMarg"/><constr type="tMarg"/><constr type="rMarg"/><constr type="bMarg"/></constrLst><ruleLst>{rules}</ruleLst></layoutNode></forEach></layoutNode>
            """;
    }
}
