// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Corpora;

/// <summary>A file of the corpus of an old format, as its manifest lists it.</summary>
/// <param name="Id">The ID in the manifests of the corpus.</param>
/// <param name="Sha256">The hash.</param>
/// <param name="Format">The format: of PPT files <c>ppt</c>, <c>pps</c> or <c>pot</c>, which the content does not say.</param>
/// <param name="License">The license.</param>
/// <param name="Application">The program that wrote the file.</param>
/// <param name="Version">Its version.</param>
/// <param name="Features">The features that the file has.</param>
/// <param name="Reference">The archive with what PowerPoint makes of the file and its pictures, or nothing for a file of an earlier task, and for one that PowerPoint does not open and that has no picture.</param>
/// <param name="HasConversion">Whether PowerPoint opens the file, so that there is a PPTX file of it.</param>
/// <param name="Pictures">The numbers of the slides with a picture.</param>
internal sealed record OldFormatFile(
    string Id, string Sha256, string Format, string License, string Application, string Version, string[] Features, string Reference, bool HasConversion, int[] Pictures);

/// <summary>
/// The corpus of the binary formats of PowerPoint (TR-PPT-001) or of OpenDocument (TR-ODP-001), from <c>corpus/&lt;area&gt;/manifest.json</c>: the files that PowerPoint and LibreOffice
/// wrote, most of them by <c>eng/windows/Old-Formats.ps1</c>, with the program, the version and the features of each. A feature is a tag that the scanner of the corpus gives.
/// </summary>
internal sealed class OldFormatCorpus
{
    private static readonly JsonSerializerOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly Lock s_update = new();

    private readonly Lazy<OldFormatFile[]> _files;

    private OldFormatCorpus(string area, string tag, Dictionary<string, string[]> features, string[] applications, string[] versions, string[] formats)
    {
        Area = area;
        Tag = tag;
        Features = features;
        Applications = applications;
        Versions = versions;
        Formats = formats;
        _files = new Lazy<OldFormatFile[]>(Load);
    }

    /// <summary>Gets the corpus of PPT, PPS and POT files.</summary>
    public static OldFormatCorpus Ppt { get; } = new(
        "ppt",
        "feature:ppt-corpus",
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["action"] = ["ppt:action"],
            ["activex"] = ["embedded:activex"],
            ["animation-2002"] = ["ppt:animation-of-2002"],
            ["animation-97"] = ["ppt:animation-of-97"],
            ["audio"] = ["ppt:audio", "ppt:sound"],
            ["build-list"] = ["ppt:build-list"],
            ["comment"] = ["ppt:comment"],
            ["connector"] = ["ppt:connector"],
            ["custom-geometry"] = ["ppt:custom-geometry"],
            ["custom-show"] = ["ppt:custom-show"],
            ["encryption"] = ["encrypted:ppt"],
            ["extrusion"] = ["ppt:extrusion"],
            ["fill-gradient"] = ["ppt:fill:gradient"],
            ["fill-pattern"] = ["ppt:fill:pattern"],
            ["fill-picture"] = ["ppt:fill:picture", "ppt:fill:texture"],
            ["group"] = ["ppt:group"],
            ["handout-master"] = ["ppt:handout-master"],
            ["hidden-slide"] = ["ppt:hidden-slide"],
            ["hyperlink"] = ["ppt:hyperlink"],
            ["incremental-save"] = ["ppt:incremental-save"],
            ["ink"] = ["ppt:ink"],
            ["macro"] = ["macro:vba"],
            ["notes"] = ["ppt:notes"],
            ["ole"] = ["embedded:ole"],
            ["ole-link"] = ["embedded:ole-link"],
            ["picture-dib"] = ["ppt:picture:dib"],
            ["picture-emf"] = ["ppt:picture:emf"],
            ["picture-jpeg"] = ["ppt:picture:jpeg"],
            ["picture-png"] = ["ppt:picture:png"],
            ["picture-wmf"] = ["ppt:picture:wmf"],
            ["placeholder-body"] = ["ppt:placeholder:body"],
            ["placeholder-center-title"] = ["ppt:placeholder:center-title"],
            ["placeholder-chart"] = ["ppt:placeholder:graph"],
            ["placeholder-clip-art"] = ["ppt:placeholder:clip-art"],
            ["placeholder-master-body"] = ["ppt:placeholder:master-body"],
            ["placeholder-master-center-title"] = ["ppt:placeholder:master-center-title"],
            ["placeholder-master-date"] = ["ppt:placeholder:master-date"],
            ["placeholder-master-footer"] = ["ppt:placeholder:master-footer"],
            ["placeholder-master-header"] = ["ppt:placeholder:master-header"],
            ["placeholder-master-notes-body"] = ["ppt:placeholder:master-notes-body"],
            ["placeholder-master-notes-slide-image"] = ["ppt:placeholder:master-notes-slide-image"],
            ["placeholder-master-slide-number"] = ["ppt:placeholder:master-slide-number"],
            ["placeholder-master-subtitle"] = ["ppt:placeholder:master-subtitle"],
            ["placeholder-master-title"] = ["ppt:placeholder:master-title"],
            ["placeholder-media"] = ["ppt:placeholder:media"],
            ["placeholder-notes-body"] = ["ppt:placeholder:notes-body"],
            ["placeholder-notes-slide-image"] = ["ppt:placeholder:notes-slide-image"],
            ["placeholder-object"] = ["ppt:placeholder:object"],
            ["placeholder-org-chart"] = ["ppt:placeholder:org-chart"],
            ["placeholder-picture"] = ["ppt:placeholder:picture"],
            ["placeholder-subtitle"] = ["ppt:placeholder:subtitle"],
            ["placeholder-table"] = ["ppt:placeholder:table"],
            ["placeholder-title"] = ["ppt:placeholder:title"],
            ["placeholder-vertical-body"] = ["ppt:placeholder:vertical-body"],
            ["placeholder-vertical-object"] = ["ppt:placeholder:vertical-object"],
            ["placeholder-vertical-title"] = ["ppt:placeholder:vertical-title"],
            ["round-trip-theme"] = ["ppt:round-trip-theme"],
            ["shadow"] = ["ppt:shadow"],
            ["table"] = ["ppt:table"],
            ["title-master"] = ["ppt:title-master"],
            ["transition"] = ["ppt:transition"],
            ["video"] = ["ppt:video"],
            ["word-art"] = ["ppt:word-art"],
        },
        ["LibreOffice", "PowerPoint"],
        ["LibreOffice", "PowerPoint 97", "PowerPoint 2000", "PowerPoint 2002", "PowerPoint 2003", "PowerPoint 2004 for Mac", "PowerPoint 2007", "PowerPoint 2010", "PowerPoint 2016 and later"],
        ["ppt", "pps", "pot"]);

    /// <summary>Gets the corpus of ODP, OTP and FODP files.</summary>
    public static OldFormatCorpus Odf { get; } = new(
        "odf",
        "feature:odf-corpus",
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["action"] = ["el:presentation:event-listener"],
            ["animation"] = ["el:anim:par"],
            ["chart"] = ["el:chart:chart"],
            ["comment"] = ["el:office:annotation", "el:http://openoffice.org/2009/office:annotation"],
            ["connector"] = ["el:draw:connector"],
            ["custom-shape"] = ["el:draw:custom-shape"],
            ["custom-show"] = ["el:presentation:show"],
            ["encryption"] = ["encrypted:odf"],
            ["extrusion"] = ["odf:extrusion"],
            ["fill-gradient"] = ["el:draw:gradient"],
            ["fill-hatch"] = ["el:draw:hatch"],
            ["fill-picture"] = ["el:draw:fill-image"],
            ["fontwork"] = ["odf:fontwork"],
            ["footer"] = ["el:presentation:footer-decl"],
            ["formula"] = ["el:mathml:math"],
            ["group"] = ["el:draw:g"],
            ["hyperlink"] = ["el:text:a"],
            ["ink"] = ["el:draw:path"],
            ["line"] = ["el:draw:line"],
            ["macro"] = ["macro:basic", "macro:script"],
            ["media"] = ["el:draw:plugin"],
            ["notes"] = ["el:presentation:notes"],
            ["ole"] = ["embedded:ole"],
            ["picture"] = ["el:draw:image"],
            ["sections"] = ["el:loext:section-list"],
            ["signature"] = ["part:/META-INF/documentsignatures.xml"],
            ["table"] = ["el:table:table"],
            ["table-template"] = ["el:table:table-template"],
            ["transition"] = ["odf:transition"],
            ["version-1.1"] = ["conformance:odf-1.1"],
            ["version-1.2"] = ["conformance:odf-1.2"],
            ["version-1.3"] = ["conformance:odf-1.3"],
            ["version-1.4"] = ["conformance:odf-1.4"],
        },
        ["LibreOffice", "PowerPoint"],
        ["Apache OpenOffice", "Calligra", "Collabora Online", "Google Slides", "LibreOffice 6.4 to 26.2", "LibreOffice 26.8", "ONLYOFFICE", "PowerPoint"],
        ["odp", "otp", "fodp"]);

    public string Area { get; }

    /// <summary>Gets the tag of the files that <c>eng/windows/Old-Formats.ps1</c> made. They have a reference.</summary>
    public string Tag { get; }

    /// <summary>Gets the features that the corpus has to have, each with the tags that say so.</summary>
    public IReadOnlyDictionary<string, string[]> Features { get; }

    /// <summary>Gets the programs of this computer, each of which has to give every feature or a reason.</summary>
    public IReadOnlyList<string> Applications { get; }

    /// <summary>Gets the programs and versions that the requirement names.</summary>
    public IReadOnlyList<string> Versions { get; }

    public IReadOnlyList<string> Formats { get; }

    public string ManifestPath => Path.Combine(Corpus.Default.RepositoryRoot, "corpus", Area, "manifest.json");

    /// <summary>Gets the files that the manifest lists.</summary>
    public IReadOnlyList<OldFormatFile> Files => _files.Value;

    /// <summary>The manifest lists the files that the corpus has, with their hashes, programs and features. In update mode it is written first.</summary>
    public void AssertFiles()
    {
        OldFormatFile[] found = Find();
        if (SnapshotMode.IsUpdateMode())
        {
            Update(found);
            return;
        }

        Assert.AreSequenceEqual(found.Select(Describe), Files.Select(Describe), "Update the manifest with POWERSHARP_UPDATE_SNAPSHOTS=1.");
        Assert.IsGreaterThanOrEqualTo(400, found.Length);
        Assert.IsEmpty(found.Where(static file => file.License.Length == 0 || file.Version.Length == 0).Select(static file => file.Id));
        Assert.IsEmpty(found.Where(file => !Applications.Contains(file.Application)).Select(static file => file.Id));
        Assert.IsEmpty(Formats.Except(found.Select(static file => file.Format)), "Formats without a file.");
    }

    /// <summary>Each program of this computer gives each feature, and each program of the requirement has files, or the manifest says why not.</summary>
    public void AssertCoverage()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
        var missing = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonElement group in manifest.RootElement.GetProperty("missing").EnumerateArray())
        {
            string reason = group.GetProperty("reason").GetString()!;
            Assert.IsGreaterThan(20, reason.Length, reason);
            foreach (JsonElement program in group.GetProperty("applications").EnumerateArray())
            {
                foreach (string feature in group.TryGetProperty("features", out JsonElement features) ? features.EnumerateArray().Select(static name => name.GetString()!) : [string.Empty])
                {
                    missing.Add(program.GetString() + "|" + feature, reason);
                }
            }
        }

        HashSet<string> present =
        [
            .. Files.SelectMany(static file => file.Features.Select(feature => file.Application + "|" + feature)),
            .. Files.Select(static file => file.Application == "PowerPoint" ? "PowerPoint 2016 and later|" : "LibreOffice 26.8|"),
            .. Files.Select(static file => file.Application + "|"),
        ];
        string[] wanted = [.. Applications.SelectMany(program => Features.Keys.Select(feature => program + "|" + feature)), .. Versions.Select(static version => version + "|")];
        Assert.IsEmpty(wanted.Where(name => !present.Contains(name) && !missing.ContainsKey(name)), "Neither a file nor a reason.");
        Assert.IsEmpty(missing.Keys.Where(present.Contains), "Missing by the manifest, but there is a file.");
        Assert.IsEmpty(missing.Keys.Except(wanted), "Missing, but nothing asks for it.");
    }

    /// <summary>The archives of the references hold the conversion and the pictures of each file, and nothing else.</summary>
    public void AssertReferences()
    {
        foreach (IGrouping<string, OldFormatFile> group in Files.Where(static file => file.Reference.Length > 0).GroupBy(static file => file.Reference, StringComparer.Ordinal))
        {
            using var archive = new ZipArchive(Corpus.Default.Get(group.Key).OpenRead());
            IEnumerable<string> expected = group.SelectMany(static file =>
            {
                string folder = NameOf(file.Id) + "/";
                IEnumerable<string> pictures = file.Pictures.Select(number => folder + "slide" + number + ".png");
                return file.HasConversion ? pictures.Append(folder + "converted.pptx") : pictures;
            }).Append("made-with.json");
            Assert.AreSequenceEqual(expected.Order(StringComparer.Ordinal), archive.Entries.Select(static entry => entry.FullName).Order(StringComparer.Ordinal), group.Key);
        }
    }

    /// <summary>Reads what the archives have for a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="name"><c>converted.pptx</c>, or <c>slide&lt;n&gt;.png</c>.</param>
    public static byte[] ReadReference(OldFormatFile file, string name)
    {
        using var archive = new ZipArchive(Corpus.Default.Get(file.Reference).OpenRead());
        using Stream entry = archive.GetEntry(NameOf(file.Id) + "/" + name)!.Open();
        using var content = new MemoryStream();
        entry.CopyTo(content);
        return content.ToArray();
    }

    private static string NameOf(string id)
    {
        return id[(id.IndexOf('/', StringComparison.Ordinal) + 1)..];
    }

    private OldFormatFile[] Load()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
        return
        [
            .. manifest.RootElement.GetProperty("files").EnumerateArray().Select(static file => new OldFormatFile(
                file.GetProperty("id").GetString()!,
                file.GetProperty("sha256").GetString()!,
                file.GetProperty("format").GetString()!,
                file.GetProperty("license").GetString()!,
                file.GetProperty("application").GetString()!,
                file.GetProperty("version").GetString()!,
                [.. file.GetProperty("features").EnumerateArray().Select(static feature => feature.GetString()!)],
                file.GetProperty("reference").GetString()!,
                !file.TryGetProperty("converted", out JsonElement converted) || converted.GetBoolean(),
                [.. file.GetProperty("pictures").EnumerateArray().Select(static number => number.GetInt32())])),
        ];
    }

    // The files as the manifests of the corpus and the archives of the references have them.
    private OldFormatFile[] Find()
    {
        var references = new Dictionary<string, (string Archive, List<string> Names)>(StringComparer.Ordinal);
        foreach (CorpusFile archive in Corpus.Default.Files.Where(file => file.ManualTags.Contains(Tag + "-reference") || file.ManualTags.Contains(Tag + "-copyleft-reference")).OrderBy(static file => file.Id, StringComparer.Ordinal))
        {
            using var zip = new ZipArchive(archive.OpenRead());
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.Contains('/', StringComparison.Ordinal)))
            {
                string folder = entry.FullName[..entry.FullName.IndexOf('/', StringComparison.Ordinal)];
                if (!references.TryGetValue(folder, out (string Archive, List<string> Names) known))
                {
                    references.Add(folder, known = (archive.Id, []));
                }

                known.Names.Add(entry.Name);
            }
        }

        var files = new List<OldFormatFile>();
        foreach (IGrouping<string, CorpusFile> group in Corpus.Query("not hostile and not malformed").Where(file => Formats.Contains(file.Format)).GroupBy(static file => file.Group, StringComparer.Ordinal))
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.ManifestDirectory, group.Key + ".json")));
            var entries = manifest.RootElement.GetProperty("entries").EnumerateArray().ToDictionary(static entry => entry.GetProperty("id").GetString()!, StringComparer.Ordinal);
            foreach (CorpusFile file in group)
            {
                JsonElement entry = entries[file.Id];
                JsonElement producer = entry.GetProperty("producer");
                if (!Applications.Contains(producer.GetProperty("application").GetString()!))
                {
                    continue;
                }

                (string Archive, List<string> Names) reference = references.GetValueOrDefault(NameOf(file.Id), (string.Empty, []));
                bool isConverted = entry.GetProperty("expectations").GetProperty("opensWithoutRepair").GetBoolean() && file.Format is not ("otp" or "fodp")
                    && !(entry.TryGetProperty("notes", out JsonElement notes) && notes.GetString()!.Contains("cannot save it as PPTX", StringComparison.Ordinal));
                Assert.IsTrue(reference.Archive.Length > 0 || !file.ManualTags.Contains(Tag) || !isConverted, file.Id + " has no reference, though PowerPoint converts it.");
                files.Add(new OldFormatFile(
                    file.Id,
                    file.Sha256,
                    file.HasTag("feature:pps-file") ? "pps" : file.HasTag("feature:pot-file") ? "pot" : file.Format,
                    entry.GetProperty("license").GetString()!,
                    producer.GetProperty("application").GetString()!,
                    producer.GetProperty("version").GetString() + " build " + producer.GetProperty("build").GetString(),
                    [.. Features.Where(feature => feature.Value.Any(file.HasTag)).Select(static feature => feature.Key).Order(StringComparer.Ordinal)],
                    reference.Archive,
                    reference.Names.Contains("converted.pptx"),
                    [.. reference.Names.Where(static name => name.StartsWith("slide", StringComparison.Ordinal)).Select(static name => int.Parse(name["slide".Length..^".png".Length], System.Globalization.CultureInfo.InvariantCulture)).Order()]));
            }
        }

        return [.. files.OrderBy(static file => file.Id, StringComparer.Ordinal)];
    }

    private void Update(OldFormatFile[] files)
    {
        lock (s_update)
        {
            string old = File.ReadAllText(ManifestPath);
            int start = old.IndexOf("\"files\": [", StringComparison.Ordinal) + "\"files\": [".Length;
            int end = old.IndexOf("\n  ],", start, StringComparison.Ordinal);
            StringBuilder text = new StringBuilder(old[..start]).Append('\n').AppendJoin(",\n", files.Select(Describe)).Append(old.AsSpan(end));
            File.WriteAllText(ManifestPath, text.ToString());
        }
    }

    private static string Describe(OldFormatFile file)
    {
        return "    {\"id\": " + Json(file.Id) + ", \"sha256\": " + Json(file.Sha256) + ", \"format\": " + Json(file.Format) + ", \"license\": " + Json(file.License) + ", \"application\": " + Json(file.Application)
            + ", \"version\": " + Json(file.Version) + ", \"reference\": " + Json(file.Reference) + (file.HasConversion ? string.Empty : ", \"converted\": false") + ", \"pictures\": [" + string.Join(", ", file.Pictures)
            + "], \"features\": [" + string.Join(", ", file.Features.Select(Json)) + "]}";
    }

    private static string Json(string text)
    {
        return JsonSerializer.Serialize(text, s_json);
    }
}
