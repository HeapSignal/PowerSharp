// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Writes the generated decks of the feature corpora for PowerPoint, which opens them and saves them again: the corpus then has PowerPoint's own markup for what only a generated deck had (T14.25.01).
/// The decks that need a repair, and the controls, which start a server, are left out.
/// </summary>
[TestClass]
public sealed class CorpusDeckTests
{
    public static IEnumerable<(string Area, string Id)> Decks =>
        from corpus in new[] { PictureDecks.Corpus, MathDecks.Corpus, FormattingDecks.Corpus, ShapeDecks.Corpus, TableDecks.Corpus, MediaObjectDecks.Corpus }
        from id in corpus.UndamagedIds()
        where id.StartsWith(FeatureCorpus.GeneratedPrefix, StringComparison.Ordinal) && !id.EndsWith("objects-controls", StringComparison.Ordinal)
        select (corpus.Area, id);

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void GeneratedDeck_LoadsWithoutARepair(string area, string id)
    {
        FeatureCorpus corpus = new[] { PictureDecks.Corpus, MathDecks.Corpus, FormattingDecks.Corpus, ShapeDecks.Corpus, TableDecks.Corpus, MediaObjectDecks.Corpus }.Single(corpus => corpus.Area == area);
        byte[] content = corpus.ReadAllBytes(id);

        PowerPointDecks.Write("corpora/" + area, id[FeatureCorpus.GeneratedPrefix.Length..] + ".pptx", content);

        using var loaded = Presentation.Load(content);
        // PS2110 repairs nothing: it says that markup of an unknown namespace was kept, which two of the decks have on purpose.
        string[] repairs = [.. loaded.LoadReport.Repairs.Where(static repair => repair.Code.ToString() != "PS2110").Select(static repair => repair.Code + " " + repair.Description)];
        Assert.IsEmpty(repairs, string.Join('\n', repairs));
    }
}
