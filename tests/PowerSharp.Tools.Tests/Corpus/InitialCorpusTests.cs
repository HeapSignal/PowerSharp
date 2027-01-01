using System.Text.Json;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the committed corpus data (T36.02.08, FR-TST-047, FR-TST-048): the source groups of spec 36 section 3.3 exist as
/// manifests, the manifests pass <c>validate</c>, <c>report</c> and the license and privacy checks, and the milestone subsets
/// list only active, privacy-reviewed files and never a malformed or hostile one in a round-trip subset. The tests read the
/// real <c>corpus/</c> directory of the repository, so they keep holding when real files are contributed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InitialCorpusTests
{
    // Spec 36 section 3.3: the source groups, each with its own manifest corpus/manifest/<group>.json.
    private static readonly string[] s_sourceGroups =
    [
        "google-slides",
        "hostile",
        "keynote-export",
        "libreoffice",
        "m365",
        "malformed",
        "powersharp-generated",
        "ppt2016-2021",
        "public-web",
        "team-authored",
    ];

    private static readonly string[] s_expectedFlagged = ["malformed/truncated", "team-authored/odd"];

    private static readonly string[] s_specialGroups = ["malformed", "hostile"];

    // Subsets that serve round-trip, schema and visual harnesses: they never contain files of the malformed or hostile groups (FR-TST-047).
    private static readonly string[] s_cleanSubsets = ["m0-smoke", "m1-roundtrip"];

    [TestMethod]
    [Requirement("FR-TST-047")]
    public void SourceGroups_OfSpec36_EachHaveAManifestOfTheirOwn()
    {
        string manifests = Path.Combine(RepositoryRoot(), "corpus", "manifest");

        string[] files = [.. Directory.GetFiles(manifests, "*.json").Select(static f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(s_sourceGroups, files);
        foreach (string group in s_sourceGroups)
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(manifests, group + ".json")));
            Assert.AreEqual(group, manifest.RootElement.GetProperty("group").GetString(), group);
        }
    }

    // The forms were saved by PowerPoint from one open presentation, so that the tests of chapters 06 and 21 can compare them (T36.19.04).
    [TestMethod]
    [Requirement("FR-TST-043")]
    [DataRow("strict", "conformance-pair:", "conformance-form:transitional")]
    [DataRow("flat", "flat-opc-pair:", "flat-opc-form:zip")]
    public void Variants_AreLinkedToTheirOriginals(string variant, string pair, string original)
    {
        IReadOnlyList<CorpusFile> files = [.. CorpusApi.Query("variant:" + variant)];

        Assert.IsNotEmpty(files);
        foreach (CorpusFile file in files)
        {
            string key = file.ManualTags.Single(tag => tag.StartsWith(pair, StringComparison.Ordinal));
            Assert.HasCount(1, CorpusApi.Query(key + " and " + original).ToArray(), file.Id);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-042")]
    [Requirement("SR-TST-001")]
    [Timeout(TestTimeouts.Slow)] // It reads the manifest of every file of the corpus, so it grows with them.
    public void CommittedManifests_PassValidate()
    {
        (int exitCode, string output) = RunTool("validate");

        Assert.AreEqual(Cli.Success, exitCode, output);
        Assert.Contains("corpus validate: " + s_sourceGroups.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " manifests,", output);
        Assert.EndsWith(" 0 errors.", output.TrimEnd());
    }

    [TestMethod]
    [Requirement("FR-TST-051")]
    [DataRow("report")]
    [DataRow("check-licenses")]
    [DataRow("privacy-check")]
    [DataRow("notices --check")]
    [Timeout(TestTimeouts.Slow)] // It reads the manifest of every file of the corpus, so it grows with them.
    public void CommittedCorpus_PassesReportAndTheLicenseAndPrivacyChecks(string command)
    {
        (int exitCode, string output) = RunTool(command.Split(' '));

        Assert.AreEqual(Cli.Success, exitCode, command + ": " + output);
    }

    [TestMethod]
    [Requirement("FR-TST-048")]
    public void MilestoneSubsets_Exist()
    {
        CorpusCatalog catalog = CorpusApi.Open(RepositoryRoot());

        foreach (string name in s_cleanSubsets)
        {
            Assert.Contains(name, catalog.SubsetNames(), name);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-048")]
    public void MilestoneSubsets_ListOnlyActiveFilesWithARecordedPrivacyReview()
    {
        CorpusCatalog catalog = CorpusApi.Open(RepositoryRoot());

        foreach (string name in catalog.SubsetNames())
        {
            // Subset(name) throws a CorpusException with the file and line for an unknown, retired, repeated or unreviewed id.
            IReadOnlyList<CorpusFile> files = catalog.Subset(name);

            CollectionAssert.AreEqual(files.Select(static f => f.Id).Order(StringComparer.Ordinal).ToArray(), files.Select(static f => f.Id).ToArray(), name);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-047")]
    [Requirement("FR-TST-048")]
    public void CleanSubsets_ContainNoMalformedOrHostileFiles()
    {
        CorpusCatalog catalog = CorpusApi.Open(RepositoryRoot());

        foreach (string name in s_cleanSubsets)
        {
            CollectionAssert.AreEqual(Array.Empty<string>(), MalformedOrHostile(catalog.Subset(name)), name);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-047")]
    public void MalformedAndHostileEntries_CarryTheTagOfTheirGroup()
    {
        CorpusCatalog catalog = CorpusApi.Open(RepositoryRoot());

        foreach (string group in s_specialGroups)
        {
            foreach (CorpusFile file in catalog.Files.Where(f => f.Group == group))
            {
                Assert.IsTrue(file.HasTag(group), file.Id + " is in the group '" + group + "' and needs the manual tag '" + group + "'");
            }

            Assert.IsEmpty(catalog.Files.Where(f => f.HasTag(group) && f.Group != group).ToArray(), "the tag '" + group + "' belongs to files of the group of that name");
        }
    }

    [TestMethod]
    [Requirement("FR-TST-047")]
    public void MalformedOrHostile_FindsMembersByGroupAndByTag()
    {
        using var directory = new TestTempDirectory();
        directory.WriteAllText("corpus/manifest/team-authored.json", Manifest("team-authored", Entry("team-authored/clean", "1", []), Entry("team-authored/odd", "2", ["hostile"])));
        directory.WriteAllText("corpus/manifest/malformed.json", Manifest("malformed", Entry("malformed/truncated", "3", [])));
        directory.WriteAllText("corpus/subsets/m1-roundtrip.txt", "malformed/truncated\nteam-authored/clean # fine\nteam-authored/odd\n");

        IReadOnlyList<CorpusFile> files = CorpusApi.Open(directory.Path).Subset("m1-roundtrip");

        CollectionAssert.AreEqual(s_expectedFlagged, MalformedOrHostile(files));
    }

    [TestMethod]
    [Requirement("FR-TST-047")]
    [DataRow("hostile", "bombs", "bombs")]
    [DataRow("malformed", "damaged", "archives")]
    public void SpecialGroups_HoldTheFilesOfTheirGenerators(string group, string generator, string list)
    {
        // The generated files themselves are never committed; the generator manifests describe them and have their own up-to-date checks.
        using var generated = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "corpus", generator, "manifest.json")));
        string[] expected =
        [
            .. generated.RootElement.GetProperty(list).EnumerateArray()
                .Where(static item => !item.TryGetProperty("damage", out JsonElement damage) || damage.GetString() != "none")
                .Select(static item => item.GetProperty("sha256").GetString()!)
                .Order(StringComparer.Ordinal),
        ];

        // A published file, or one that an application wrote with a fault of its own, may be damaged as well.
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "corpus", "manifest", group + ".json")));
        string[] members =
        [
            .. manifest.RootElement.GetProperty("entries").EnumerateArray()
                .Where(static entry => entry.GetProperty("status").GetString() == "active" && entry.GetProperty("producer").GetProperty("application").GetString() == "PowerSharp generator")
                .Select(static entry => entry.GetProperty("sha256").GetString()!)
                .Order(StringComparer.Ordinal),
        ];

        CollectionAssert.AreEqual(expected, members);
    }

    private static string[] MalformedOrHostile(IEnumerable<CorpusFile> files)
    {
        return [.. files
            .Where(static f => f.Group is "malformed" or "hostile" || f.HasTag("malformed") || f.HasTag("hostile"))
            .Select(static f => f.Id)];
    }

    private static string Manifest(string group, params string[] entries)
    {
        return "{\"group\": \"" + group + "\", \"entries\": [" + string.Join(",", entries) + "]}";
    }

    private static string Entry(string id, string hashDigit, string[] manualTags)
    {
        string sha256 = new string('0', 63) + hashDigit;
        string tags = string.Join(",", manualTags.Select(static t => "\"" + t + "\""));
        return "{\"id\": \"" + id + "\", \"sha256\": \"" + sha256 + "\", \"size\": 1, \"format\": \"pptx\", \"tags\": [], \"manualTags\": [" + tags + "], \"privacyReview\": {\"reviewer\": \"maintainer\", \"date\": \"2026-12-11\"}}";
    }

    private static (int ExitCode, string Output) RunTool(params string[] command)
    {
        string root = RepositoryRoot();
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Cli.Run(["--root", root, .. command], output, error, root);
        return (exitCode, output.ToString() + error.ToString());
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
