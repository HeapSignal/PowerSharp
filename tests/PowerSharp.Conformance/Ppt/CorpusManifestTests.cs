// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Ppt;

/// <summary>The manifest of the PPT corpus says which program wrote each file and what it has in it (T22.26.01, TR-PPT-001). docs/corpus/ppt.md describes the corpus.</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-PPT-001")]
public sealed class CorpusManifestTests
{
    [TestMethod]
    public void EveryFile_IsListed_WithItsProgramAndFeatures()
    {
        OldFormatCorpus.Ppt.AssertFiles();
    }

    [TestMethod]
    public void EveryFeatureAndProgram_HasAFileOrAReason()
    {
        OldFormatCorpus.Ppt.AssertCoverage();
    }

    [TestMethod]
    public void EveryFile_HasItsConversionAndPictures()
    {
        OldFormatCorpus.Ppt.AssertReferences();
    }
}
