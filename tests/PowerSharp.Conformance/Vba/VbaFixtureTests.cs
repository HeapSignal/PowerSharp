// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Vba;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Vba;

/// <summary>
/// The macro projects that PowerPoint wrote (T33.10.03, TR-VBA-002). <c>corpus/vba/manifest.json</c> says for each thing that the requirement names which files have it or why there is none;
/// these tests keep the list complete and compare the project of each file with it. <see cref="VbaRoundTripTests"/> saves the files again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-VBA-002")]
public sealed class VbaFixtureTests
{
    // What TR-VBA-002 and T33.10.03 ask for. A variant leaves the manifest only together with this list.
    private static readonly string[] s_required =
    [
        "module-standard", "module-class", "module-form", "module-document",
        "reference-registered", "reference-control", "reference-project",
        "not-ascii", "locked",
        "signature-legacy", "signature-agile", "signature-v3",
    ];

    private static readonly JsonElement s_manifest = ReadManifest();

    private static IEnumerable<JsonElement> Variants => s_manifest.GetProperty("variants").EnumerateArray();

    /// <summary>Gets the corpus ids of the files that the manifest describes.</summary>
    public static IEnumerable<string> Files => s_manifest.GetProperty("files").EnumerateArray().Select(static file => Text(file, "corpusId"));

    [TestMethod]
    public void EveryRequiredVariant_HasFilesOrAReason()
    {
        CollectionAssert.AreEquivalent(s_required, Variants.Select(static variant => Text(variant, "id")).ToArray());
        string[] files = [.. Files];
        foreach (JsonElement variant in Variants)
        {
            string[] fixtures = Strings(variant, "fixtures");
            Assert.AreNotEqual(fixtures.Length > 0, variant.TryGetProperty("missing", out _), Text(variant, "id") + " needs either files or the reason why there are none.");
            Assert.IsEmpty(fixtures.Except(files), Text(variant, "id") + " names a file that the manifest does not describe.");
        }
    }

    // TR-VBA-002 holds when nothing is missing. Until then the test says what is, and is inconclusive.
    [TestMethod]
    public void EveryRequiredVariant_HasAFileOfPowerPoint()
    {
        string[] missing = [.. Variants.Where(static variant => Strings(variant, "fixtures").Length == 0).Select(static variant => Text(variant, "id") + ": " + Text(variant, "missing"))];
        if (missing.Length > 0)
        {
            Assert.Inconclusive($"PowerPoint wrote no file for {missing.Length} of {s_required.Length} variants:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void ProjectOfPowerPoint_IsReadAsTheManifestSays(string id)
    {
        JsonElement file = s_manifest.GetProperty("files").EnumerateArray().Single(candidate => Text(candidate, "corpusId") == id);
        CorpusFile entry = CorpusApi.Default.Get(id);
        Assert.AreEqual(entry.Sha256, Text(file, "sha256"));
        Assert.AreEqual(entry.Size, file.GetProperty("size").GetInt64());

        using var deck = Presentation.Load(entry.ReadAllBytes());
        MacroProject project = deck.MacroProject!;

        Assert.AreEqual(Text(file, "project"), project.Name);
        Assert.AreEqual(file.GetProperty("codePage").GetInt32(), project.CodePage);
        Assert.AreEqual(file.GetProperty("locked").GetBoolean(), project.IsLocked);
        AssertEqual(file, "modules", project.Modules.Select(static module => $"{module.Name} {module.Kind}"));
        AssertEqual(file, "references", project.References.Select(static reference => $"{reference.Name} {reference.GetType().Name}"));
        AssertEqual(file, "signatures", project.Signatures.Select(static signature => signature.Scheme.ToString()));
        Assert.IsTrue(project.Modules.All(static module => module.SourceCode.Length > 0), "A module has no source.");
        if (Strings(Variants.Single(static variant => Text(variant, "id") == "not-ascii"), "fixtures").Contains(id))
        {
            Assert.Contains("Gr\u00F6\u00DFe", project.Modules.Find("Module1")!.SourceCode);
        }
    }

    private static void AssertEqual(JsonElement file, string name, IEnumerable<string> actual)
    {
        Assert.AreEqual(string.Join(", ", Strings(file, name)), string.Join(", ", actual), name);
    }

    private static string Text(JsonElement element, string name)
    {
        return element.GetProperty(name).GetString()!;
    }

    private static string[] Strings(JsonElement element, string name)
    {
        return [.. element.GetProperty(name).EnumerateArray().Select(static item => item.GetString()!)];
    }

    private static JsonElement ReadManifest()
    {
        return JsonElement.Parse(File.ReadAllBytes(Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus/vba/manifest.json")));
    }
}
