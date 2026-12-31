// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Names and bytes of rewritten math (T19.03.03, SR-MTH-057, SR-MTH-058, FR-MTH-018).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-057")]
[Requirement("SR-MTH-058")]
public sealed class MathDeterminismTests
{
    [TestMethod]
    public void TheSameModel_GivesTheSameBytes()
    {
        byte[][] saves = [Save(), Save()];

        Assert.IsTrue(saves[0].AsSpan().SequenceEqual(saves[1]));

        static byte[] Save()
        {
            using Presentation deck = MathDeck.Load(MathDeck.Shape("<a14:m xmlns:m=\"" + OmmlReadHarness.M + "\" xmlns:w=\"" + OmmlReadHarness.W + "\">" + MathFixtures.Paragraph + "</a14:m>"), out _);
            MathDeck.Items(deck).Single().MarkContentEdited();
            deck.Slides[0].Name = "changed";
            return MathDeck.Save(deck);
        }
    }

    [TestMethod]
    public void MathReadWithOtherPrefixes_IsWrittenWithTheUsualOnes()
    {
        EquationZone zone = OmmlReadHarness.ReadZone("<q:r xmlns:q=\"" + OmmlReadHarness.M + "\"><q:t>x</q:t></q:r>", out _);

        Assert.AreEqual("<m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:r><m:t>x</m:t></m:r></m:oMath>", OmmlWriteHarness.WriteRaw(zone));
    }

    [TestMethod]
    public void AStrictDeck_HoldsStrictMath_WrittenOrKept()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + MathDeck.Zone), MathDeck.PictureFallback()), out _);
        MathDeck.Items(deck)[0].MarkContentEdited();
        deck.Slides[0].Name = "changed";

        byte[] strict = MathDeck.Save(deck, new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });

        string slide = MathDeck.PartText(strict, "ppt/slides/slide1.xml");
        Assert.DoesNotContain(OmmlReadHarness.M, slide);
        Assert.Contains(OmmlReadHarness.MStrict, slide);
        using Presentation again = MathDeck.Load(strict, out _);
        Assert.HasCount(2, MathDeck.Items(again));
        Assert.IsTrue(MathDeck.Items(again).All(static item => ((EquationZone)item.Content).Nodes.Single() is EquationFraction));
    }

    // PowerPoint 16.0 (build 20729) leaves the equations of a Strict file in the Transitional math namespace.
    [TestMethod]
    [Requirement("SR-MTH-057")]
    public void AStrictDeckWithTransitionalMath_KeepsIt_ReadOrNew()
    {
        using Presentation source = MathDeck.Load(MathDeck.Shape(MathDeck.Zone + MathDeck.Zone), out _);
        var options = new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } };
        using Presentation deck = MathDeck.Load(WithTransitionalMath(MathDeck.Save(source, options)), out _);
        MathDeck.Items(deck)[0].MarkContentEdited();
        deck.Slides[0].EnsureNotes().Text = "See ";
        deck.Slides[0].Notes!.NotesText!.Paragraphs[0].InsertItem(1, EquationItem.FromLatex("x"));

        byte[] kept = MathDeck.Save(deck);

        foreach (string name in new[] { "ppt/slides/slide1.xml", "ppt/notesSlides/notesSlide1.xml" })
        {
            string part = MathDeck.PartText(kept, name);
            Assert.Contains(OmmlReadHarness.M, part, name);
            Assert.DoesNotContain(OmmlReadHarness.MStrict, part, name);
            Assert.Contains("http://purl.oclc.org/ooxml/drawingml/main", part, name);
        }

        using Presentation again = MathDeck.Load(kept, out _);
        Assert.HasCount(2, MathDeck.Items(again));
    }

    private static byte[] WithTransitionalMath(byte[] package)
    {
        using var output = new MemoryStream();
        output.Write(package);
        string slide = MathDeck.PartText(package, "ppt/slides/slide1.xml").Replace(OmmlReadHarness.MStrict, OmmlReadHarness.M, StringComparison.Ordinal);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("ppt/slides/slide1.xml")!.Delete();
            using Stream content = zip.CreateEntry("ppt/slides/slide1.xml").Open();
            content.Write(Encoding.UTF8.GetBytes(slide));
        }

        return output.ToArray();
    }
}
