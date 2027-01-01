// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;
using PowerSharp.Testing.Visual;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.External;

/// <summary>
/// OpenDocument presentations in PowerSharp and in LibreOffice (T23.25.06, TR-ODP-008): the decks of the corpus as both programs draw them (RR-ODP-004), and what PowerSharp writes for them as LibreOffice draws it
/// against the source as PowerSharp draws it (RR-ODP-005). Every page counts here, also those with features that a load or a save reports as approximated.
/// The files with <c>feature:odf-corpus</c> have their pictures in the corpus, and <c>OdfCorpusVisualTests</c> compares them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("TR-ODP-008")]
public sealed class OdpVisualTests
{
    private const double Median = 0.95;
    private const double Lowest = 0.90;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("RR-ODP-004")]
    [Timeout(1_200_000, CooperativeCancellation = true)]
    [DoNotParallelize]
    public async Task DecksOfTheCorpus_LookLikeInLibreOffice()
    {
        double[] scores = await MeasureAsync(static (comparison, id, file, ct) => comparison.CheckAsync(id, file, "odp", ct: ct));

        AssertScores(scores, Lowest);
    }

    [TestMethod]
    [Requirement("RR-ODP-005")]
    [Timeout(1_200_000, CooperativeCancellation = true)]
    [DoNotParallelize]
    public async Task WrittenDecks_LookLikeTheirSourceInLibreOffice()
    {
        double[] scores = await MeasureAsync(static async (comparison, id, file, ct) =>
        {
            using var source = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Odp });
            using var output = new MemoryStream();
            source.Save(output, DocumentFormat.Odp);
            return await comparison.CheckAsync(id, output.ToArray(), "odp", source, ct);
        });

        AssertScores(scores, lowest: null);
    }

    private async Task<double[]> MeasureAsync(Func<LibreOfficeComparison, string, byte[], CancellationToken, Task<LibreOfficeFile>> check)
    {
        CancellationToken ct = TestContext.CancellationToken;
        CorpusFile[] decks = [.. CorpusApi.Query("format:odp and not hostile and not malformed and not feature:odf-corpus")];
        if (decks.Length == 0 || !decks.All(static file => file.IsCached))
        {
            Assert.Inconclusive("The OpenDocument files of the corpus are not in the cache; run: " + CorpusApi.FetchCommand);
        }

        var runner = LibreOfficeRunner.Require();
        var comparison = new LibreOfficeComparison(runner, ViewerProgram.Require("POWERSHARP_PDFTOPPM", "pdftoppm"));
        var files = new List<LibreOfficeFile>();
        foreach (CorpusFile deck in decks)
        {
            files.Add(await check(comparison, deck.Id, deck.ReadAllBytes(), ct));
        }

        string report = LibreOfficeComparison.ToMarkdown(files, await runner.GetVersionAsync(ct));
        TestContext.WriteLine(report);
        Assert.IsTrue(files.All(static file => file.Pdf.IsConverted), report);
        return [.. files.SelectMany(static file => file.Pages).Select(static page => page.Ssim).Order()];
    }

    private void AssertScores(double[] scores, double? lowest)
    {
        double median = scores[scores.Length / 2];
        double tail = scores[(int)(scores.Length * 0.05)];
        string text = string.Create(CultureInfo.InvariantCulture, $"{scores.Length} pages, median {median:F4}, p05 {tail:F4}");
        TestContext.WriteLine(text);
        Assert.IsGreaterThanOrEqualTo(Median, median, text);
        if (lowest is { } least)
        {
            Assert.IsGreaterThanOrEqualTo(least, tail, text);
        }
    }
}
