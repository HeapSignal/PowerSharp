// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>Every chart of the corpus loads and saves without a semantic difference, copied and written from the model (T16.02.01).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-001")]
[Requirement("FR-CHM-410")]
[Requirement("FR-CHM-412")]
[Requirement("FR-CHM-413")]
public sealed partial class ChartRoundTripTests
{
    private const int MinimumCharts = 400;

    private static readonly SaveOptions s_rewrite = new() { Pptx = new PptxSaveOptions { ForceRewrite = true } };

    public static IEnumerable<string> Files()
    {
        return ChartCorpus.Ids();
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheManifest_HasEveryFeature()
    {
        IReadOnlyList<ChartFile> files = ChartCorpus.Read();
        Assert.IsGreaterThanOrEqualTo(MinimumCharts, files.Sum(static file => file.Charts.Count));
        Assert.AreSequenceEqual([.. files.Where(static file => !IsGenerated(file)).Select(static file => file.Id).Order(StringComparer.Ordinal)], [.. files.Where(static file => !IsGenerated(file)).Select(static file => file.Id)]);
        Assert.AreSequenceEqual([.. ChartDecks.All.Keys], [.. files.Where(IsGenerated).Select(static file => file.Id[ChartCorpus.GeneratedPrefix.Length..])]);
        Assert.IsEmpty(files.Where(static file => file.License.Length == 0 || file.Producer.Length == 0).Select(static file => file.Id));
        foreach (ChartFile file in files.Where(static file => !IsGenerated(file)))
        {
            Assert.AreEqual(Corpus.Default.Get(file.Id).Sha256, file.Sha256, file.Id);
        }

        var tags = files.SelectMany(static file => file.Charts).SelectMany(static chart => chart.Tags).ToHashSet(StringComparer.Ordinal);
        Assert.IsEmpty(ChartCorpus.Wanted.Except(tags), "Features without a chart.");
        Assert.IsEmpty(files.SelectMany(static file => file.Charts.Where(static chart => chart.Tags.Count == 0).Select(chart => file.Id + " " + chart.Part)), "Charts without a tag.");
        Assert.IsTrue(files.Any(static file => file.Producer.StartsWith("LibreOffice", StringComparison.Ordinal)), "The files of a producer other than PowerPoint.");
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HasTheTagsOfTheManifest(string id)
    {
        IReadOnlyList<ChartEntry> charts = ChartCorpus.Scan(ChartCorpus.ReadAllBytes(id));
        Assert.AreEqual(Text(ChartCorpus.Read().Single(file => file.Id == id).Charts), Text(charts), id);

        static string Text(IEnumerable<ChartEntry> charts)
        {
            return string.Join('\n', charts.OrderBy(static chart => chart.Part, StringComparer.Ordinal).Select(static chart => chart.Part + ": " + string.Join(' ', chart.Tags)));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void LoadAndSave_ChangesNothing(string id)
    {
        IRoundTripSubject subject = RoundTripSubject.Create("pptx", static input => Presentation.Load(input), static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, ChartCorpus.ReadAllBytes(id));
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + "\n" + string.Join('\n', result.Failures.Take(20)));
    }

    // The chart parts come from the model here; the workbooks and the other parts of a chart keep their bytes.
    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-PPTX-067")]
    public void WrittenFromTheModel_AChartKeepsItsContent(string id)
    {
        byte[] input = ChartCorpus.ReadAllBytes(id);
        IRoundTripSubject subject = RoundTripSubject.Create("pptx", static package => Presentation.Load(package), static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx, s_rewrite));
        RoundTripFileResult result = ChartEqualForms.Run(subject, id, input);
        string[] differences = [.. result.Failures.Where(finding => !IsRepaired(input, finding)).Select(static finding => finding.ToString())];
        Assert.IsEmpty(differences, id + "\n" + string.Join('\n', differences.Take(20)));
        Assert.IsTrue(result.Outcome is RoundTripOutcome.Passed or RoundTripOutcome.Failed, id + " " + result.SkipReason);

        Dictionary<string, byte[]> before = Workbooks(input);
        Dictionary<string, byte[]> after = Workbooks(FeatureCorpus.Rewrite(input));
        CollectionAssert.AreEquivalent(before.Keys, after.Keys, id);
        foreach ((string part, byte[] bytes) in before)
        {
            CollectionAssert.AreEqual(bytes, after[part], id + " " + part);
        }
    }

    // What the reader leaves out or repairs in the files of LibreOffice 26.8: the third axis of a 3D line chart, which it writes as a second category axis
    // instead of a series axis (PS1604, SR-CHM-033), and points that say nothing but their index (SR-CHM-050).
    private static bool IsRepaired(byte[] input, RoundTripFinding finding)
    {
        const string PlotArea = "/c:chartSpace/c:chart/c:plotArea";
        switch (finding.Path)
        {
            case PlotArea + "/c:line3DChart/c:axId[3]@val":
                return ReadPart().Descendants().Where(static element => element.Name.LocalName is "catAx" or "valAx" or "dateAx" or "serAx")
                    .Single(axis => axis.Elements().Any(element => element.Name.LocalName == "axId" && element.Attribute("val")?.Value == finding.Expected)).Name.LocalName == "catAx";
            case PlotArea + "/c:serAx":
                return finding.Expected is null && ReadPart().Descendants().All(static element => element.Name.LocalName != "serAx");
            case { } path when finding.Kind == "MissingElement" && PointPattern().Match(path) is { Success: true } point:
                XElement series = ReadPart().Descendants().Where(element => element.Name.LocalName == point.Groups[1].Value).Single().Elements().Where(static element => element.Name.LocalName == "ser")
                    .ElementAt(point.Groups[2].Success ? int.Parse(point.Groups[2].Value, CultureInfo.InvariantCulture) - 1 : 0);
                return series.Elements().Where(static element => element.Name.LocalName == "dPt").ElementAt(point.Groups[3].Success ? int.Parse(point.Groups[3].Value, CultureInfo.InvariantCulture) - 1 : 0)
                    .Elements().All(static element => element.Name.LocalName == "idx");
            default:
                return false;
        }

        XElement ReadPart()
        {
            using var archive = new ZipArchive(new MemoryStream(input, writable: false));
            using Stream part = archive.GetEntry(finding.Part[1..])!.Open();
            return XElement.Load(part);
        }
    }

    [GeneratedRegex(@"^/c:chartSpace/c:chart/c:plotArea/c:(\w+)/c:ser(?:\[(\d+)\])?/c:dPt(?:\[(\d+)\])?$", RegexOptions.CultureInvariant)]
    private static partial Regex PointPattern();

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("UnexpectedElement", null, "<c:showDLblsOverMax val=\"1\"/>", true)]
    [DataRow("UnexpectedElement", null, "<c:showDLblsOverMax val=\"0\"/>", false, DisplayName = "Another value than that of an absent element")]
    [DataRow("UnexpectedElement", null, "<c:date1904 val=\"1\"/>", true)]
    [DataRow("UnexpectedElement", null, "<c:gapWidth val=\"150\"/>", false, DisplayName = "Not written always")]
    [DataRow("MissingElement", "<c:showDLblsOverMax val=\"1\"/>", null, false)]
    [DataRow("Text", "2.2000000000000002", "2.2", true)]
    [DataRow("Text", "2.2", "2.3", false)]
    [DataRow("Text", "a", "b", false)]
    public void OnlyFormsWithoutAnEffect_AreEqual(string kind, string? expected, string? actual, bool isEqual)
    {
        Assert.AreEqual(isEqual, ChartEqualForms.IsEqual(new RoundTripFinding("PSH-RT-004", "/ppt/charts/chart1.xml", null, kind, expected, actual, null)));
    }

    [TestMethod]
    public void AChangedGapWidth_IsFound()
    {
        IRoundTripSubject subject = RoundTripSubject.Create("pptx", static input => Presentation.Load(input), static (presentation, output) =>
        {
            using var saved = new MemoryStream();
            presentation.Save(saved, DocumentFormat.Pptx);
            output.Write(ChangeGapWidth(saved.ToArray()));
        });

        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile("changed", ChartDecks.Columns());

        Assert.AreEqual(RoundTripOutcome.Failed, result.Outcome);
        RoundTripFinding finding = result.Failures.Single(static finding => finding.RuleId == "PSH-RT-004");
        StringAssert.Contains(finding.ToString(), "/ppt/charts/chart1.xml");
        StringAssert.Contains(finding.ToString(), "c:gapWidth");
        Assert.AreEqual(("150", "151"), (finding.Expected, finding.Actual));
    }

    private static bool IsGenerated(ChartFile file)
    {
        return file.Id.StartsWith(ChartCorpus.GeneratedPrefix, StringComparison.Ordinal);
    }

    private static Dictionary<string, byte[]> Workbooks(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal)))
        {
            using Stream content = entry.Open();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            parts.Add(entry.FullName, copy.ToArray());
        }

        return parts;
    }

    private static byte[] ChangeGapWidth(byte[] package)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            using Stream part = zip.GetEntry("ppt/charts/chart1.xml")!.Open();
            using var copy = new MemoryStream();
            part.CopyTo(copy);
            string text = Encoding.UTF8.GetString(copy.ToArray());
            StringAssert.Contains(text, "<c:gapWidth val=\"150\"/>");
            part.SetLength(0);
            part.Write(Encoding.UTF8.GetBytes(text.Replace("<c:gapWidth val=\"150\"/>", "<c:gapWidth val=\"151\"/>", StringComparison.Ordinal)));
        }

        return stream.ToArray();
    }
}
