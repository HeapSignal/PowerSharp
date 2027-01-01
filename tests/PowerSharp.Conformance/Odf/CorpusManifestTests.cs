// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Odf;

/// <summary>The manifest of the ODF corpus says which program wrote each file and what it has in it (T23.25.01, TR-ODP-001). docs/corpus/odf.md describes the corpus.</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-ODP-001")]
public sealed class CorpusManifestTests
{
    [TestMethod]
    public void EveryFile_IsListed_WithItsProgramAndFeatures()
    {
        OldFormatCorpus.Odf.AssertFiles();
    }

    [TestMethod]
    public void EveryFeatureAndProgram_HasAFileOrAReason()
    {
        OldFormatCorpus.Odf.AssertCoverage();
    }

    [TestMethod]
    public void EveryFile_HasItsConversionAndPictures()
    {
        OldFormatCorpus.Odf.AssertReferences();
    }
}
