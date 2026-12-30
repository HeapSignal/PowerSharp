// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>The manifest of the scene corpus (T24.26.01): the slides that the rule chooses, each with a license and its groups, and PowerPoint's picture of each once the store has them.</summary>
[TestClass]
[Requirement("TR-SCN-002")]
public sealed class SceneCorpusTests
{
    // A deck that comes into the corpus later does not change the choice: PowerPoint's pictures belong to the slides that were chosen. Only an update chooses again.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EverySlide_ShowsTheGroupsOfTheManifest()
    {
        if (SceneCorpus.Candidates() is not { } candidates)
        {
            Assert.Inconclusive("The corpus was not fetched.");
            return;
        }

        if (SnapshotMode.IsUpdateMode())
        {
            SceneCorpus.Update(SceneCorpus.Choose(candidates));
        }

        var decks = candidates.ToDictionary(static deck => deck.Id, StringComparer.Ordinal);
        foreach (SceneCorpus.Deck deck in SceneCorpus.Load())
        {
            Assert.IsTrue(decks.TryGetValue(deck.Id, out SceneCorpus.Deck? now), $"{deck.Id} is no candidate any more.");
            foreach ((int number, string[] groups) in deck.Slides)
            {
                CollectionAssert.AreEqual(now!.Slides.GetValueOrDefault(number), groups, $"{deck.Id}, slide {number}");
            }
        }
    }

    // The rule on decks of its own: the groups take turns, a deck that gave less goes first, and no deck gives more than its share.
    [TestMethod]
    public void Choose_LetsTheGroupsTakeTurns()
    {
        string[] shapes = ["shapes"];
        SceneCorpus.Deck many = new("a", string.Empty, new SortedDictionary<int, string[]>(Enumerable.Range(1, 9).ToDictionary(static number => number, _ => shapes)));
        SceneCorpus.Deck both = new("b", string.Empty, new SortedDictionary<int, string[]> { [2] = ["shapes", "text"], [5] = ["text"] });

        IReadOnlyList<SceneCorpus.Deck> chosen = SceneCorpus.Choose([many, both]);

        Assert.AreEqual("a b", string.Join(' ', chosen.Select(static deck => deck.Id)));
        CollectionAssert.AreEqual(Enumerable.Range(1, SceneCorpus.PerDeck).ToArray(), chosen[0].Slides.Keys.ToArray());
        Assert.AreEqual("2 5", string.Join(' ', chosen[1].Slides.Keys));
    }

    [TestMethod]
    public void EveryDeck_HasALicense_AndEveryGroupFiveSlides()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/manifest/team-authored.json")));
        var licenses = json.RootElement.GetProperty("entries").EnumerateArray().ToDictionary(static entry => entry.GetProperty("id").GetString()!, static entry => entry.GetProperty("license").GetString(), StringComparer.Ordinal);
        foreach (SceneCorpus.Deck deck in SceneCorpus.Decks)
        {
            CorpusFile file = CorpusApi.Default.Get(deck.Id);
            Assert.AreEqual(file.Sha256, deck.Sha256, deck.Id);
            Assert.AreEqual("MIT", licenses[deck.Id], deck.Id);
        }

        string[][] slides = [.. SceneCorpus.Decks.SelectMany(static deck => deck.Slides.Values)];
        Assert.IsGreaterThanOrEqualTo(200, slides.Length);
        foreach (string group in SceneCorpus.Groups)
        {
            Assert.IsGreaterThanOrEqualTo(5, slides.Count(groups => groups.Contains(group)), group);
        }
    }

    [TestMethod]
    public void EverySlide_HasAPictureOfPowerPoint()
    {
        using var pictures = ReferencePictures.Open(SceneCorpus.Reference, "visual-corpus");

        string[] missing = [.. SceneCorpus.Decks.SelectMany(static deck => deck.Slides.Keys.Select(number => SceneCorpus.PictureName(deck.Id, number))).Where(name => !pictures.Names.Contains(name))];

        Assert.IsEmpty(missing, string.Join(", ", missing));
    }
}
