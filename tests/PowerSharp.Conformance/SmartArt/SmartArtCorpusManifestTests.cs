// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary><c>corpus/smartart/manifest.json</c> says what the SmartArt corpus has (T18.27.01, TR-SMA-002): it agrees with the library, the manifest of the corpus and the decks.</summary>
[TestClass]
[Requirement("TR-SMA-002")]
public sealed class SmartArtCorpusManifestTests
{
    private static readonly string[] s_cases = ["1", "3", "7", "12"];

    private static readonly JsonElement s_manifest = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "smartart", "manifest.json")));

    public static IEnumerable<string> StressDecks => SmartArtStressDecks.Ids;

    public static IEnumerable<string> LayoutDecks => Layouts().Select(static layout => layout.GetProperty("deck").GetString()!).Distinct(StringComparer.Ordinal);

    [TestMethod]
    public void EveryLayoutOfTheLibrary_HasASlideWithEachNumberOfNodes()
    {
        var found = Layouts().ToDictionary(static layout => layout.GetProperty("layout").GetString()!, StringComparer.Ordinal);
        foreach (SmartArtLayoutInfo info in SmartArtLibrary.BuiltIn.Layouts)
        {
            Assert.IsTrue(found.TryGetValue(info.UniqueId, out JsonElement layout), info.Layout + " has no slides");
            Assert.AreEqual(info.Layout.ToString(), layout.GetProperty("member").GetString());
            Assert.AreSequenceEqual(s_cases, [.. layout.GetProperty("slides").EnumerateObject().Select(static slide => slide.Name)], info.Layout.ToString());

            // The slides of a layout for pictures have some.
            Assert.IsTrue(info.PictureShapes == 0 || info.Category != SmartArtCategory.Picture || layout.GetProperty("pictures").GetInt32() > 0, info.Layout + " has no picture");
        }
    }

    [TestMethod]
    public void Files_AreThoseOfTheCorpus_WithALicenseAndAProducer()
    {
        string[] stored = [.. CorpusApi.Query("format:pptx and part:/ppt/diagrams/data#.xml and not hostile and not malformed")
            .Where(static file => file.Id.StartsWith("team-authored/smartart-", StringComparison.Ordinal) || file.HasTag("feature:smartart-libreoffice"))
            .Select(static file => file.Id)
            .Order(StringComparer.Ordinal)];
        JsonElement[] files = [.. s_manifest.GetProperty("files").EnumerateArray()];

        Assert.AreSequenceEqual(stored, [.. files.Where(static file => file.TryGetProperty("sha256", out _)).Select(Id).Order(StringComparer.Ordinal)]);
        Assert.AreSequenceEqual(SmartArtStressDecks.Ids.ToArray(), [.. files.Where(static file => !file.TryGetProperty("sha256", out _)).Select(Id)]);
        foreach (JsonElement file in files)
        {
            Assert.AreEqual(Id(file).StartsWith("public-web/", StringComparison.Ordinal) ? "MPL-2.0" : "MIT", file.GetProperty("license").GetString(), Id(file));
            Assert.IsGreaterThan(0, file.GetProperty("producer").GetString()!.Length, Id(file));
            if (file.TryGetProperty("sha256", out JsonElement hash))
            {
                Assert.AreEqual(CorpusApi.Default.Get(Id(file)).Sha256, hash.GetString(), Id(file));
            }
        }

        foreach (string list in (string[])["layouts", "colorStyles", "quickStyles", "edits"])
        {
            foreach (JsonElement entry in s_manifest.GetProperty(list).EnumerateArray())
            {
                Assert.Contains(entry.GetProperty("deck").GetString()!, stored, list);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(LayoutDecks))]
    public void Slides_HaveTheLayoutAndTheNodesThatTheManifestSays(string id)
    {
        using Presentation deck = Load(id);
        foreach (JsonElement layout in Layouts().Where(layout => layout.GetProperty("deck").GetString() == id))
        {
            foreach (JsonProperty slide in layout.GetProperty("slides").EnumerateObject())
            {
                DiagramShape frame = deck.Slides[slide.Value.GetInt32() - 1].Shapes.Descendants().OfType<DiagramShape>().Single();
                int asked = int.Parse(slide.Name, CultureInfo.InvariantCulture);
                int nodes = layout.TryGetProperty("nodes", out JsonElement limited) && limited.TryGetProperty(slide.Name, out JsonElement count) ? count.GetInt32() : asked;
                string name = $"{id} slide {slide.Value}";

                Assert.AreEqual(layout.GetProperty("layout").GetString(), frame.Diagram.Definitions!.Layout!.UniqueId, name);
                Assert.AreEqual(nodes, Count(frame.Diagram.Nodes), name);
            }
        }
    }

    [TestMethod]
    public void Styles_AreAllThere()
    {
        foreach (JsonElement entry in s_manifest.GetProperty("colorStyles").EnumerateArray())
        {
            CheckStyles(entry, static diagram => diagram.Definitions!.Colors!.UniqueId, [.. SmartArtLibrary.BuiltIn.ColorStyles.Select(static style => style.UniqueId)]);
        }

        foreach (JsonElement entry in s_manifest.GetProperty("quickStyles").EnumerateArray())
        {
            CheckStyles(entry, static diagram => diagram.Definitions!.QuickStyle!.UniqueId, [.. SmartArtLibrary.BuiltIn.QuickStyles.Select(static style => style.UniqueId)]);
        }
    }

    [TestMethod]
    [DynamicData(nameof(StressDecks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void StressDeck_KeepsItsNodes_AndComesBackWithoutADifference(string id)
    {
        byte[] content = SmartArtStressDecks.Build(id);
        using (Presentation deck = FixtureRoundTrip.Load(content))
        {
            DiagramShape[] frames = SmartArtDecks.Frames(deck);
            Assert.HasCount(SmartArtStressDecks.CountDiagrams(id), frames);
            string[] expected = [.. Texts(SmartArtStressDecks.GetNodes(id), 0)];
            foreach (DiagramShape frame in frames)
            {
                Assert.AreSequenceEqual(expected, [.. Texts(frame.Diagram.Nodes, 0)]);
            }
        }

        foreach (bool forceRewrite in (bool[])[false, true])
        {
            IRoundTripSubject subject = RoundTripSubject.Create("pptx", FixtureRoundTrip.Load, (presentation, output) => output.Write(SmartArtRoundTripTests.Save(presentation, forceRewrite)));
            RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, content);
            Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + "\n" + string.Join('\n', result.Failures.Take(20)));
        }
    }

    private static void CheckStyles(JsonElement entry, Func<SmartArtDiagram, string> style, HashSet<string> library)
    {
        string id = entry.GetProperty("deck").GetString()!;
        using Presentation deck = Load(id);
        SmartArtDiagram[] diagrams = [.. SmartArtDecks.Frames(deck).Select(static frame => frame.Diagram)];
        Assert.HasCount(entry.GetProperty("slides").GetInt32(), diagrams, id);
        Assert.IsTrue(diagrams.All(diagram => diagram.Definitions!.Layout!.UniqueId == entry.GetProperty("layout").GetString()), id);
        Assert.IsEmpty(library.Except(diagrams.Select(style), StringComparer.Ordinal), id);
    }

    private static Presentation Load(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return FixtureRoundTrip.Load(file.ReadAllBytes());
    }

    private static JsonElement.ArrayEnumerator Layouts()
    {
        return s_manifest.GetProperty("layouts").EnumerateArray();
    }

    private static string Id(JsonElement file)
    {
        return file.GetProperty("id").GetString()!;
    }

    private static int Count(IReadOnlyList<SmartArtItem> nodes)
    {
        return nodes.Sum(static node => 1 + Count(node.Children));
    }

    private static IEnumerable<string> Texts(IEnumerable<SmartArtNodeSpec> nodes, int level)
    {
        return nodes.SelectMany(node => Texts(node.Children ?? [], level + 1).Prepend($"{level} {node.Text}"));
    }

    private static IEnumerable<string> Texts(IEnumerable<SmartArtItem> nodes, int level)
    {
        return nodes.SelectMany(node => Texts(node.Children, level + 1).Prepend($"{level} {node.Text.GetPlainText()}"));
    }
}
