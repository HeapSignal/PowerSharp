// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Pptx;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Legacy diagrams. PowerPoint 16.0 cannot make one, so the markup is written by hand after ECMA-376 Part 4.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-150")]
[Requirement("FR-MED-151")]
[Requirement("SR-MED-050")]
[Requirement("IR-MED-002")]
public sealed class LegacyDiagramMappingTests
{
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Vml = "ppt/drawings/vmlDrawing1.vml";
    private const string VmlRelationships = "ppt/drawings/_rels/vmlDrawing1.vml.rels";

    internal static byte[] Deck(string diagram, byte[]? package = null)
    {
        const string Frame =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Chart of the team\" descr=\"Who\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\">"
            + "<com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s1026\"/></a:graphicData></a:graphic></p:graphicFrame>";
        const string Before = "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Before\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        const string After = "<p:sp><p:nvSpPr><p:cNvPr id=\"6\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">" + diagram + "</xml>";
        return ObjectDecks.WithShapes(
            package ?? ObjectDecks.Plain(out _, out _),
            Before + Frame + After,
            ObjectDecks.Relationship("rIdVml", Office + "vmlDrawing", "../drawings/vmlDrawing1.vml"),
            (Vml, "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing)));
    }

    [TestMethod]
    [DataRow("orgchart", LegacyDiagramKind.OrganizationChart)]
    [DataRow("cycle", LegacyDiagramKind.Cycle)]
    [DataRow("radial", LegacyDiagramKind.Radial)]
    [DataRow("stacked", LegacyDiagramKind.Pyramid)]
    [DataRow("venn", LegacyDiagramKind.Venn)]
    [DataRow("bullseye", LegacyDiagramKind.Target)]
    public void EditAs_GivesTheKind(string editAs, LegacyDiagramKind kind)
    {
        byte[] deck = Deck($"<v:group id=\"_x0000_s1026\" editas=\"{editAs}\"/>");

        LegacyDiagramShape frame = ObjectDecks.Load(deck).Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single();

        Assert.AreEqual((kind, ShapeKind.LegacyDiagram, "Chart of the team"), (frame.DiagramKind, frame.Kind, frame.Name));
    }

    // The namespace of com:legacyDrawing is one that PowerSharp reads, so a diagram is no unknown content (PS2110), which the strict policy does not load.
    [TestMethod]
    public void ADiagram_LoadsWithoutARepair()
    {
        byte[] deck = Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>");

        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx, Repair = RepairPolicy.Strict });

        Assert.HasCount(1, presentation.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>());
    }

    [TestMethod]
    public void CanvasAndUnrelatedShapes_StayUnknownFrames()
    {
        foreach (string drawing in new[] { "<v:group id=\"_x0000_s1026\" editas=\"canvas\"/>", "<v:rect id=\"_x0000_s1026\"/>", "<v:group id=\"other\" editas=\"venn\"/>", "<v:group id=\"_x0000_s1026\">" })
        {
            Presentation presentation = ObjectDecks.Load(Deck(drawing));

            Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>(), drawing);
            Assert.HasCount(1, presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicShape>(), drawing);
        }
    }

    // The frame names the VML shape and no relationship, so a copy on another page has to bring the drawing (FR-MED-151).
    [TestMethod]
    public void CopiesOnOtherPages_BringTheDrawing()
    {
        byte[] deck = Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"><v:oval style=\"left:0;top:0;width:10;height:10\"/></v:group>");
        using Presentation source = ObjectDecks.Load(deck);
        LegacyDiagramShape diagram = source.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single();
        _ = source.Slides[1].Shapes.Shapes.InsertCopy(0, diagram);
        _ = source.Slides[1].Shapes.Shapes.InsertCopy(0, diagram);
        _ = source.Slides[0].Shapes.Shapes.InsertCopy(0, diagram);
        _ = source.Slides.AddCopy(source.Slides[0]);

        byte[] saved = ObjectDecks.Save(source);

        using Presentation read = ObjectDecks.Load(saved);
        Assert.AreEqual("2 2 0 2", string.Join(' ', read.Slides.Select(static slide => slide.Shapes.Shapes.OfType<LegacyDiagramShape>().Count())));
        string[] drawings = [.. ObjectDecks.PartNames(saved).Where(static name => name.EndsWith(".vml", StringComparison.Ordinal))];
        Assert.HasCount(3, drawings, "one for each slide with a diagram");
        foreach (string drawing in drawings)
        {
            CollectionAssert.AreEqual(ObjectDecks.Part(deck, Vml), ObjectDecks.Part(saved, drawing));
        }
    }

    [TestMethod]
    public void ImportedSlide_BringsTheDrawing_AfterTheSourceIsClosed()
    {
        byte[] deck = Deck("<v:group id=\"_x0000_s1026\" editas=\"cycle\"/>");
        using var target = Presentation.Create();
        using (Presentation source = ObjectDecks.Load(deck))
        {
            _ = target.Slides.AddCopy(source.Slides[0]);
        }

        using Presentation read = ObjectDecks.Load(ObjectDecks.Save(target));

        Assert.AreEqual(LegacyDiagramKind.Cycle, read.Slides[^1].Shapes.Shapes.OfType<LegacyDiagramShape>().Single().DiagramKind);
    }

    // Strict has no VML. PowerPoint refuses a frame that is empty and an animation of a shape that is missing, and opens an empty group (FR-PPTX-184).
    [TestMethod]
    [DataRow("venn")]
    [DataRow("canvas")]
    [Requirement("FR-PPTX-184")]
    public void AsStrict_AnEmptyGroupStandsInItsPlace(string editAs)
    {
        using Presentation source = ObjectDecks.Load(Deck($"<v:group id=\"_x0000_s1026\" editas=\"{editAs}\"/>"));
        Shape diagram = source.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Chart of the team");
        _ = source.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(diagram, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
        var sink = new CollectingDiagnosticsSink();
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict }, Diagnostics = new DiagnosticsOptions { Sink = sink } });

        using Presentation read = ObjectDecks.Load(file.ToArray());

        Assert.IsTrue(sink.Diagnostics.Any(static item => item.Code.Value == "PS2116" && item.Location?.PartName?.EndsWith("slide1.xml", StringComparison.Ordinal) == true));
        Assert.AreEqual("Before, Chart of the team, After", string.Join(", ", read.Slides[0].Shapes.Shapes.Select(static shape => shape.Name).TakeLast(3)));
        var group = (ShapeGroup)read.Slides[0].Shapes.Shapes[^2];
        Assert.AreEqual((5u, "Who", 0), (group.Id, group.AltText, group.Shapes.Count));
        DeclaredTransform frame = diagram.Transform!;
        Assert.AreEqual((frame.Offset, frame.Extent), (group.Transform!.Offset, group.Transform.Extent));
        Assert.HasCount(1, read.Slides[0].Timing!.MainSequence.GetEffects(group));
        Assert.IsFalse(ObjectDecks.PartNames(file.ToArray()).Any(static name => name.EndsWith(".vml", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    public void AsStrict_IsRefusedWhenNothingMayBeDropped()
    {
        using Presentation source = ObjectDecks.Load(Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict, StrictContent = StrictContentPolicy.Fail } };

        _ = Assert.Throws<PowerSharpException>(() => source.Save(new MemoryStream(), DocumentFormat.Pptx, options));
    }

    // The diagram is a group in the binary format, and the tag has the frame, the VML drawing that it names a shape of, and the picture of that drawing (FR-PPT-370).
    [TestMethod]
    [Requirement("FR-PPT-370")]
    public void ThroughPptWithTheTag_TheDrawingComesAlong()
    {
        const string Drawing = "<v:group id=\"_x0000_s1026\" editas=\"venn\"><v:oval style=\"left:0;top:0;width:10;height:10\"><v:imagedata o:relid=\"rId7\"/></v:oval></v:group>";
        byte[] deck = ObjectDecks.Edit(
            Deck(Drawing),
            static slide => slide,
            string.Empty,
            (VmlRelationships, string.Empty, Encoding.UTF8.GetBytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + ObjectDecks.Relationship("rId7", Office + "image", "../media/diagram.png") + "</Relationships>")),
            ("ppt/media/diagram.png", "image/png", ObjectDecks.Png));
        using Presentation source = ObjectDecks.Load(deck);
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { PreserveDowngradedOoxml = true } });
        file.Position = 0;

        using var read = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Ppt });
        byte[] saved = ObjectDecks.Save(read);

        Assert.AreEqual(LegacyDiagramKind.Venn, read.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single().DiagramKind);
        using Presentation again = ObjectDecks.Load(saved);
        Assert.AreEqual(LegacyDiagramKind.Venn, again.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single().DiagramKind);
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, Vml), ObjectDecks.Part(saved, Vml));
        XElement relationship = ObjectDecks.Xml(saved, VmlRelationships).Elements().Single();
        Assert.AreEqual("rId7", relationship.Attribute("Id")?.Value);
        CollectionAssert.AreEqual(ObjectDecks.Png, ObjectDecks.Part(saved, "ppt/" + relationship.Attribute("Target")!.Value.Replace("../", string.Empty, StringComparison.Ordinal).Replace("/ppt/", string.Empty, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void SaveWithAnotherEdit_KeepsTheFrameAndTheVmlPart()
    {
        byte[] deck = Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"><v:oval style=\"left:0;top:0;width:10;height:10\"/></v:group>");
        Presentation presentation = ObjectDecks.Load(deck);
        presentation.Slides[0].Shapes.Shapes[0].Name = "Renamed";

        byte[] saved = ObjectDecks.Save(presentation);

        var frame = XName.Get("graphicFrame", "http://schemas.openxmlformats.org/presentationml/2006/main");
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, frame), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, frame));
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, Vml), ObjectDecks.Part(saved, Vml));
    }
}
