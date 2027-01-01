// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>ODP to ODP of the corpus, compared in canonical form with <see cref="CanonicalOdfComparer"/> (T23.25.02, TR-ODP-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ODP-002")]
public sealed class OdpRoundTripTests
{
    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each OpenDocument file that a consumer opens without a repair and without a password.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("(format:odp or format:otp or format:fodp) and not encrypted and not hostile and not malformed").Select(static file => file.Id);
    }

    // What was written once is written the same way again: the normalizations are done after the first save.
    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FileOfTheCorpus_WrittenTwice_SaysTheSame(string id)
    {
        DocumentFormat format = FormatOf(id);
        byte[] first = Rewrite(Input(id), format);

        IReadOnlyList<OdfDifference> differences = CanonicalOdfComparer.Compare(first, Rewrite(first, format));

        Report(id + "-twice", differences);
        OpenDifferences.Check("odp-twice", id, differences);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FileOfTheCorpus_SaysWhatItSaid(string id)
    {
        byte[] input = Input(id);

        IReadOnlyList<OdfDifference> differences = CanonicalOdfComparer.Compare(input, Rewrite(input, FormatOf(id)));

        Report(id, differences);
        OpenDifferences.Check("odp-source", id, differences);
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

    // A template stays one, and a flat file stays one file of XML.
    private static DocumentFormat FormatOf(string id)
    {
        return CorpusApi.Default.Get(id).Format switch { "otp" => DocumentFormat.Otp, "fodp" => DocumentFormat.Fodp, _ => DocumentFormat.Odp };
    }

    private static byte[] Rewrite(byte[] input, DocumentFormat format)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = format });
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    // A file with all differences next to the test, and their numbers by kind and type in the output.
    private void Report(string id, IReadOnlyList<OdfDifference> differences)
    {
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {differences.Count} differences"));
        foreach (IGrouping<string, OdfDifference> group in differences.GroupBy(static item => item.Kind + " " + item.Name).OrderByDescending(static group => group.Count()))
        {
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {group.Count(),6} {group.Key}"));
        }

        if (differences.Count > 0)
        {
            string path = Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "odf-" + id.Replace('/', '-') + ".txt");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, differences.Select(static item => item.ToString()));
            TestContext.AddResultFile(path);
        }
    }
}
