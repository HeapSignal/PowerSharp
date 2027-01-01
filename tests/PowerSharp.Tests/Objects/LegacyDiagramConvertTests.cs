// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-152")]
public sealed class LegacyDiagramConvertTests
{
    private const string Diagram =
        "<v:group id=\"_x0000_s1026\" editas=\"orgchart\" coordsize=\"4000,2000\"><v:rect style=\"left:0;top:0;width:4000;height:2000\"><v:textbox><div>Text</div></v:textbox></v:rect></v:group>";

    [TestMethod]
    public void ConvertToGroup_ReplacesTheFrameInItsPlace()
    {
        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(Diagram));
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        int index = shapes.IndexOf(shapes.OfType<LegacyDiagramShape>().Single());

        ShapeGroup group = shapes.OfType<LegacyDiagramShape>().Single().ConvertToGroup();

        Assert.AreEqual((index, "Chart of the team", "Who"), (shapes.IndexOf(group), group.Name, group.AltText));
        Assert.AreEqual("Before,Chart of the team,After", string.Join(',', shapes.Where(static shape => shape.Name is "Before" or "After" or "Chart of the team").Select(static shape => shape.Name)));
        Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(presentation));
        ShapeGroup read = loaded.Slides[0].Shapes.Shapes.OfType<ShapeGroup>().Single();
        Assert.AreEqual("Text", ((VectorShape)read.Shapes[0]).TextBody!.Paragraphs[0].Runs.Single().Text);
        Assert.AreEqual(1_000_000, read.Transform!.Offset!.Value.X.Emu);
        Assert.IsEmpty(loaded.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>());
    }

    [TestMethod]
    public void NothingToConvert_LeavesTheSlideAsItWas()
    {
        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        int count = shapes.Count;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => shapes.OfType<LegacyDiagramShape>().Single().ConvertToGroup());

        Assert.AreEqual(count, shapes.Count);
    }

    [TestMethod]
    [Requirement("FR-ODP-414")]
    public void ASaveToOdp_WritesTheShapesOfTheDiagram_AndLeavesThePresentation()
    {
        using Presentation deck = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(LegacyDiagramToSmartArtTests.Group("cycle", LegacyDiagramToSmartArtTests.Box(1028, "One"), LegacyDiagramToSmartArtTests.Box(1029, "Two"))));
        LegacyDiagramShape diagram = deck.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single();
        diagram.Name = "Cycle";
        diagram.AltText = "Two steps";
        int count = deck.Slides[0].Shapes.Shapes.Count;
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();

        deck.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });

        Assert.HasCount(count, deck.Slides[0].Shapes.Shapes);
        using var loaded = Presentation.Load(stream.ToArray());
        ShapeGroup group = Assert.IsInstanceOfType<ShapeGroup>(loaded.Slides[0].Shapes.FindByName("Cycle").Single());
        Assert.AreEqual("Two steps", group.AltText);
        string[] texts = [.. group.Shapes.OfType<VectorShape>().Select(static shape => shape.TextBody?.GetPlainText().Trim() ?? string.Empty)];
        Assert.Contains("One", texts);
        Assert.Contains("Two", texts);
        ConversionLoss loss = collector.Report!.Losses.Single(static loss => loss.Code == "PS2359");
        Assert.AreEqual(ConversionLossKind.Flattened, loss.Kind);
    }

    [TestMethod]
    public void ConvertToGroup_KeepsWhatTheFrameIs()
    {
        using Presentation deck = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(LegacyDiagramToSmartArtTests.Group("cycle", LegacyDiagramToSmartArtTests.Box(1028, "One"))));
        LegacyDiagramShape diagram = deck.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single();
        diagram.AltTextTitle = "Title";
        diagram.IsHidden = true;

        ShapeGroup group = diagram.ConvertToGroup();

        Assert.AreEqual(("Title", true), (group.AltTextTitle, group.IsHidden));
    }
}
