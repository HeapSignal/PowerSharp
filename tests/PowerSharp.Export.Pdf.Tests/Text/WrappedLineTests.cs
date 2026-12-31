// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>
/// The white space between the words on both sides of a line end (ISO 32000-2 section 14.8.2.6.2). It has no glyph, but a reader that follows the structure
/// joins the pieces of a paragraph as they are.
/// </summary>
[TestClass]
[Requirement("FR-PDF-190")]
public sealed class WrappedLineTests
{
    [TestMethod]
    public void TaggedText_HasASpace_WhereALineEndsBetweenWords()
    {
        const string Words = "The quick brown fox jumps over the lazy dog and runs away";
        using var deck = Presentation.Create();
        VectorShape box = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(20, 20, 130, 200), Words);
        _ = box.TextBody!.Paragraphs[0].AppendLineBreak();
        _ = box.TextBody.Paragraphs[0].AppendRun("home");

        byte[] file = TestDeck.Export(deck).File;

        string text = PdfTextExtractor.Extract(file)[0].Text;
        Assert.IsGreaterThan(3, text.TrimEnd('\n').Split('\n').Length, "The text wraps.");
        Assert.AreEqual(Words + " home", text.Replace("\n", string.Empty));
    }
    [TestMethod]
    [Requirement("FR-PDF-333")]
    [DataRow("מצגת זו נוצרה בשנה זו והיא כוללת שורות של טקסט", true)]
    [DataRow("This box says מצגת זו נוצרה בשנה זו and goes on in English", false)]
    public void ALineWithRightToLeftText_EndsWithASpaceOfItsOwn(string words, bool rightToLeft)
    {
        using var deck = Presentation.Create();
        VectorShape box = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(20, 20, 130, 200), words);
        box.TextBody!.Paragraphs[0].Properties.RightToLeft = rightToLeft;

        string text = PdfTextExtractor.Extract(TestDeck.Export(deck).File)[0].Text;

        Assert.AreEqual(words, text.Replace("\n", string.Empty));
    }
}
