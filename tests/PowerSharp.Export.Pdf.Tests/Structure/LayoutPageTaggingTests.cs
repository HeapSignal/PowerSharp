// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.06: the tags of notes pages and handouts.</summary>
[TestClass]
public sealed class LayoutPageTaggingTests
{
    [TestMethod]
    public void SaveAsPdf_NotesPagesOfPdf17_PutTheNotesInASectionTitledNotes()
    {
        byte[] file = Export(new NotesPageLayout(), PdfStandard.PdfUa1);

        // The second slide has no notes, so its page has its figure alone.
        Assert.AreEqual("Document(Sect(Figure[0] Sect(P[1] P[2])) Sect(Figure[0]))", TaggedPdf.Tree(file));
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/T(Notes)", text);
        Assert.Contains("/Alt(Slide 1)", text);
    }

    [TestMethod]
    public void SaveAsPdf_NotesPagesOfPdf20_PutTheNotesInAnAside()
    {
        byte[] file = Export(new NotesPageLayout(), PdfStandard.Pdf20);

        Assert.AreEqual("Document(Sect(Figure[0] Aside(P[1] P[2])) Sect(Figure[0]))", TaggedPdf.Tree(file));
    }

    [TestMethod]
    public void SaveAsPdf_NotesWithoutTagNotesAsAside_AreNotGathered()
    {
        byte[] file = Export(new NotesPageLayout(), PdfStandard.PdfUa1, gather: false);

        Assert.AreEqual("Document(Sect(Figure[0] P[1] P[2]) Sect(Figure[0]))", TaggedPdf.Tree(file));
    }

    [TestMethod]
    [DataRow(true, "Document(Sect(Figure[0] Sect(P[1]) Link[{OBJR/Obj}]))")]
    [DataRow(false, "Document(Sect(Figure[0] Link[{OBJR/Obj}]))")]
    public void SaveAsPdf_NotesPages_DoNotPutTheLinksOfTheSlideIntoTheNotes(bool hasNotes, string tree)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 100, 30), "Go").ClickAction = Hyperlink.ToUrl("https://example.com/a");
        if (hasNotes)
        {
            slide.EnsureNotes().Text = "First";
        }

        byte[] file = TestDeck.Export(deck, TestDeck.Plain with { Layout = new NotesPageLayout() }).File;

        // The text of the slide has a Span for its language; the figure stays one sequence all the same, because its description is read (FR-PDF-333).
        Assert.AreEqual(tree, System.Text.RegularExpressions.Regex.Replace(TaggedPdf.Tree(file), "OBJR/?Obj[^}]*", "OBJR/Obj"));

        // The words of the link are in the picture of the slide; the address alone would say little.
        Assert.Contains("/Contents(Go)", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    public void SaveAsPdf_Handout_TagsEverySlideAsAFigureAndTheRestAsArtifacts()
    {
        byte[] file = Export(new HandoutPageLayout { Kind = HandoutKind.Two, PrintSlideNumbers = true }, PdfStandard.PdfUa1);

        Assert.AreEqual("Document(Sect(Figure[0] Figure[1]))", TaggedPdf.Tree(file));
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Alt(Slide 2)", text);
        Assert.Contains("/Artifact", text);
    }

    private static byte[] Export(PageLayoutOptions layout, PdfStandard compliance, bool gather = true)
    {
        using Presentation deck = TestDeck.Create(2);
        deck.Slides[0].EnsureNotes().Text = "First\nSecond";
        PdfExportOptions options = TestDeck.Plain with
        {
            Layout = layout,
            Compliance = compliance,
            Metadata = new PdfMetadataOptions { Title = "Title", Language = "en-US" },
            Accessibility = new PdfAccessibilityOptions { TagNotesAsAside = gather },
        };
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, options);
        return output.ToArray();
    }
}
