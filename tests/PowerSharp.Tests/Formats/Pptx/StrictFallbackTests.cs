// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Omml;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests of the fallbacks of Strict files (FR-PPTX-183). PowerPoint writes them with the Transitional names, which it declares at the <c>mc:Fallback</c>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StrictFallbackTests
{
    private const string Slide = "ppt/slides/slide1.xml";
    private const string TransitionalP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string TransitionalA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string StrictA = "http://purl.oclc.org/ooxml/drawingml/main";
    private static readonly XNamespace s_mce = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    [TestMethod]
    [Requirement("FR-PPTX-183")]
    [DataRow(true)]
    [DataRow(false)]
    public void Save_StrictFile_KeepsTheNamesOfItsFallbacks(bool isTransitional)
    {
        byte[] strict = Save(OoxmlConformance.Strict);
        byte[] file = isTransitional ? WithTransitionalFallback(strict) : strict;
        using var deck = Presentation.Load(file);

        string written = ConformanceSelectionTests.ReadParts(ConformanceSelectionTests.Save(deck, new PptxSaveOptions { ForceRewrite = true }))[Slide];

        var slide = XDocument.Parse(written);
        XElement fallback = slide.Descendants(s_mce + "Fallback").Single();
        string[] inside = [.. fallback.Descendants().Select(static element => element.Name.NamespaceName).Distinct().Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(isTransitional ? [TransitionalA, TransitionalP] : new[] { StrictA, StrictP }, inside.Where(static name => name is TransitionalA or TransitionalP or StrictA or StrictP).ToArray());
        Assert.AreEqual(StrictP, slide.Root!.Name.NamespaceName);
        Assert.IsFalse(slide.Descendants().Except(fallback.Descendants()).Any(static element => element.Name.NamespaceName is TransitionalA or TransitionalP));
    }

    [TestMethod]
    [Requirement("FR-PPTX-183")]
    public void Save_FileWithTransitionalFallbackInTheOtherClass_HasOneFormOnly()
    {
        using var deck = Presentation.Load(WithTransitionalFallback(Save(OoxmlConformance.Strict)));
        string transitional = ConformanceSelectionTests.ReadParts(ConformanceSelectionTests.Save(deck, new PptxSaveOptions { Conformance = OoxmlConformance.Transitional }))[Slide];

        Assert.DoesNotContain("purl.oclc.org", transitional);

        // A Transitional file that becomes Strict has no form of PowerPoint to keep.
        using var other = Presentation.Load(Save(OoxmlConformance.Transitional));
        string strict = ConformanceSelectionTests.ReadParts(ConformanceSelectionTests.Save(other, new PptxSaveOptions { Conformance = OoxmlConformance.Strict }))[Slide];

        Assert.IsFalse(XDocument.Parse(strict).Descendants().Any(static element => element.Name.NamespaceName is TransitionalA or TransitionalP));
    }

    private static byte[] Save(OoxmlConformance conformance)
    {
        using Presentation deck = MathDeck.Load(string.Empty, out _);
        VectorShape shape = deck.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(8), Length.FromCentimeters(2)), "Let ");
        shape.TextBody!.Paragraphs[0].InsertItem(1, EquationItem.FromLatex("\\frac{a}{b}"));
        return ConformanceSelectionTests.Save(deck, new PptxSaveOptions { Conformance = conformance });
    }

    // The form of PowerPoint: the prefixes of the slide are declared again at the fallback.
    private static byte[] WithTransitionalFallback(byte[] package)
    {
        using var output = new MemoryStream();
        output.Write(package);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            using Stream content = zip.GetEntry(Slide)!.Open();
            string text = new StreamReader(content, Encoding.UTF8).ReadToEnd();
            string changed = text.Replace("<mc:Fallback>", $"<mc:Fallback xmlns:p=\"{TransitionalP}\" xmlns:a=\"{TransitionalA}\">", StringComparison.Ordinal);
            Assert.AreNotEqual(text, changed, "The slide has no fallback.");
            content.SetLength(0);
            content.Write(Encoding.UTF8.GetBytes(changed));
        }

        return output.ToArray();
    }
}
