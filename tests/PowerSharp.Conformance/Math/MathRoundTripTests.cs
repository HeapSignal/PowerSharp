// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.EquationDecks;

/// <summary>The equation deck and every corpus deck with math, written part by part from the model, have no semantic difference (T19.20.02, TR-MTH-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-MTH-002")]
public sealed class MathRoundTripTests
{
    private static readonly IRoundTripSubject s_pptx = RoundTripSubject.Create(
        "pptx",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    public static IEnumerable<string> Listed()
    {
        return MathDecks.Corpus.Ids();
    }

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and el:m:oMath and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Listed))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Rewrite_FileOfTheMathCorpus_ChangesNothing(string id)
    {
        MathDecks.Corpus.AssertRoundTrip(id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void LoadAndSave_DeckWithMath_ChangesNothing(string id)
    {
        if (!CorpusApi.Default.Get(id).IsCached)
        {
            Assert.Inconclusive("The file is not in the corpus cache.");
        }

        new RoundTripHarness(s_pptx, PptxNormalizations.Profile).RunIds([id]).AssertSucceeded();
    }

    // PowerPoint 16.0 (build 20729) leaves the equations of a Strict file in the Transitional math namespace, and the fallbacks beside them in the Transitional namespaces, with the declarations on each
    // element where the file that it read had them so; math-notes-resaved-strict and math-structures-resaved-strict of the store are such files.
    [TestMethod]
    [DataRow("generated/math-notes")]
    [DataRow("generated/math-places")]
    [DataRow("generated/math-structures")]
    [Requirement("SR-MTH-057")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Rewrite_StrictDeckWithTransitionalMath_ChangesNothing(string id)
    {
        using var deck = Presentation.Load(MathDecks.Corpus.ReadAllBytes(id));
        using var strict = new MemoryStream();
        deck.Save(strict, DocumentFormat.Pptx, new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
        int count = 0;
        int fallbacks = 0;
        using (var zip = new ZipArchive(strict, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToList())
            {
                string text;
                using (var reader = new StreamReader(entry.Open()))
                {
                    text = reader.ReadToEnd();
                }

                string changed = text.Replace("http://purl.oclc.org/ooxml/officeDocument/math", "http://schemas.openxmlformats.org/officeDocument/2006/math", StringComparison.Ordinal);
                changed = WithTransitionalFallbacks(changed, ref fallbacks);
                if (changed.Length != text.Length)
                {
                    count++;
                    using Stream content = entry.Open();
                    content.SetLength(0);
                    content.Write(System.Text.Encoding.UTF8.GetBytes(changed));
                }
            }
        }

        Assert.IsGreaterThan(0, count, "No part has math.");
        Assert.IsGreaterThan(0, fallbacks, "No part has a fallback.");
        FeatureCorpus.AssertRoundTrip(id, strict.ToArray(), "pptx");
    }

    private static string WithTransitionalFallbacks(string xml, ref int count)
    {
        if (!xml.Contains("<mc:Fallback", StringComparison.Ordinal))
        {
            return xml;
        }

        var document = XDocument.Parse(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        foreach (XElement element in document.Descendants().Where(static element => element.Name.LocalName == "Fallback").SelectMany(static fallback => fallback.Descendants()).ToList())
        {
            count++;
            element.Name = Transitional(element.Name);
            XAttribute[] attributes = [.. element.Attributes().Select(static attribute => attribute.IsNamespaceDeclaration ? attribute : new XAttribute(Transitional(attribute.Name), attribute.Value))];
            element.ReplaceAttributes(attributes);
            if (element.Name.NamespaceName.EndsWith("/main", StringComparison.Ordinal) && element.Name.NamespaceName.Contains("/2006/", StringComparison.Ordinal))
            {
                element.SetAttributeValue(XNamespace.Xmlns + (element.Name.NamespaceName.Contains("drawingml", StringComparison.Ordinal) ? "a" : "p"), element.Name.NamespaceName);
            }

            if (attributes.Any(static attribute => attribute.Name.NamespaceName.EndsWith("/relationships", StringComparison.Ordinal)))
            {
                element.SetAttributeValue(XNamespace.Xmlns + "r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            }
        }

        return document.Declaration + document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

        static XName Transitional(XName name)
        {
            return XName.Get(name.LocalName, name.NamespaceName.Replace("http://purl.oclc.org/ooxml/drawingml/", "http://schemas.openxmlformats.org/drawingml/2006/", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/presentationml/", "http://schemas.openxmlformats.org/presentationml/2006/", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/officeDocument/", "http://schemas.openxmlformats.org/officeDocument/2006/", StringComparison.Ordinal));
        }
    }
}
