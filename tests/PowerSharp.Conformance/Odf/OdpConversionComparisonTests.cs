// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.External;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Odf;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// PPTX to ODP compared with what LibreOffice makes of the same file, and ODP to PPTX with what PowerPoint makes of it (T23.25.03, TR-ODP-004): one reader reads both files, and the slides are
/// compared shape by shape. The losses of PPTX to ODP to PPTX (TR-ODP-005) are those of <see cref="LosslessOdpRoundTripTests"/>.
/// </summary>
/// <remarks>
/// <c>odp-conversion-differences.json</c> (LibreOffice) and <c>odp-powerpoint-differences.json</c> have the decks and the documented differences: a rule names an aspect, the shapes, the values and
/// the cause, and the number of such differences in each deck. A difference without a rule fails, and so does a number that is not right any more. The numbers are those of one version of
/// LibreOffice; another one makes the test inconclusive. The files of PowerPoint are in the corpus, with names that end in <c>-converted</c>.
/// </remarks>
[TestClass]
[Requirement("TR-ODP-004")]
public sealed class OdpConversionComparisonTests
{
    private const string ListName = "Odf/odp-conversion-differences.json";
    private const string PowerPointListName = "Odf/odp-powerpoint-differences.json";
    private const string Converted = "-converted";
    private const string Finding = "ODP-CONVERSION";
    private const int ShownGroups = 80;

    // LibreOffice counts in 1/100 mm, and rounds the place and the size of a shape on their own.
    private const long ToleranceEmu = 1080;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
    private static readonly Lazy<DifferenceList> s_list = new(static () => ReadList(ListName));
    private static readonly Lazy<DifferenceList> s_powerPoint = new(static () => ReadList(PowerPointListName));

    // When PowerPoint converted the decks, which the fields of date and time show.
    private static readonly DateTimeOffset s_converted = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each deck of the list.</summary>
    public static IEnumerable<string> Decks()
    {
        return s_list.Value.Decks;
    }

    /// <summary>The manifest ID of each ODP file that PowerPoint converted.</summary>
    public static IEnumerable<string> PowerPointDecks()
    {
        HashSet<string> converted = [.. CorpusApi.Query("format:pptx").Select(static file => file.Id).Where(static id => id.EndsWith(Converted, StringComparison.Ordinal))];
        return CorpusApi.Query("format:odp").Select(static file => file.Id).Where(id => converted.Contains(id + Converted));
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DynamicData(nameof(PowerPointDecks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Slides_AreThoseOfPowerPoint_ApartFromTheDocumentedDifferences(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        CorpusFile conversion = CorpusApi.Default.Get(id + Converted);
        if (!file.IsCached || !conversion.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var source = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Odp, TimeProvider = new TestClock(s_converted) });
        using var output = new MemoryStream();
        source.Save(output, DocumentFormat.Pptx);
        using var actual = Presentation.Load(output.ToArray());
        using var expected = Presentation.Load(conversion.ReadAllBytes());

        Check(s_powerPoint.Value, id, Compare(expected, actual), Compare(source, actual));
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [DynamicData(nameof(Decks))]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DoNotParallelize]
    public async Task Slides_AreThoseOfLibreOffice_ApartFromTheDocumentedDifferences(string id)
    {
        CancellationToken ct = TestContext.CancellationToken;
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        var runner = LibreOfficeRunner.Require();
        string version = await runner.GetVersionAsync(ct);
        if (version != s_list.Value.LibreOffice)
        {
            Assert.Inconclusive("The list has the differences of LibreOffice " + s_list.Value.LibreOffice + ", and this is " + version + ".");
        }

        byte[] input = file.ReadAllBytes();
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "deck.pptx");
        await File.WriteAllBytesAsync(path, input, ct);
        LibreOfficeConversion conversion = await runner.ConvertAsync(path, "odp", Path.Combine(folder.Path, "out"), ct);
        Assert.IsTrue(conversion.IsConverted, conversion.Message);
        using var expected = Presentation.Load(await File.ReadAllBytesAsync(conversion.OutputPath!, ct));
        using var source = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        using Presentation actual = ThroughOdp(source);

        Check(s_list.Value, id, Compare(expected, actual), Compare(source, actual));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(ListName, "format:pptx")]
    [DataRow(PowerPointListName, "format:odp")]
    public void List_HasACauseForEachRule_AndNamesDecksOfTheCorpus(string name, string query)
    {
        DifferenceList list = ReadList(name);

        Assert.IsNotEmpty(list.Decks);
        CollectionAssert.AllItemsAreUnique(list.Decks);
        CollectionAssert.AllItemsAreUnique(list.Rules.Select(static rule => rule.Id).ToArray());
        CollectionAssert.IsSubsetOf(list.Decks, CorpusApi.Query(query).Select(static file => file.Id).ToArray());
        foreach (Rule rule in list.Rules)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(rule.Cause), rule.Id);
            Assert.IsNotEmpty(rule.Decks, rule.Id);
            CollectionAssert.IsSubsetOf(rule.Decks.Keys, list.Decks, rule.Id);
        }

        if (name == PowerPointListName)
        {
            CollectionAssert.AreEquivalent(PowerPointDecks().ToArray(), list.Decks);
        }
    }

    // The masters and layouts of the two differ by nature: LibreOffice makes a master page for each layout, and the slides show what comes from them.
    private static RoundTripFinding[] Compare(Presentation expected, Presentation actual)
    {
        var comparison = new PresentationComparison(Finding, ToleranceEmu, [], new Dictionary<string, string[]>(), []);
        comparison.Compare(expected, actual);
        return [.. comparison.Failures.Where(static finding => finding.Part.StartsWith("slide ", StringComparison.Ordinal))];
    }

    private static Presentation ThroughOdp(Presentation source)
    {
        using var output = new MemoryStream();
        source.Save(output, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.LibreOffice } });
        return Presentation.Load(output.ToArray());
    }

    private void Check(DifferenceList list, string id, RoundTripFinding[] findings, RoundTripFinding[] losses)
    {
        // What PowerSharp writes is what the PPTX file says when the comparison with that has no such value.
        HashSet<(string Part, string Kind, string? Actual)> lost = [.. losses.Select(static loss => (loss.Part, loss.Kind, loss.Actual))];
        bool IsOfSource(RoundTripFinding finding)
        {
            return !lost.Contains((finding.Part, finding.Kind, finding.Actual));
        }

        WriteReport(id, findings, IsOfSource);
        var counts = new Dictionary<Rule, int>();
        var others = new List<RoundTripFinding>();
        foreach (RoundTripFinding finding in findings)
        {
            if (list.Rules.FirstOrDefault(rule => rule.Decks.ContainsKey(id) && rule.Matches(finding, IsOfSource(finding))) is { } rule)
            {
                counts[rule] = counts.GetValueOrDefault(rule) + 1;
            }
            else
            {
                others.Add(finding);
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {findings.Length} differences, {others.Count} without a rule"));
        Assert.IsEmpty(others, "Differences without a rule:\n" + string.Join('\n', others.Take(ShownGroups)));
        string[] wrong = [.. list.Rules
            .Select(rule => (rule.Id, Listed: rule.Decks.GetValueOrDefault(id), Found: counts.GetValueOrDefault(rule)))
            .Where(static entry => entry.Listed != entry.Found)
            .Select(static entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Id}: {entry.Found} found, {entry.Listed} in the list"))];
        Assert.IsEmpty(wrong, "The numbers of the list are not right any more:\n" + string.Join('\n', wrong));
    }

    private void WriteReport(string id, RoundTripFinding[] findings, Func<RoundTripFinding, bool> isOfSource)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "reports", "odp-comparison");
        _ = Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, id[(id.LastIndexOf('/') + 1)..] + ".tsv");
        File.WriteAllLines(path, findings.Select(finding => string.Join('\t', finding.Part, finding.Path, finding.Kind, finding.Expected, finding.Actual, isOfSource(finding) ? "source" : "lost").ReplaceLineEndings(" ")));
        TestContext.AddResultFile(path);
    }

    private static DifferenceList ReadList(string name)
    {
        using Stream stream = typeof(OdpConversionComparisonTests).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " is not embedded.");
        return JsonSerializer.Deserialize<DifferenceList>(stream, s_json)!;
    }

    /// <summary>The decks and what is documented about them.</summary>
    /// <param name="LibreOffice">The version that the numbers are of; <see langword="null"/> in the list for PowerPoint, whose files do not change.</param>
    /// <param name="Decks">The manifest IDs.</param>
    /// <param name="Rules">The rules; the first one that has the deck and matches counts.</param>
    private sealed record DifferenceList(string? LibreOffice, string[] Decks, Rule[] Rules);

    /// <summary>One documented difference.</summary>
    /// <param name="Id">The name of the rule.</param>
    /// <param name="Aspects">What differs.</param>
    /// <param name="Path">A regular expression for the names of the shape and its groups, or <see langword="null"/> for any.</param>
    /// <param name="Expected">A regular expression for the value of LibreOffice or PowerPoint, or <see langword="null"/> for any.</param>
    /// <param name="Actual">A regular expression for the value of PowerSharp, or <see langword="null"/> for any.</param>
    /// <param name="IsOfSource">Whether the value of PowerSharp is that of the source file, so that it is the other program that reads it otherwise; <see langword="null"/> for both.</param>
    /// <param name="Cause">Why the two differ.</param>
    /// <param name="Decks">How many of them each deck has.</param>
    private sealed record Rule(string Id, string[] Aspects, string? Path, string? Expected, string? Actual, bool? IsOfSource, string Cause, Dictionary<string, int> Decks)
    {
        internal bool Matches(RoundTripFinding finding, bool isOfSource)
        {
            return (IsOfSource ?? isOfSource) == isOfSource && Aspects.Contains(finding.Kind, StringComparer.Ordinal) && IsMatch(Path, finding.Path) && IsMatch(Expected, finding.Expected) && IsMatch(Actual, finding.Actual);
        }

        private static bool IsMatch(string? pattern, string? value)
        {
            return pattern is null || Regex.IsMatch(value ?? string.Empty, pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        }
    }
}
