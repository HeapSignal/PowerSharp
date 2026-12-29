// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.EquationDecks;

/// <summary>The math corpus has a file for every structure, property and value of Office Math and every place of math (T19.20.01, TR-MTH-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-002")]
public sealed class MathCorpusManifestTests
{
    public static IEnumerable<string> Files()
    {
        return MathDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryCase_HasAFile()
    {
        MathDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void TheCases_AreThoseOfTheSchemas()
    {
        MathDecks.Corpus.AssertComplete();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HoldsItsCases(string id)
    {
        MathDecks.Corpus.AssertCases(id);
    }
}
