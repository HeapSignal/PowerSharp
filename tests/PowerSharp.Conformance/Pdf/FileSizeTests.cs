// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// The size of the PDF exports of the generated benchmark decks against PowerPoint's own exports of the same files (T27.25.02, NFR-PDF-003). <c>corpus/perf/pdf-sizes.json</c> has the hash of each
/// deck and the size of PowerPoint's file, with the platform. PowerPoint for Windows writes smaller pictures than PowerPoint for macOS, so its files are compared with
/// <see cref="PdfImageOptions.PowerPoint"/> and those of macOS with the default options (D-205). PowerPoint takes at most 40 slides at a time here, so the deck of size M is cut and the larger ones are left out.
/// </summary>
/// <remarks>With <c>POWERSHARP_PDF_SIZE_DECKS</c> the test writes the decks into that folder, for another measurement.</remarks>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("NFR-PDF-003")]
public sealed class FileSizeTests
{
    private const int MostSlides = 40;
    private const double UsualMedian = 1.2;
    private const double SmallestMedian = 0.8;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Exports_AreAboutAsLargeAsThoseOfPowerPoint()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "perf", "pdf-sizes.json")));
        var references = json.RootElement.GetProperty("decks").EnumerateArray().ToDictionary(static deck => deck.GetProperty("deck").GetString()!, StringComparer.Ordinal);
        List<double> usual = [];
        List<double> smallest = [];
        StringBuilder report = new("| Deck | PowerPoint | Default | Ratio | Its settings | Ratio | Smallest | Ratio |\n|---|---:|---:|---:|---:|---:|---:|---:|\n");
        foreach ((string name, byte[] file) in Decks())
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            if (Environment.GetEnvironmentVariable("POWERSHARP_PDF_SIZE_DECKS") is { Length: > 0 } folder)
            {
                File.WriteAllBytes(Path.Combine(folder, name + ".pptx"), file);
                continue;
            }

            if (!references.TryGetValue(name, out JsonElement reference))
            {
                TestContext.WriteLine($"{name}: nobody measured PowerPoint's export yet.");
                continue;
            }

            Assert.AreEqual(reference.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(file)), $"{name} is not the deck that PowerPoint exported: measure again.");
            long expected = reference.GetProperty("powerPointBytes").GetInt64();
            using var deck = Presentation.Load(file);
            bool windows = reference.GetProperty("platform").GetString()!.EndsWith("Windows", StringComparison.Ordinal);
            long standard = Export(deck, new PdfExportOptions());
            long same = windows ? Export(deck, new PdfExportOptions { Images = PdfImageOptions.PowerPoint }) : standard;
            long small = Export(deck, new PdfExportOptions { Images = new PdfImageOptions { Compression = PdfImageCompression.Smallest, SufficientResolution = 150 } });
            usual.Add((double)same / expected);
            smallest.Add((double)small / expected);
            _ = report.Append(CultureInfo.InvariantCulture, $"| {name} | {expected} | {standard} | {(double)standard / expected:P0} | {same} | {usual[^1]:P0} | {small} | {smallest[^1]:P0} |\n");
        }

        if (usual.Count == 0)
        {
            Assert.Inconclusive("No deck was compared: corpus/perf/pdf-sizes.json has no size of PowerPoint's export, or the decks were only written.");
        }

        double usualMedian = PowerSharp.Testing.Visual.Thresholds.Median(usual);
        double smallMedian = PowerSharp.Testing.Visual.Thresholds.Median(smallest);
        _ = report.Append(CultureInfo.InvariantCulture, $"\nMedian: {usualMedian:P0} of PowerPoint's size with the settings of its platform (limit {UsualMedian:P0}), {smallMedian:P0} with the smallest pictures (limit {SmallestMedian:P0}).\n");
        TestContext.WriteLine(report.ToString());
        if (TestContext.TestRunResultsDirectory is { } results)
        {
            File.WriteAllText(Path.Combine(results, "pdf-sizes.md"), report.ToString());
        }

        Assert.IsLessThanOrEqualTo(UsualMedian, usualMedian, report.ToString());
        Assert.IsLessThanOrEqualTo(SmallestMedian, smallMedian, report.ToString());
    }

    private static IEnumerable<(string Name, byte[] File)> Decks()
    {
        foreach (SizeClass size in new[] { SizeClass.XS, SizeClass.S, SizeClass.M })
        {
            using Presentation deck = CorpusGenerator.Create(size);
            while (deck.Slides.Count > MostSlides)
            {
                deck.Slides.RemoveAt(deck.Slides.Count - 1);
            }

            yield return (size.ToString().ToLowerInvariant() + "-1", CorpusGenerator.Save(deck, DocumentFormat.Pptx));
        }
    }

    private static long Export(Presentation deck, PdfExportOptions options)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, options);
        return output.Length;
    }
}
