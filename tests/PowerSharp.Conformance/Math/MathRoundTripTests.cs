// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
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

    // PowerPoint 16.0 (build 20729) leaves the equations of a Strict file in the Transitional math namespace; math-notes-resaved-strict and math-structures-resaved-strict of the store are such files.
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
        FeatureCorpus.AssertRoundTrip(id, strict.ToArray(), "pptx");
    }
}
