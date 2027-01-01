// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Odf;

/// <summary>The files of the ODF corpus beside the pictures that LibreOffice made of them (T23.25.06): <c>OdpVisualTests</c> draws the other OpenDocument files of the corpus with the LibreOffice of the computer.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-ODP-008")]
public sealed class OdfCorpusVisualTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("RR-ODP-004")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void FilesOfTheOdfCorpus_LookAsInLibreOffice()
    {
        using var run = new ReferenceRun(TestContext, "visual-odf-corpus");
        int files = OldFormatPictures.Compare(run, "feature:odf-corpus", TestContext.CancellationToken);

        TestContext.WriteLine(files + " files");
        run.Finish(SceneThresholds.Load() with { Median = 0.95, FifthPercentile = 0.90 }, TestContext);
    }
}
