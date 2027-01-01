// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Ppt;

/// <summary>
/// Files of PowerPoint 97 to 2003 beside PowerPoint's pictures (T22.27.01). The step <c>visual-corpus</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> draws the PPT files of the corpus, and the ones that
/// PowerSharp wrote, for which it keeps the deck that they came from.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-PPT-008")]
public sealed class PptVisualTests
{
    // What the conversion report names as lost, or the format has not: these decks have no picture to compare.
    private static readonly string[] s_lossy = ["smartart", "math", "chartex", "3d-models", "zoom", "ink", "modern-comments"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("RR-PPT-003")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void FilesOfTheCorpus_LookAsInPowerPoint()
    {
        using var pictures = ReferencePictures.Open("ppt", "visual-corpus");
        using var run = new ReferenceRun(TestContext, "visual-ppt");
        foreach (CorpusFile file in CorpusApi.Default.Files.Where(file => file.Format == "ppt" && file.IsCached && pictures.Names.Contains(SceneCorpus.PictureName(file.Id, 1))).OrderBy(static file => file.Id, StringComparer.Ordinal))
        {
            using var deck = Presentation.Load(file.ReadAllBytes());
            Compare(run, file.Id, deck, number => pictures.Read(SceneCorpus.PictureName(file.Id, number)));
        }

        run.Finish(SceneThresholds.Load() with { Median = 0.95, FifthPercentile = 0.90 }, TestContext);
    }

    // The files that eng/windows/Old-Formats.ps1 made of the decks of the corpus (T22.26.01), with PowerPoint's pictures of them.
    [TestMethod]
    [Requirement("RR-PPT-003")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void FilesOfThePptCorpus_LookAsInPowerPoint()
    {
        using var run = new ReferenceRun(TestContext, "visual-ppt-corpus");
        int files = OldFormatPictures.Compare(run, "feature:ppt-corpus", TestContext.CancellationToken);

        TestContext.WriteLine(files + " files");
        run.Finish(SceneThresholds.Load() with { Median = 0.95, FifthPercentile = 0.90 }, TestContext);
    }

    // The requirement has only a median for these files.
    [TestMethod]
    [Requirement("RR-PPT-004")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void WrittenFiles_LookInPowerPoint_LikeTheirSource()
    {
        using var pictures = ReferencePictures.Open("ppt-written", "visual-corpus");
        using var run = new ReferenceRun(TestContext, "visual-ppt-written");
        foreach (string source in pictures.Names.Where(static name => name.EndsWith("/source.pptx", StringComparison.Ordinal)))
        {
            string name = source[..source.IndexOf('/', StringComparison.Ordinal)];
            if (s_lossy.Any(lossy => name.Contains(lossy, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            using var deck = Presentation.Load(pictures.Read(source)!);
            Compare(run, name, deck, number => pictures.Read($"{name}/slide{number}.png"));
        }

        run.Finish(SceneThresholds.Load() with { Median = 0.95, FifthPercentile = 0 }, TestContext);
    }

    private void Compare(ReferenceRun run, string id, Presentation deck, Func<int, byte[]?> read)
    {
        for (int number = 1; number <= deck.Slides.Count; number++)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            if (read(number) is { } png)
            {
                _ = run.Compare(id, number, ["format:ppt"], deck.Slides[number - 1], ExpectedPictures.Decode(png));
            }
        }
    }
}
