// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>
/// The order in which assistive technology reads the parts of a line (FR-PDF-332, FR-PDF-333): that of the text, although the content of the page draws the runs from left to
/// right and the equations after them. The names and the words are written out from the texts of the decks.
/// </summary>
[TestClass]
[Requirement("FR-PDF-332")]
[Requirement("FR-PDF-333")]
public sealed class TextOrderTests
{
    [TestMethod]
    [DataRow("המכירות של ACME עלו ב-25% בשנת 2024, כך אמר Green Team במסיבה", true)]
    [DataRow("السنة 2024 كانت good للشركة", true)]
    [DataRow("The words שלום עולם mean hello and תודה 2024 רבה means thanks", false)]
    public void ALineWithBothDirections_IsReadInTheOrderOfItsText(string words, bool rightToLeft)
    {
        Assert.AreEqual("P[" + words + "]", Read(rightToLeft, 700, paragraph => paragraph.AppendRun(words)));
    }

    [TestMethod]
    [DataRow(130)]
    [DataRow(200)]
    public void ATextOfSeveralLines_IsReadLineByLine(double width)
    {
        const string Words = "המכירות של ACME Corp עלו השנה ב-25% לעומת השנה הקודמת, כך אמר Green Team בסוף המסיבה";

        Assert.AreEqual("P[" + Words + "]", Read(rightToLeft: true, width, static paragraph => paragraph.AppendRun(Words)));
    }

    [TestMethod]
    public void RunsWithFormatsOfTheirOwn_AreReadInTheOrderOfTheText()
    {
        Assert.AreEqual("P[אחת שתיים שלוש four ארבע]", Read(rightToLeft: true, 700, static paragraph =>
        {
            _ = paragraph.AppendRun("אחת ");
            _ = paragraph.AppendRun("שתיים ", new RunProperties { Bold = true });
            _ = paragraph.AppendRun("שלוש four ארבע");
        }));
    }

    [TestMethod]
    [DataRow("one\ttwo\tthree", false)]
    [DataRow("אחת\tשתיים three", false)]
    [DataRow("אחת\tשתיים\tthree four\tארבע", true)]
    public void ATab_SeparatesWordsAndKeepsTheirOrder(string words, bool rightToLeft)
    {
        // In a left-to-right line the words stand from left to right, also when both are right-to-left.
        Assert.AreEqual("P[" + words.Replace('\t', ' ') + "]", Read(rightToLeft, 700, paragraph => paragraph.AppendRun(words)));
    }

    [TestMethod]
    public void ALinkInALineWithBothDirections_IsOneElementAtItsPlace()
    {
        string text = Read(rightToLeft: true, 700, static paragraph =>
        {
            _ = paragraph.AppendRun("ראו את ");
            paragraph.AppendRun("הדוח Annual report המלא").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");
            _ = paragraph.AppendRun(" באתר");
        });

        const string Contents = "@(הדוח Annual report המלא)";
        Assert.AreEqual("P[ראו את Link[הדוח Annual report המלא] באתר]", text.Replace(Contents, string.Empty));
        Assert.AreEqual(text.IndexOf('@'), text.IndexOf(Contents, StringComparison.Ordinal), text);
        Assert.AreEqual(1, text.Count('@'), text);
    }

    [TestMethod]
    [DataRow(false, "Let ", " be positive and ", " too")]
    [DataRow(true, "יהי ", " חיובי וגם ", " כזה")]
    public void AnEquationInALine_IsReadAtItsPlace(bool rightToLeft, string before, string between, string after)
    {
        string text = Read(rightToLeft, 700, paragraph =>
        {
            _ = paragraph.AppendRun(before + between + after);
            paragraph.InsertMath(before.Length + between.Length, EquationItem.FromLatex("y"));
            paragraph.InsertMath(before.Length, EquationItem.FromLatex("x"));
        });

        Assert.AreEqual($"P[{before}Formula=x[]{between}Formula=y[]{after}]", Regex.Replace(text, @"(Formula=\w)\[.*?\]", "$1[]"));
    }

    [TestMethod]
    public void TextAfterASpan_HasASequenceOfItsOwn()
    {
        // The Span of the space at the end of a line, and that of another language.
        byte[] file = Export(rightToLeft: false, 130, static paragraph =>
        {
            _ = paragraph.AppendRun("Words that take more than one line and ");
            _ = paragraph.AppendRun("un peu de texte", new RunProperties { Language = "fr-FR" });
            _ = paragraph.AppendRun(" at the end");
        });

        var open = new Stack<(bool IsContent, bool HadSpan)>();
        int spans = 0;
        foreach (Match token in Regex.Matches(ExportedPdf.ContentStreams(file).Single(), @"/(\w+)\s*(?:<<(?:[^<>]|<[^<>]*>)*>>\s*BDC|BMC)|\bEMC\b|\bBT\b"))
        {
            switch (token.Value)
            {
                case "BT":
                    Assert.IsFalse(open.Peek().HadSpan, "Text follows a Span in one sequence.");
                    break;
                case "EMC":
                    if (!open.Pop().IsContent)
                    {
                        spans++;
                        open.Push(open.Pop() with { HadSpan = true });
                    }

                    break;
                default:
                    open.Push((token.Groups[1].Value != "Span", false));
                    break;
            }
        }

        Assert.IsGreaterThan(2, spans);
        Assert.IsEmpty(open);
    }

    [TestMethod]
    [DataRow("Two lines\nof a title", false)]
    [DataRow("כותרת אחת\nשורה שנייה", true)]
    public void ATitleOfTwoParagraphs_KeepsTheirWordsApart(string words, bool rightToLeft)
    {
        using var deck = Presentation.Create();
        VectorShape title = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(10, 20, 700, 90), words);
        title.Placeholder = new Placeholder(PlaceholderRole.Title);
        foreach (Paragraph paragraph in title.TextBody!.Paragraphs)
        {
            paragraph.Properties.RightToLeft = rightToLeft;
        }

        Assert.AreEqual("H1[" + words.Replace('\n', ' ') + "]", Body(TestDeck.Export(deck).File));
    }

    [TestMethod]
    public void AFigure_IsOneSequence()
    {
        using var deck = Presentation.Create();
        ChartShape chart = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, TestDeck.Box(10, 20, 400, 300));
        chart.AltText = "Sales by quarter";

        // Each label of the chart is a run with a language, whose Span ends the sequence of a paragraph.
        Assert.StartsWith("Document(Sect(Figure[0] Table(", TaggedPdf.Tree(TestDeck.Export(deck).File));
    }

    [TestMethod]
    public void TheParagraphsOfABuildStep_AreReadInTheOrderOfTheirText()
    {
        // The last page of the slide, the only one with a structure, draws the text range by range when a paragraph is gone or changed.
        const string Mixed = "אחת ABC שתיים שלוש four five ארבע";
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        VectorShape box = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 20, 150, 300), "Words that take more than one line of text\none\ttwo\n" + Mixed + "\nLet  be positive\nlast");
        IReadOnlyList<Paragraph> paragraphs = box.TextBody!.Paragraphs;
        paragraphs[2].Properties.RightToLeft = true;
        paragraphs[3].InsertMath(4, EquationItem.FromLatex("x"));
        AnimationSequence main = slide.GetOrCreateTiming().MainSequence;
        _ = main.AddEffect(paragraphs[4], EffectPresets.Resolve(AnimationPreset.Appear, effectClass: EffectClass.Exit), EffectTrigger.OnClick);

        byte[] file = TestDeck.Export(deck, TestDeck.Plain with { PagePerBuildStep = true }).File;

        const string Read = "P[Words that take more than one line of text]P[one two]P[" + Mixed + "]P[Let Formula=x[] be positive]";
        string text = Regex.Replace(PdfTextExtractor.ExtractStructure(file), @"(Formula=\w)\[.*?\]", "$1[]");
        Assert.AreEqual("Document[Sect[" + Read + "]]", text);
    }

    private static string Read(bool rightToLeft, double width, Action<Paragraph> write)
    {
        return Body(Export(rightToLeft, width, write));
    }

    private static byte[] Export(bool rightToLeft, double width, Action<Paragraph> write)
    {
        using var deck = Presentation.Create();
        VectorShape box = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(10, 20, width, 200));
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        paragraph.Properties.RightToLeft = rightToLeft;
        write(paragraph);
        return TestDeck.Export(deck).File;
    }

    private static string Body(byte[] file)
    {
        string text = PdfTextExtractor.ExtractStructure(file);
        const string Start = "Document[Sect[";
        Assert.StartsWith(Start, text);
        return text[Start.Length..^2];
    }
}
