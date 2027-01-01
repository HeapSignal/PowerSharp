// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
public sealed class StyleChangeTests
{
    [TestMethod]
    public void LayoutChange_KeepsNodesAndTheirFormatting()
    {
        using Presentation presentation = CreateDeck(out SmartArtDiagram diagram);
        var fill = new SolidFill(ColorSpec.FromScheme(ThemeColorName.Accent2));
        diagram.Nodes[0].Format.Primary.Fill = fill;
        string[] ids = [.. diagram.GetAllNodes().Select(static node => node.ModelId)];

        diagram.SetLayout(SmartArtLayout.BasicProcess);

        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        CollectionAssert.AreEqual(ids, diagram.GetAllNodes().Select(static node => node.ModelId).ToArray());
        Assert.AreEqual(fill, diagram.Nodes[0].Format.Primary.Fill);
        Assert.IsNull(diagram.Nodes[1].Format.Primary.Fill);
    }

    [TestMethod]
    [Requirement("FR-SMA-054")]
    public void LayoutChange_StartsWithNewShapes_AlsoUnderTheSameName()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Shown("item", On("self", "node"))));
        using var deck = new LayoutKit.Deck("A B", root);
        SmartArtDiagram diagram = deck.Diagram;
        SmartArtShapeFormat shape = diagram.Nodes[0].Format.Primary;
        var fill = new SolidFill(ColorSpec.FromScheme(ThemeColorName.Accent2));
        shape.Fill = fill;
        shape.Placement = new CustomPlacement(Angle: Angle.FromDegrees(30));
        shape.SetGeometry(PresetShape.Ellipse);
        diagram.SetReversed(true);
        diagram.Nodes[0].SetText("one");
        diagram.Nodes[0].Text.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(20);

        diagram.SetLayout(new LayoutDefinition(root) { UniqueId = diagram.Definitions!.Layout!.UniqueId });

        Assert.IsTrue(diagram.IsReversed, "The same layout again is no change.");

        diagram.SetLayout(new LayoutDefinition(root) { UniqueId = "urn:test:other" });

        SmartArtShapeFormat changed = diagram.Nodes[0].Format.Primary;
        Assert.AreEqual("item", changed.PresentationName);
        Assert.AreEqual(fill, changed.Fill);
        Assert.AreEqual(new CustomPlacement(CustomText: true), changed.Placement);
        Assert.IsNull(changed.Geometry);
        Assert.IsFalse(diagram.IsReversed);
    }

    [TestMethod]
    [Requirement("FR-SMA-056")]
    public void AnotherColorStyle_TakesFillLineEffectsAndTextColor_AndAQuickStyleAlso3D()
    {
        using Presentation presentation = CreateDeck(out SmartArtDiagram diagram);
        SmartArtItem node = diagram.Nodes[0];
        SmartArtShapeFormat shape = node.Format.Primary;
        RunProperties text = node.Text.Paragraphs[0].Runs.First().Properties;
        var deep = new Shape3D(null, null, null, null, new Bevel3D(null, null, null), null, null, null);
        SetAll();

        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);

        Assert.AreEqual((null, null, null, null), (shape.Fill, shape.Line, shape.Effects, text.Fill));
        Assert.AreEqual((deep, Length.FromPoints(20), true), (shape.Shape3D, text.Size, text.Bold));
        Assert.AreEqual(Angle.FromDegrees(30), shape.Placement.Angle);
        SetAll();

        diagram.SetQuickStyle(SmartArtQuickStyle.WhiteOutline);

        Assert.AreEqual((null, null, null, null, null), (shape.Fill, shape.Line, shape.Effects, shape.Shape3D, text.Fill));
        Assert.AreEqual((Length.FromPoints(20), true), (text.Size, text.Bold));
        Assert.AreEqual(Angle.FromDegrees(30), shape.Placement.Angle);

        void SetAll()
        {
            var fill = new SolidFill(ColorSpec.FromScheme(ThemeColorName.Accent2));
            (shape.Fill, shape.Line, shape.Effects, shape.Shape3D) = (fill, new LineProperties(Length.FromPoints(3)), new EffectList(Glow: new Glow(fill.Color, Length.FromPoints(5))), deep);
            shape.Placement = shape.Placement with { Angle = Angle.FromDegrees(30) };
            (text.Fill, text.Size, text.Bold) = (fill, Length.FromPoints(20), true);
        }
    }

    [TestMethod]
    public void WithoutKeeping_FormattingIsCleared()
    {
        using Presentation presentation = CreateDeck(out SmartArtDiagram diagram);
        diagram.Nodes[0].Format.Primary.Fill = new SolidFill(ColorSpec.FromScheme(ThemeColorName.Accent2));

        diagram.SetLayout(SmartArtLayout.BasicBlockList, new LayoutChangeOptions(KeepNodeFormatting: false));

        Assert.IsNull(diagram.Nodes[0].Format.Primary.Fill);
    }

    [TestMethod]
    public void UnavailableLayout_LeavesTheDiagramUnchanged()
    {
        using Presentation presentation = CreateDeck(out SmartArtDiagram diagram);
        long version = presentation.Version;

        // Custom stands for layouts that the library does not know, so it never has a definition.
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => diagram.SetLayout(SmartArtLayout.Custom));

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(SmartArtLayout.BasicBlockList, diagram.Layout);
    }

    [TestMethod]
    public void ChangesOfALoadedDiagram_AreWrittenToItsParts()
    {
        using Presentation created = CreateDeck(out _);
        using Presentation loaded = SmartArtDeck.Reload(created);
        SmartArtDiagram diagram = loaded.Slides[0].Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;

        diagram.SetLayout(SmartArtLayout.BasicProcess);
        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
        diagram.SetQuickStyle(SmartArtQuickStyle.WhiteOutline);
        using Presentation again = SmartArtDeck.Reload(loaded);
        SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;

        Assert.AreEqual(SmartArtLayout.BasicProcess, read.Layout);
        Assert.AreEqual(SmartArtColorStyle.DarkFill, read.ColorStyle);
        Assert.AreEqual(SmartArtQuickStyle.WhiteOutline, read.QuickStyle);
        Assert.AreEqual(SmartArtLayout.BasicProcess, SmartArtLibrary.BuiltIn.IdentifyLayout(read.Definitions!.Layout!.UniqueId));
        Assert.AreEqual(SmartArtColorStyle.DarkFill, SmartArtLibrary.BuiltIn.IdentifyColors(read.Definitions.Colors!.UniqueId));
        Assert.AreEqual(SmartArtQuickStyle.WhiteOutline, SmartArtLibrary.BuiltIn.IdentifyQuickStyle(read.Definitions.QuickStyle!.UniqueId));
    }

    [TestMethod]
    public void ChangesAfterTheFirstSaveOfANewDiagram_AreWritten()
    {
        using Presentation presentation = CreateDeck(out SmartArtDiagram diagram);
        using Presentation first = SmartArtDeck.Reload(presentation);

        diagram.SetLayout(SmartArtLayout.BasicProcess);
        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;

        Assert.AreEqual(SmartArtLayout.BasicProcess, read.Layout);
        Assert.AreEqual(diagram.Definitions!.Layout!.UniqueId, read.Definitions!.Layout!.UniqueId);
        Assert.AreEqual(diagram.Definitions.Colors!.UniqueId, read.Definitions.Colors!.UniqueId);
    }

    private static Presentation CreateDeck(out SmartArtDiagram diagram)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Point2D.Zero, new Size2D(new Length(6_096_000), new Length(4_064_000)));
        diagram = slide.Shapes.Shapes.AddSmartArt(bounds, options: new SmartArtCreateOptions { Nodes = [new("a"), new("b")] }).Diagram;
        return presentation;
    }
}
