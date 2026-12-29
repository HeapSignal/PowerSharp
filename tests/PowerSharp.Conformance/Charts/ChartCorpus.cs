// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// The decks of the chart round trips and what each chart in them has (T16.02.01), from <c>corpus/charts/roundtrip/manifest.json</c>. A tag names a preset, a layout, an extension of table 5.9 of spec 16, a kind of
/// user shape, a kind of workbook or link, a shared part or the Strict form. The tags are read from the markup without the library, but for the preset, which is the type that the model finds.
/// </summary>
internal static class ChartCorpus
{
    public const string GeneratedPrefix = "generated/";

    private const string Filtering = "{02D57815-91ED-43CB-92C2-25804820EDAC}";
    private const string Labels = "{CE6537A1-D6FC-4F65-9D91-7224C49458BB}";
    private const string C16R2 = "http://schemas.microsoft.com/office/drawing/2015/06/chart";

    private static readonly JsonSerializerOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Lock s_update = new();

    private static bool s_isUpdated;

    private static readonly Dictionary<string, string> s_prefixes = new(StringComparer.Ordinal)
    {
        ["http://schemas.microsoft.com/office/drawing/2007/8/2/chart"] = "c14",
        ["http://schemas.microsoft.com/office/drawing/2012/chart"] = "c15",
        ["http://schemas.microsoft.com/office/drawing/2014/chart"] = "c16",
        ["http://schemas.microsoft.com/office/drawing/2017/03/chart"] = "c16r3",
        ["http://schemas.microsoft.com/office/powerpoint/2012/main"] = "p15",
    };

    // The rows of table 5.9 that a list of extensions holds: the element, the URI and the elements that can have it.
    private static readonly Dictionary<string, (string Uri, string[] Hosts)> s_extensions = new(StringComparer.Ordinal)
    {
        ["c14:invertSolidFillFmt"] = ("{6F2FDCE9-48DA-4B69-8628-5D25D57E5C99}", ["ser"]),
        ["c14:pivotOptions"] = ("{781A3756-C4B2-4CAC-9D66-4F8BD8637D16}", ["chartSpace"]),
        ["c15:datalabelsRange"] = (Filtering, ["ser"]),
        ["c15:filteredSeriesTitle"] = (Filtering, ["ser"]),
        ["c15:filteredCategoryTitle"] = (Filtering, ["ser"]),
        ["c15:categoryFilterExceptions"] = (Filtering, ["ser"]),
        ["c15:filteredBarSeries"] = (Filtering, ["barChart", "bar3DChart"]),
        ["c15:filteredLineSeries"] = (Filtering, ["lineChart", "line3DChart", "stockChart"]),
        ["c15:filteredAreaSeries"] = (Filtering, ["areaChart", "area3DChart"]),
        ["c15:filteredPieSeries"] = (Filtering, ["pieChart", "pie3DChart", "doughnutChart", "ofPieChart"]),
        ["c15:filteredRadarSeries"] = (Filtering, ["radarChart"]),
        ["c15:filteredScatterSeries"] = (Filtering, ["scatterChart"]),
        ["c15:filteredBubbleSeries"] = (Filtering, ["bubbleChart"]),
        ["c15:filteredSurfaceSeries"] = (Filtering, ["surfaceChart", "surface3DChart"]),
        ["c15:fullRef"] = (Filtering, ["strRef", "numRef", "multiLvlStrRef"]),
        ["c15:levelRef"] = (Filtering, ["strRef", "numRef", "multiLvlStrRef"]),
        ["c15:formulaRef"] = (Filtering, ["strRef", "numRef", "multiLvlStrRef"]),
        ["c15:layout"] = (Labels, ["dLbl"]),
        ["c15:dlblFieldTable"] = (Labels, ["dLbl"]),
        ["c15:showDataLabelsRange"] = (Labels, ["dLbls", "dLbl"]),
        ["c15:spPr"] = (Labels, ["dLbls", "dLbl"]),
        ["c15:showLeaderLines"] = (Labels, ["dLbls"]),
        ["c15:leaderLines"] = (Labels, ["dLbls"]),
        ["c16:uniqueId"] = ("{C3380CC4-5D6E-409C-BE32-E72D297353CC}", ["ser", "dPt", "dLbl"]),
        ["c16:pivotOptions16"] = ("{E28EC0CA-F0BB-4C9C-879D-F8772B89E7AC}", ["chartSpace"]),
        ["c15:pivotSource"] = ("{723BEF56-08C2-4564-9609-F4CBC75E7E54}", ["chartSpace"]),
        ["c15:numFmt"] = ("{F40574EE-89B7-4290-83BB-5DA773EAF853}", ["catAx", "valAx", "dateAx", "serAx"]),
        ["c15:autoCat"] = ("{E218EAE0-A670-482B-9A64-EF95B99D9540}", ["strLit"]),
        ["c16r3:dataDisplayOptions16"] = ("{56B9EC1D-385E-4148-901F-78D8002777C0}", ["chart"]),
    };

    /// <summary>Gets every tag that a chart of the corpus must have (TR-CHM-001).</summary>
    public static IReadOnlyList<string> Wanted { get; } =
    [
        .. Enum.GetValues<ChartVariant>().Where(static type => type != ChartVariant.Unknown).Select(static type => "preset:" + type),
        .. new[] { "boxWhisker", "clusteredColumn", "funnel", "paretoLine", "regionMap", "sunburst", "treemap", "waterfall" }.Select(static layout => "layout:" + layout),
        .. s_extensions.Keys.Select(static name => "ext:" + name), "ext:c14:style", "ext:c16r2", "ext:p15:chartTrackingRefBased", "ext:other",
        .. new[] { "sp", "grpSp", "graphicFrame", "cxnSp", "pic", "relSizeAnchor", "absSizeAnchor" }.Select(static name => "user-shape:" + name),
        "link:oleObject", "link:package", "workbook:xlsx", "workbook:xlsm", "workbook:xltx", "workbook:xlsb", "workbook:bin", "workbook:none", "style-parts",
        "shared:chart", "shared:chartStyle", "shared:chartColorStyle", "shared:chartUserShapes", "shared:package", "strict",
    ];

    public static string ManifestPath => Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "charts", "roundtrip", "manifest.json");

    /// <summary>Gives the IDs of the listed files.</summary>
    public static IEnumerable<string> Ids()
    {
        return Read().Select(static file => file.Id);
    }

    /// <summary>Gives the IDs of the listed files with a chart that has a tag.</summary>
    /// <param name="tag">The start of the tag.</param>
    public static IEnumerable<string> Ids(string tag)
    {
        return Read().Where(file => file.Charts.Any(chart => chart.Tags.Any(one => one.StartsWith(tag, StringComparison.Ordinal)))).Select(static file => file.Id);
    }

    /// <summary>Gives the bytes of a listed file; the test is inconclusive when the corpus was not fetched.</summary>
    public static byte[] ReadAllBytes(string id)
    {
        if (id.StartsWith(GeneratedPrefix, StringComparison.Ordinal))
        {
            return ChartDecks.All[id[GeneratedPrefix.Length..]]();
        }

        CorpusFile file = Corpus.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    /// <summary>Reads the manifest. In update mode it is written first, from the whole corpus.</summary>
    public static IReadOnlyList<ChartFile> Read()
    {
        if (SnapshotMode.IsUpdateMode())
        {
            Update();
        }

        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
        return
        [
            .. manifest.RootElement.GetProperty("files").EnumerateArray().Select(static file => new ChartFile(
                file.GetProperty("id").GetString()!,
                file.TryGetProperty("sha256", out JsonElement hash) ? hash.GetString() : null,
                file.GetProperty("license").GetString()!,
                file.GetProperty("producer").GetString()!,
                [
                    .. file.GetProperty("charts").EnumerateArray().SelectMany(static group => group.GetProperty("parts").EnumerateArray()
                        .Select(part => new ChartEntry(part.GetString()!, [.. group.GetProperty("tags").EnumerateArray().Select(static tag => tag.GetString()!)]))),
                ])),
        ];
    }

    /// <summary>Finds the charts of a package and their tags.</summary>
    public static IReadOnlyList<ChartEntry> Scan(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        Dictionary<string, Dictionary<string, List<string>>> related = [];
        bool isStrict = ReadXml(zip, "ppt/presentation.xml").Name.NamespaceName.Contains("purl.oclc.org", StringComparison.Ordinal);
        XElement? settings = zip.GetEntry("ppt/presProps.xml") is null ? null : ReadXml(zip, "ppt/presProps.xml");
        bool followsPoints = settings is not null && settings.Descendants().Any(static element => Name(element) == "p15:chartTrackingRefBased");
        string[] parts = [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => IsChart(name)).OrderBy(static name => name.Length).ThenBy(static name => name, StringComparer.Ordinal)];
        foreach (string part in parts)
        {
            related.Add(part, Relationships(zip, part));
        }

        // How many charts lead to each part, and how many frames to each chart.
        ILookup<string, string> users = related.SelectMany(static pair => pair.Value.SelectMany(kind => kind.Value.Select(target => (kind.Key, Target: target)))).ToLookup(static pair => pair.Target, static pair => pair.Key);
        Dictionary<string, List<ChartVariant>> presets = Presets(package, zip);
        var entries = new List<ChartEntry>();
        foreach (string part in parts)
        {
            var tags = new SortedSet<string>(StringComparer.Ordinal);
            Collect(ReadXml(zip, part), tags);
            if (presets.TryGetValue(part, out List<ChartVariant>? types))
            {
                tags.UnionWith(types.Select(static type => "preset:" + type));
                AddWhen(types.Count > 1, "shared:chart");
            }

            AddWhen(isStrict, "strict");
            AddWhen(followsPoints, "ext:p15:chartTrackingRefBased");
            AddWhen(related[part].ContainsKey("chartStyle") && related[part].ContainsKey("chartColorStyle"), "style-parts");
            AddWhen(!related[part].ContainsKey("package") && !related[part].ContainsKey("oleObject") && !related[part].Keys.Any(static key => key.StartsWith("link:", StringComparison.Ordinal)), "workbook:none");
            foreach ((string kind, List<string> targets) in related[part])
            {
                AddWhen(kind.StartsWith("link:", StringComparison.Ordinal), kind);
                AddWhen(!kind.StartsWith("link:", StringComparison.Ordinal) && kind != "image" && targets.Any(target => users[target].Count() > 1), "shared:" + kind);
                if (kind is "package" or "oleObject")
                {
                    tags.UnionWith(targets.Select(static target => "workbook:" + Path.GetExtension(target)[1..]));
                }

                if (kind == "chartUserShapes")
                {
                    tags.UnionWith(ReadXml(zip, targets[0]).Elements().SelectMany(static anchor => anchor.Elements().Append(anchor)).Select(static element => "user-shape:" + element.Name.LocalName).Where(static tag => Wanted.Contains(tag)));
                }
            }

            entries.Add(new ChartEntry(part, [.. tags]));

            void AddWhen(bool condition, string tag)
            {
                if (condition)
                {
                    tags.Add(tag);
                }
            }
        }

        return entries;
    }

    /// <summary>Tells whether a part is a chart, by its name; every deck of the corpus names them like PowerPoint.</summary>
    public static bool IsChart(string name)
    {
        return name.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal);
    }

    private static void Collect(XElement root, SortedSet<string> tags)
    {
        foreach (XElement element in root.Descendants())
        {
            if (element.Name.LocalName == "series" && (string?)element.Attribute("layoutId") is { } layout)
            {
                tags.Add("layout:" + layout);
            }

            if (Name(element) == "c14:style")
            {
                tags.Add("ext:c14:style");
            }

            if (element.Name.LocalName != "ext" || element.Attribute("uri")?.Value is not { } uri || element.Parent?.Parent is not { } host)
            {
                continue;
            }

            bool isKnown = false;
            foreach (XElement content in element.Elements())
            {
                if (Name(content) is { } name && s_extensions.TryGetValue(name, out (string Uri, string[] Hosts) row) && row.Uri.Equals(uri, StringComparison.OrdinalIgnoreCase) && row.Hosts.Contains(host.Name.LocalName))
                {
                    isKnown = true;
                    tags.Add("ext:" + name);
                }
            }

            if (element.Descendants().Any(static content => content.Name.NamespaceName == C16R2))
            {
                isKnown = true;
                tags.Add("ext:c16r2");
            }

            if (!isKnown && !s_extensions.Values.Any(row => row.Uri.Equals(uri, StringComparison.OrdinalIgnoreCase)))
            {
                tags.Add("ext:other");
            }
        }
    }

    // The types of the charts by their parts.
    private static Dictionary<string, List<ChartVariant>> Presets(byte[] package, ZipArchive zip)
    {
        Dictionary<string, List<ChartVariant>> presets = new(StringComparer.Ordinal);
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false));
        IReadOnlyList<string[]> slides = Frames(zip);
        for (int index = 0; index < slides.Count; index++)
        {
            ChartShape[] frames = [.. presentation.Slides[index].Shapes.Descendants().OfType<ChartShape>()];
            Assert.HasCount(slides[index].Length, frames, "slide " + (index + 1));
            for (int frame = 0; frame < frames.Length; frame++)
            {
                if (!presets.TryGetValue(slides[index][frame], out List<ChartVariant>? types))
                {
                    presets.Add(slides[index][frame], types = []);
                }

                types.Add(frames[frame].Chart.Type);
            }
        }

        return presets;
    }

    /// <summary>Gives the chart parts of the frames of each slide: they are in the same order in the markup and in the model.</summary>
    /// <param name="zip">The package.</param>
    public static IReadOnlyList<string[]> Frames(ZipArchive zip)
    {
        // Sections name the slides too, without a relationship.
        XElement root = ReadXml(zip, "ppt/presentation.xml");
        var ids = XElement.Parse(ReadText(zip, "ppt/_rels/presentation.xml.rels"));
        List<string[]> slides = [];
        foreach (string id in root.Elements().Where(static list => list.Name.LocalName == "sldIdLst").Elements().Select(static id => id.Attributes().Single(static attribute => attribute.Name.LocalName == "id" && attribute.Name.NamespaceName.Length > 0).Value))
        {
            string slide = Resolve("ppt/presentation.xml", ids.Elements().Single(relationship => (string?)relationship.Attribute("Id") == id).Attribute("Target")!.Value);
            var targets = XElement.Parse(ReadText(zip, RelationshipsOf(slide))).Elements().ToDictionary(static relationship => relationship.Attribute("Id")!.Value, static relationship => relationship.Attribute("Target")!.Value);
            slides.Add(
            [
                .. ReadXml(zip, slide).Descendants().Where(static element => element.Name.LocalName == "chart" && element.Parent?.Name.LocalName == "graphicData" && !element.Ancestors().Any(static ancestor => ancestor.Name.LocalName == "Fallback"))
                    .Select(element => Resolve(slide, targets[element.Attributes().Single(static attribute => attribute.Name.LocalName == "id").Value])),
            ]);
        }

        return slides;
    }

    // The targets of a part by the last word of the relationship type; a target outside of the package is a link.
    private static Dictionary<string, List<string>> Relationships(ZipArchive zip, string part)
    {
        Dictionary<string, List<string>> targets = new(StringComparer.Ordinal);
        if (zip.GetEntry(RelationshipsOf(part)) is null)
        {
            return targets;
        }

        foreach (XElement relationship in XElement.Parse(ReadText(zip, RelationshipsOf(part))).Elements())
        {
            string type = relationship.Attribute("Type")!.Value;
            string kind = type[(type.LastIndexOf('/') + 1)..];
            bool isLink = (string?)relationship.Attribute("TargetMode") == "External";
            string key = isLink ? "link:" + kind : kind;
            if (!targets.TryGetValue(key, out List<string>? list))
            {
                targets.Add(key, list = []);
            }

            string target = relationship.Attribute("Target")!.Value;
            list.Add(isLink ? target : Resolve(part, target));
        }

        return targets;
    }

    public static string RelationshipsOf(string part)
    {
        int slash = part.LastIndexOf('/') + 1;
        return part[..slash] + "_rels/" + part[slash..] + ".rels";
    }

    private static string Resolve(string source, string target)
    {
        return new Uri(new Uri("pack:///" + source), target).AbsolutePath.TrimStart('/');
    }

    private static string? Name(XElement element)
    {
        return s_prefixes.TryGetValue(element.Name.NamespaceName, out string? prefix) ? prefix + ":" + element.Name.LocalName : null;
    }

    private static string ReadText(ZipArchive zip, string part)
    {
        using var reader = new StreamReader(zip.GetEntry(part)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static XElement ReadXml(ZipArchive zip, string part)
    {
        using Stream stream = zip.GetEntry(part)!.Open();
        return XElement.Load(stream);
    }

    private static void Update()
    {
        lock (s_update)
        {
            if (s_isUpdated)
            {
                return;
            }

            StringBuilder text = new StringBuilder("{\n  \"description\": ")
                .Append(Json("The charts of the round trips (TR-CHM-001): every deck of the corpus store with charts, and the decks of tests/PowerSharp.Conformance/Charts/ChartDecks.cs. Charts with the same tags are listed together."))
                .Append(",\n  \"files\": [");
            string separator = "\n";
            foreach (CorpusFile file in Corpus.Query("not hostile and not malformed").Where(static file => file.Format is "pptx" or "pptm" or "potx" or "potm" or "ppsx" or "ppsm").OrderBy(static file => file.Id, StringComparer.Ordinal))
            {
                Assert.IsTrue(file.IsCached, "The manifest is written from the whole corpus; " + file.Id + " is not in the cache.");
                if (Scan(file.ReadAllBytes()) is not { Count: > 0 } charts)
                {
                    continue;
                }

                using var group = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.ManifestDirectory, file.Group + ".json")));
                JsonElement entry = group.RootElement.GetProperty("entries").EnumerateArray().Single(entry => entry.GetProperty("id").GetString() == file.Id);
                JsonElement producer = entry.GetProperty("producer");
                Append(file.Id, "\"sha256\": " + Json(file.Sha256) + ", ", entry.GetProperty("license").GetString()!, producer.GetProperty("application").GetString() + " " + producer.GetProperty("version").GetString(), charts);
            }

            foreach (string name in ChartDecks.All.Keys)
            {
                Append(GeneratedPrefix + name, string.Empty, "MIT", name == "libreoffice" ? "LibreOffice 26.8 (chart parts), tests/PowerSharp.Conformance/Charts/ChartDecks.cs" : "tests/PowerSharp.Conformance/Charts/ChartDecks.cs", Scan(ChartDecks.All[name]()));
            }

            File.WriteAllText(ManifestPath, text.Append("\n  ]\n}\n").ToString());
            s_isUpdated = true;

            void Append(string id, string hash, string license, string producer, IReadOnlyList<ChartEntry> charts)
            {
                text.Append(separator).Append("    {\"id\": ").Append(Json(id)).Append(", ").Append(hash).Append("\"license\": ").Append(Json(license)).Append(", \"producer\": ").Append(Json(producer)).Append(", \"charts\": [\n");
                text.AppendJoin(",\n", charts.GroupBy(static chart => string.Join(", ", chart.Tags.Select(Json))).Select(static group => "      {\"tags\": [" + group.Key + "], \"parts\": [" + string.Join(", ", group.Select(static chart => Json(chart.Part))) + "]}"));
                text.Append("]}");
                separator = ",\n";
            }
        }
    }

    private static string Json(string text)
    {
        return JsonSerializer.Serialize(text, s_json);
    }
}

/// <summary>A file of the chart corpus.</summary>
/// <param name="Id">The ID in the manifests of the corpus, or <c>generated/</c> and the name of a deck of <see cref="ChartDecks"/>.</param>
/// <param name="Sha256">The hash of a file of the corpus store.</param>
/// <param name="License">The license.</param>
/// <param name="Producer">The program that made it.</param>
/// <param name="Charts">Its charts.</param>
internal sealed record ChartFile(string Id, string? Sha256, string License, string Producer, IReadOnlyList<ChartEntry> Charts);

/// <summary>A chart of a file.</summary>
/// <param name="Part">Its part.</param>
/// <param name="Tags">What it has.</param>
internal sealed record ChartEntry(string Part, IReadOnlyList<string> Tags);
