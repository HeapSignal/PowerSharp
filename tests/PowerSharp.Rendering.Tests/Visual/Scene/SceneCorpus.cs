// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Diagnostics;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The slides of the corpus that stand for chapter 24 (T24.26.01): <c>corpus/visual/scene/manifest.json</c>, and the rule that chose them. The rule reads the markup without the library, so that a
/// fault of the library cannot hide a slide.
/// </summary>
internal static class SceneCorpus
{
    /// <summary>The tag of PowerPoint's pictures without <c>feature:</c> and <c>-reference</c>.</summary>
    public const string Reference = "scene";

    /// <summary>The number of slides that the rule stops at.</summary>
    public const int Count = 240;

    /// <summary>The slides of one deck at most: some decks have a hundred slides of the same kind.</summary>
    public const int PerDeck = 6;

    private const string ManifestPath = "corpus/visual/scene/manifest.json";

    // What brings up a question or a notice when PowerPoint opens a deck, or needs a person.
    private static readonly string[] s_loud = ["macros", "activex", "encrypted", "signed", "external", "hostile", "malformed", "password", "linked"];

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Lazy<Deck[]> s_decks = new(static () => Load());

    /// <summary>The groups of functions of chapter 24 section 4 that a picture of a slide can show, in the order of the choice.</summary>
    public static IReadOnlyList<string> Groups { get; } = ["composition", "background", "shapes", "text", "effects", "pictures", "tables", "charts", "smartart", "math", "objects", "links"];

    public static IReadOnlyList<Deck> Decks => s_decks.Value;

    /// <summary>Reads the manifest again.</summary>
    public static Deck[] Load()
    {
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(RepositoryFiles.Path(ManifestPath)), s_json)!.Decks;
    }

    /// <summary>Loads a deck, or ends the test inconclusive when the store was not fetched.</summary>
    public static Presentation Load(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive($"{id} is not in the corpus cache.");
        }

        return Presentation.Load(file.ReadAllBytes());
    }

    /// <summary>The path of a picture in the archive of PowerPoint's pictures.</summary>
    public static string PictureName(string id, int slide)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{id[(id.IndexOf('/', StringComparison.Ordinal) + 1)..]}/slide{slide}.png");
    }

    /// <summary>
    /// Chooses the slides. The groups take turns; the one whose turn it is takes the first slide that has it, that nobody took, and whose deck gave the fewest slides, the decks in the order of
    /// their IDs. A deck gives at most <see cref="PerDeck"/> slides, and the choice ends with <see cref="Count"/> slides or when no group finds another.
    /// </summary>
    public static IReadOnlyList<Deck> Choose(IReadOnlyList<Deck> candidates)
    {
        var chosen = candidates.ToDictionary(static deck => deck.Id, static _ => new SortedDictionary<int, string[]>(), StringComparer.Ordinal);
        int count = 0;
        for (bool found = true; found && count < Count;)
        {
            found = false;
            foreach (string group in Groups.TakeWhile(_ => count < Count))
            {
                Deck? deck = candidates
                    .Where(deck => chosen[deck.Id].Count < PerDeck && deck.Slides.Any(slide => slide.Value.Contains(group) && !chosen[deck.Id].ContainsKey(slide.Key)))
                    .OrderBy(deck => chosen[deck.Id].Count).ThenBy(static deck => deck.Id, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (deck is null)
                {
                    continue;
                }

                (int number, string[] groups) = deck.Slides.First(slide => slide.Value.Contains(group) && !chosen[deck.Id].ContainsKey(slide.Key));
                chosen[deck.Id].Add(number, groups);
                count++;
                found = true;
            }
        }

        return [.. candidates.Where(deck => chosen[deck.Id].Count > 0).Select(deck => deck with { Slides = chosen[deck.Id] })];
    }

    /// <summary>The decks that the rule may take, with the groups of all their slides; <see langword="null"/> when a deck is not in the cache.</summary>
    public static IReadOnlyList<Deck>? Candidates()
    {
        CorpusFile[] files =
        [
            .. CorpusApi.Default.Files
                .Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.Format == "pptx" && file.OpensWithoutRepair && !file.Tags.Any(static tag => s_loud.Any(loud => tag.Contains(loud, StringComparison.OrdinalIgnoreCase))))
                .OrderBy(static file => file.Id, StringComparer.Ordinal),
        ];
        return files.Any(static file => !file.IsCached) ? null : [.. files.Select(static file => new Deck(file.Id, file.Sha256, Scan(file.ReadAllBytes())))];
    }

    private static string Write(IReadOnlyList<Deck> decks)
    {
        IEnumerable<string> lines = decks.Select(static deck => "    " + JsonSerializer.Serialize(deck, s_json));
        return $$"""
            {
              "description": "The slides of the scene corpus (T24.26.01, TR-SCN-002). README.md has the rule that chose them; POWERSHARP_UPDATE_SNAPSHOTS=1 with SceneCorpusTests writes this file.",
              "license": "MIT",
              "decks": [
            {{string.Join(",\n", lines)}}
              ]
            }

            """.ReplaceLineEndings("\n");
    }

    public static void Update(IReadOnlyList<Deck> decks)
    {
        File.WriteAllText(RepositoryFiles.Path("corpus/visual/scene") + "/manifest.json", Write(decks));
    }

    // The groups of each slide in the order of the show. Hidden slides are left out.
    private static SortedDictionary<int, string[]> Scan(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        SortedDictionary<int, string[]> result = [];
        if (zip.GetEntry("ppt/presentation.xml") is null || zip.GetEntry("ppt/_rels/presentation.xml.rels") is null)
        {
            return result;
        }

        var targets = Xml(zip, "ppt/_rels/presentation.xml.rels").Elements().ToDictionary(static one => (string)one.Attribute("Id")!, static one => (string)one.Attribute("Target")!, StringComparer.Ordinal);
        int number = 0;
        XElement presentation = Xml(zip, "ppt/presentation.xml");
        foreach (XElement slide in presentation.Elements(presentation.Name.Namespace + "sldIdLst").Elements(presentation.Name.Namespace + "sldId"))
        {
            number++;
            string target = targets[slide.Attributes().Single(static attribute => attribute.Name.LocalName == "id" && attribute.Name.NamespaceName.Length > 0).Value];
            string path = target.StartsWith('/') ? target[1..] : "ppt/" + target;
            if (zip.GetEntry(path) is null)
            {
                continue;
            }

            XElement root = Xml(zip, path);
            string[] groups = [.. Groups.Where(group => Has(root, group))];
            if (groups.Length > 0 && (string?)root.Attribute("show") is not ("0" or "false"))
            {
                result.Add(number, groups);
            }
        }

        return result;
    }

    private static bool Has(XElement root, string group)
    {
        return group switch
        {
            "composition" => root.Descendants().Any(static element => element.Name.LocalName == "ph"),
            "background" => root.Descendants().Any(static element => element.Name.LocalName is "bgPr" or "bgRef"),
            "shapes" => root.Descendants().Any(static element => element.Name.LocalName is "prstGeom" or "custGeom" && element.Parent!.Parent!.Name.LocalName is "sp" or "cxnSp"),
            "text" => root.Descendants().Any(static element => element.Name.LocalName == "t" && element.Value.Length > 0 && element.Ancestors().Any(static parent => parent.Name.LocalName == "sp")),
            "effects" => root.Descendants().Any(static element => element.Name.LocalName is "scene3d" or "sp3d" or "effectDag" || (element.Name.LocalName == "effectLst" && element.HasElements)),
            "pictures" => root.Descendants().Any(static element => element.Name.LocalName == "blip"),
            "tables" => root.Descendants().Any(static element => element.Name.LocalName == "tbl"),
            "charts" => Data(root, "chart"),
            "smartart" => Data(root, "diagram"),
            "math" => root.Descendants().Any(static element => element.Name.LocalName == "oMath"),
            "objects" => root.Descendants().Any(static element => element.Name.LocalName is "oleObj" or "audioFile" or "videoFile" or "contentPart" or "sldZm" or "sectionZm" or "summaryZm" or "model3d"),
            "links" => root.Descendants().Any(static element => element.Name.LocalName is "hlinkClick"),
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };

        static bool Data(XElement root, string kind)
        {
            return root.Descendants().Any(element => element.Name.LocalName == "graphicData" && ((string?)element.Attribute("uri"))?.Contains(kind, StringComparison.Ordinal) == true);
        }
    }

    private static XElement Xml(ZipArchive zip, string name)
    {
        using Stream content = zip.GetEntry(name)!.Open();
        return XDocument.Load(content).Root!;
    }

    /// <summary>A deck of the manifest.</summary>
    /// <param name="Id">The ID in the corpus.</param>
    /// <param name="Sha256">The hash of the file.</param>
    /// <param name="Slides">The numbers of the slides with the groups that each shows.</param>
    internal sealed record Deck(string Id, string Sha256, SortedDictionary<int, string[]> Slides);

    private sealed record Manifest(Deck[] Decks);
}
