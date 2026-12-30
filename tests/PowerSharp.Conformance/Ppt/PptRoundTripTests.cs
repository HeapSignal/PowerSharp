// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Ppt;

/// <summary>PPT to PPT of the corpus, compared record by record with <see cref="RecordTreeComparer"/> (T22.26.02, TR-PPT-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPT-002")]
public sealed class PptRoundTripTests
{
    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each PPT file that a consumer opens without a repair and without a password.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:ppt and not encrypted and not hostile and not malformed").Select(static file => file.Id);
    }

    // What was written once is written the same way again: the normalizations are done after the first save.
    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FileOfTheCorpus_WrittenTwice_HasTheSameRecords(string id)
    {
        byte[] first = Rewrite(Input(id));

        PowerPointDecks.Write("ppt/from-ppt", id + ".ppt", first);
        Assert.IsEmpty(RecordTreeComparer.FindWrongGroups(Input(id)));
        Assert.IsEmpty(RecordTreeComparer.FindWrongGroups(first));
        IReadOnlyList<RecordDifference> differences = RecordTreeComparer.Compare(first, Rewrite(first));

        Report(id + "-twice", differences);
        OpenDifferences.Check("ppt-twice", id, differences);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FileOfTheCorpus_KeepsItsRecords(string id)
    {
        byte[] input = Input(id);

        IReadOnlyList<RecordDifference> differences = RecordTreeComparer.Compare(input, Rewrite(input));

        Report(id, differences);
        OpenDifferences.Check("ppt-source", id, differences);
    }

    private static byte[] Input(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static byte[] Rewrite(byte[] input)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Ppt });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt);
        return output.ToArray();
    }

    // A file with all differences next to the test, and their numbers by kind and type in the output.
    private void Report(string id, IReadOnlyList<RecordDifference> differences)
    {
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {differences.Count} differences"));
        foreach (IGrouping<string, RecordDifference> group in differences.GroupBy(static item => item.Kind + " " + item.Type).OrderByDescending(static group => group.Count()))
        {
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {group.Count(),6} {group.Key}"));
        }

        if (differences.Count > 0)
        {
            string path = Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "ppt-records-" + id.Replace('/', '-') + ".txt");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, differences.Select(static item => item.ToString()));
            TestContext.AddResultFile(path);
        }
    }
}
