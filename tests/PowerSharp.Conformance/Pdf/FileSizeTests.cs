// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Conformance.Determinism;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// The size of the PDF exports of the generated benchmark decks against PowerPoint's own exports of the same files (T27.25.02, NFR-PDF-003). <c>corpus/perf/pdf-sizes.json</c> has the hash of the
/// unpacked content of each deck, because the deflater is not the same on every platform, and the size of PowerPoint's file, with the platform. PowerPoint for Windows writes smaller pictures than
/// PowerPoint for macOS, so its files are compared with <see cref="PdfImageOptions.PowerPoint"/> and those of macOS with the default options (D-205). PowerPoint takes at most 40 slides at a time
/// here, so the deck of size M is cut and the larger ones are left out.
/// </summary>
/// <remarks>With <c>POWERSHARP_PDF_SIZE_DECKS</c> the test writes the decks and their hashes into that folder, for another measurement.</remarks>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("NFR-PDF-003")]
public sealed class FileSizeTests
{
    private const int MostSlides = 40;

    /// <summary>The signature and the chunk IHDR of a PNG file.</summary>
    private const int PngHeader = 33;

    private const double UsualMedian = 1.2;
    private const double SmallestMedian = 0.8;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Exports_AreAboutAsLargeAsThoseOfPowerPoint()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "perf", "pdf-sizes.json")));
        ILookup<string, JsonElement> references = json.RootElement.GetProperty("decks").EnumerateArray().ToLookup(static deck => deck.GetProperty("deck").GetString()!, StringComparer.Ordinal);
        var usual = new SortedDictionary<string, List<double>>(StringComparer.Ordinal);
        var smallest = new SortedDictionary<string, List<double>>(StringComparer.Ordinal);
        StringBuilder report = new("| Deck | Platform | PowerPoint | Default | Ratio | Its settings | Ratio | Smallest | Ratio |\n|---|---|---:|---:|---:|---:|---:|---:|---:|\n");
        foreach ((string name, byte[] file) in Decks())
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            if (Environment.GetEnvironmentVariable("POWERSHARP_PDF_SIZE_DECKS") is { Length: > 0 } folder)
            {
                File.WriteAllBytes(Path.Combine(folder, name + ".pptx"), file);
                File.WriteAllText(Path.Combine(folder, name + ".sha256"), HashOf(file));
                continue;
            }

            if (!references.Contains(name))
            {
                TestContext.WriteLine($"{name}: nobody measured PowerPoint's export yet.");
                continue;
            }

            using var deck = Presentation.Load(file);
            long standard = Export(deck, new PdfExportOptions());
            long small = Export(deck, new PdfExportOptions { Images = new PdfImageOptions { Compression = PdfImageCompression.Smallest, MaxPictureDpi = 150 } });
            foreach (JsonElement reference in references[name])
            {
                Assert.AreEqual(reference.GetProperty("sha256").GetString(), HashOf(file), $"{name} is not the deck that PowerPoint exported: measure again.");
                long expected = reference.GetProperty("powerPointBytes").GetInt64();
                string platform = reference.GetProperty("platform").GetString()!;
                long same = platform.EndsWith("Windows", StringComparison.Ordinal) ? Export(deck, new PdfExportOptions { Images = PdfImageOptions.PowerPoint }) : standard;
                double usualRatio = (double)same / expected;
                double smallRatio = (double)small / expected;
                Add(usual, platform, usualRatio);
                Add(smallest, platform, smallRatio);
                _ = report.Append(CultureInfo.InvariantCulture, $"| {name} | {platform} | {expected} | {standard} | {(double)standard / expected:P0} | {same} | {usualRatio:P0} | {small} | {smallRatio:P0} |\n");
            }
        }

        if (usual.Count == 0)
        {
            Assert.Inconclusive("No deck was compared: corpus/perf/pdf-sizes.json has no size of PowerPoint's export, or the decks were only written.");
        }

        _ = report.Append('\n');
        foreach (string platform in usual.Keys)
        {
            _ = report.Append(CultureInfo.InvariantCulture, $"Median of {platform}: {Median(usual, platform):P0} of its size with the settings of its platform (limit {UsualMedian:P0}), {Median(smallest, platform):P0} with the smallest pictures (limit {SmallestMedian:P0}).\n");
        }

        TestContext.WriteLine(report.ToString());
        if (TestContext.TestRunResultsDirectory is { } results)
        {
            File.WriteAllText(Path.Combine(results, "pdf-sizes.md"), report.ToString());
        }

        foreach (string platform in usual.Keys)
        {
            Assert.IsLessThanOrEqualTo(UsualMedian, Median(usual, platform), report.ToString());
            Assert.IsLessThanOrEqualTo(SmallestMedian, Median(smallest, platform), report.ToString());
        }
    }

    private static void Add(SortedDictionary<string, List<double>> ratios, string platform, double ratio)
    {
        if (!ratios.TryGetValue(platform, out List<double>? list))
        {
            ratios.Add(platform, list = []);
        }

        list.Add(ratio);
    }

    private static double Median(SortedDictionary<string, List<double>> ratios, string platform)
    {
        return PowerSharp.Testing.Visual.Thresholds.Median(ratios[platform]);
    }

    /// <summary>The hash of the names and the unpacked content of the parts, those of the workbooks in the deck included. Of a PNG picture, whose pixels are packed, it takes only the header. The properties of the document, which no page shows, are left out.</summary>
    private static string HashOf(byte[] file)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(hash, file);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void Add(IncrementalHash hash, byte[] package)
    {
        foreach ((string name, byte[] data) in DeflateNeutral.Parts(package))
        {
            if (name.StartsWith("docProps/", StringComparison.Ordinal))
            {
                continue;
            }

            hash.AppendData(Encoding.UTF8.GetBytes(name));
            if (DeflateNeutral.IsZip(data))
            {
                Add(hash, data);
            }
            else
            {
                hash.AppendData(name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? data.AsSpan(0, Math.Min(data.Length, PngHeader)) : data);
            }
        }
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

            // PowerPoint exported the decks when the default notes master still had an autofit. The pages of the slides do not show it.
            if (deck.NotesMaster?.Shapes.Shapes.OfType<VectorShape>().FirstOrDefault(static shape => shape.Placeholder?.Type == PlaceholderRole.Body) is { TextBody: { } notes })
            {
                notes.Properties.Autofit = new Autofit.Normal();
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
