// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// PPT to PPTX compared with what PowerPoint makes of the same file (T22.26.04, TR-PPT-004): the XML of each slide with the semantic diff. Each PPT file of the corpus with a second file whose
/// name ends in <c>-converted</c> takes part.
/// </summary>
/// <remarks>
/// <c>ppt-conversion-differences.json</c> has the documented differences: a rule names a place and its cause, and the number of such differences in each deck. A difference without a rule fails,
/// and so does a number that is not right any more, so the list shrinks when the reader gets better.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPT-004")]
public sealed partial class PptToPptxComparisonTests
{
    private const string Converted = "-converted";
    private const string SlidePrefix = "/ppt/slides/slide";
    private const string ListName = "Ppt/ppt-conversion-differences.json";
    private const int MaxDifferences = 1_000_000;
    private const int ShownGroups = 80;

    // When PowerPoint converted the decks, which the fields of date and time show.
    private static readonly DateTimeOffset s_converted = new(2026, 12, 23, 4, 24, 16, TimeSpan.Zero);

    // PowerPoint drops a shape with a dash, compound, cap or arrowhead number that its enumeration does not have; the deck has them on purpose. The reader keeps them with a plain line.
    private static readonly Dictionary<string, (int Slide, string[] Names)[]> s_leftOut = new(StringComparer.Ordinal)
    {
        ["ppt-shape-formats"] = [(17, ["S12"]), (18, ["S4", "S7", "S8", "S10", "S19"])],
    };

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
    private static readonly Lazy<Rule[]> s_rules = new(ReadRules);

    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each PPT file that PowerPoint converted.</summary>
    public static IEnumerable<string> Decks()
    {
        HashSet<string> converted = [.. CorpusApi.Query("format:pptx").Select(static file => file.Id).Where(static id => id.EndsWith(Converted, StringComparison.Ordinal))];
        return CorpusApi.Query("format:ppt").Select(static file => file.Id).Where(id => converted.Contains(id + Converted));
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Slides_AreThoseOfPowerPoint_ApartFromTheDocumentedDifferences(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        CorpusFile conversion = CorpusApi.Default.Get(id + Converted);
        if (!file.IsCached || !conversion.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var presentation = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Ppt, TimeProvider = new TestClock(s_converted) });
        string name = id[(id.LastIndexOf('/') + 1)..];
        foreach ((int number, string[] names) in s_leftOut.GetValueOrDefault(name, []))
        {
            ShapeList shapes = presentation.Slides[number - 1].Shapes.Shapes;
            foreach (string leftOut in names)
            {
                Assert.IsTrue(shapes.Remove(shapes.Single(shape => shape.Name == leftOut)));
            }
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        PackageComparison comparison = PackageComparer.Compare(conversion.ReadAllBytes(), output.ToArray(), maxDifferences: MaxDifferences);

        Assert.IsFalse(comparison.IsTruncated);
        RoundTripFinding[] findings = [.. comparison.Failures.Where(static finding => finding.Path is not null && finding.Part.StartsWith(SlidePrefix, StringComparison.Ordinal))];
        var counts = new Dictionary<Rule, int>();
        var others = new SortedDictionary<string, (int Count, RoundTripFinding First)>(StringComparer.Ordinal);
        WriteReport(name, findings);
        foreach (RoundTripFinding finding in findings)
        {
            string place = Index().Replace(finding.Path!, string.Empty);
            if (s_rules.Value.FirstOrDefault(rule => rule.Matches(place, finding.Kind)) is { } rule)
            {
                counts[rule] = counts.GetValueOrDefault(rule) + 1;
                continue;
            }

            string key = place + " " + finding.Kind;
            others[key] = others.TryGetValue(key, out (int Count, RoundTripFinding First) known) ? (known.Count + 1, known.First) : (1, finding);
        }

        string[] unknown = [.. others.OrderByDescending(static group => group.Value.Count).Take(ShownGroups).Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Value.Count} x {group.Key}, first: {group.Value.First}"))];
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {findings.Length} differences, {others.Count} kinds without a rule"));
        Assert.IsEmpty(unknown, "Differences without a rule:\n" + string.Join('\n', unknown));

        string[] wrong = [.. s_rules.Value
            .Select(rule => (rule.Id, Listed: rule.Decks.GetValueOrDefault(name), Found: counts.GetValueOrDefault(rule)))
            .Where(static entry => entry.Listed != entry.Found)
            .Select(static entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Id}: {entry.Found} found, {entry.Listed} in the list"))];
        Assert.IsEmpty(wrong, "The numbers of the list are not right any more:\n" + string.Join('\n', wrong));
    }

    // One line for each kind of difference: the number, the place, the kind and the values of the first one.
    private void WriteReport(string name, RoundTripFinding[] findings)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "reports", "ppt-comparison");
        _ = Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".tsv");
        File.WriteAllLines(path, findings
            .GroupBy(static finding => (Place: Index().Replace(finding.Path!, string.Empty), finding.Kind))
            .OrderBy(static group => group.Key.Place, StringComparer.Ordinal)
            .ThenBy(static group => group.Key.Kind, StringComparer.Ordinal)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Count()}\t{group.Key.Place}\t{group.Key.Kind}\t{group.First().Expected}\t{group.First().Actual}")));
        TestContext.AddResultFile(path);
    }

    [TestMethod]
    public void List_HasACauseForEachRule_AndNamesDecksOfTheCorpus()
    {
        HashSet<string> names = [.. Decks().Select(static id => id[(id.LastIndexOf('/') + 1)..])];

        Assert.IsNotEmpty(names);
        CollectionAssert.AllItemsAreUnique(s_rules.Value.Select(static rule => rule.Id).ToArray());
        foreach (Rule rule in s_rules.Value)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(rule.Cause), rule.Id);
            Assert.IsNotEmpty(rule.Decks, rule.Id);
            Assert.IsEmpty(rule.Decks.Keys.Except(names).ToArray(), rule.Id);
        }
    }

    private static Rule[] ReadRules()
    {
        using Stream stream = typeof(PptToPptxComparisonTests).Assembly.GetManifestResourceStream(ListName) ?? throw new InvalidOperationException(ListName + " is not embedded.");
        return JsonSerializer.Deserialize<Rule[]>(stream, s_json)!;
    }

    [GeneratedRegex(@"\[\d+\]", RegexOptions.CultureInvariant)]
    private static partial Regex Index();

    /// <summary>One documented difference.</summary>
    /// <param name="Id">The name of the rule.</param>
    /// <param name="Path">A regular expression for the path without the numbers of the siblings.</param>
    /// <param name="Kinds">The kinds of the difference.</param>
    /// <param name="Cause">Why PowerPoint and the reader differ.</param>
    /// <param name="Decks">How many of them each deck has.</param>
    private sealed record Rule(string Id, string Path, string[] Kinds, string Cause, Dictionary<string, int> Decks)
    {
        private Regex? _path;

        internal bool Matches(string place, string kind)
        {
            _path ??= new Regex(Path, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            return Kinds.Contains(kind, StringComparer.Ordinal) && _path.IsMatch(place);
        }
    }
}
