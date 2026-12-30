// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Visual;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The slides of the scene corpus against PowerPoint's pictures, with the limits of <c>scene-thresholds.json</c> and a report for each slide (T24.26.02). <see cref="SceneCorpus"/> has the
/// slides (T24.26.01). Without PowerPoint's pictures of them the comparison is inconclusive; the other tests run the same code on a deck and pictures of their own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-002")]
public sealed class SceneVisualTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void SceneCorpus_ReachesTheThresholds()
    {
        using var pictures = ReferencePictures.Open(SceneCorpus.Reference, "visual-corpus");
        using var run = new ReferenceRun(TestContext, "visual-scene");
        int missing = 0;
        foreach (SceneCorpus.Deck entry in SceneCorpus.Decks)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            using Presentation deck = SceneCorpus.Load(entry.Id);
            foreach ((int number, string[] groups) in entry.Slides)
            {
                if (pictures.Read(SceneCorpus.PictureName(entry.Id, number)) is { } png)
                {
                    _ = run.Compare(entry.Id, number, groups, deck.Slides[number - 1], ExpectedPictures.Decode(png));
                }
                else
                {
                    missing++;
                }
            }
        }

        Assert.AreEqual(0, missing, "Slides of the manifest have no picture.");
        run.Finish(SceneThresholds.Load(), TestContext);
    }

    [TestMethod]
    public void ThresholdsOfTheRepository_AreThoseOfTheSpecification()
    {
        var thresholds = SceneThresholds.Load();

        Assert.AreEqual((0.95, 0.90), (thresholds.Median, thresholds.FifthPercentile));
        Assert.AreEqual(Thresholds.Milestone2.TruthMedian, thresholds.Median);
        Assert.AreEqual(new SceneLimits(Thresholds.Release.TruthMedian, Thresholds.Release.TruthFifthPercentile!.Value), thresholds.Release);
    }

    // The whole way with a deck of the test: equal pictures pass, and one with another shape fails and has its picture of the differences.
    [TestMethod]
    public void ASlideThatLooksDifferent_FailsTheRun_AndIsInTheReport()
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = Deck(Blue);
        using Presentation other = Deck(Orange);
        for (int i = 0; i < 60; i++)
        {
            _ = AddShape(other.Slides[1], "more", PresetShape.Star5, 20 + (i % 10 * 90), 20 + (i / 10 * 85), 60, 60, Green);
        }

        var options = new RenderOptions { Fonts = TestFonts.Options };

        ReferenceRun same = Compare(deck);
        same.Finish(SceneThresholds.Load());
        ReferenceRun changed = Compare(other);
        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => changed.Finish(SceneThresholds.Load()));

        Assert.IsTrue(same.Scores.All(static score => score.Ssim == 1));
        Assert.Contains("The fifth percentile of the SSIM is", failure.Message);
        string report = File.ReadAllText(Path.Combine(folder.Path, "ssim.md"));
        Assert.Contains("| test/deck#2 | ", report);
        Assert.Contains("| [picture](test-deck-2.png) | feature:shapes |", report);
        Assert.IsTrue(File.Exists(Path.Combine(folder.Path, "test-deck-2.png")));
        Assert.HasCount(2, JsonSerializer.Deserialize<SceneScore[]>(File.ReadAllText(Path.Combine(folder.Path, "ssim.json")), JsonSerializerOptions.Web)!);

        ReferenceRun Compare(Presentation expected)
        {
            var run = new ReferenceRun(folder.Path);
            for (int number = 1; number <= deck.Slides.Count; number++)
            {
                _ = run.Compare("test/deck", number, ["feature:shapes"], deck.Slides[number - 1], ReferenceRun.Render(expected.Slides[number - 1], options), options);
            }

            return run;
        }
    }

    [TestMethod]
    public void AnException_LeavesASlideOut_AsLongAsItIsNeeded()
    {
        SceneScore[] scores = [.. Enumerable.Range(1, 20).Select(static number => new SceneScore($"a#{number}", number == 3 ? 0.7 : 0.98, [], "a.png"))];
        var plain = SceneThresholds.Load();
        SceneThresholds With(string slide, double ssim)
        {
            return plain with { Exceptions = [new SceneException(slide, ssim, "a reason", "https://github.com/o/r/issues/7")] };
        }

        Assert.AreEqual("The fifth percentile of the SSIM is 0.7000, below 0.9.", plain.Judge(scores).Single());
        Assert.IsEmpty(With("a#3", 0.65).Judge(scores));
        Assert.Contains("below the 0.75 of its exception", With("a#3", 0.75).Judge(scores).Single());
        Assert.Contains("remove its exception", With("a#4", 0.65).Judge(scores)[^1]);
        Assert.Contains("is about no slide of the run", With("b#1", 0.65).Judge(scores)[^1]);
        Assert.Contains("The median SSIM is 0.9400, below 0.95.", string.Join('\n', plain.Judge([new SceneScore("a#1", 0.94, [], "a.png")])));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("later")]
    [DataRow("https://example.org/o/r/issues/7")]
    [DataRow("https://github.com/o/r/pull/7")]
    [DataRow("https://github.com/o/r/issues/new")]
    public void AnExceptionWithoutAnIssue_IsRefused(string issue)
    {
        Assert.ThrowsExactly<JsonException>(() => SceneThresholds.Parse(
            $$"""{ "median": 0.95, "fifthPercentile": 0.9, "release": { "median": 0.97, "fifthPercentile": 0.92 }, "exceptions": [{ "slide": "a#1", "ssim": 0.5, "reason": "x", "issue": "{{issue}}" }] }"""));
    }

    private static Presentation Deck(PowerSharp.Primitives.Colors.ColorSpec color)
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            _ = AddShape(AddSlide(deck), "shape", PresetShape.Rectangle, 560, 200, 300, 260, color);
        }

        return deck;
    }
}
