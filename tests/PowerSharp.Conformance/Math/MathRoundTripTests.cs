// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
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
}
