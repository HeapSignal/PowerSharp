// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Charts.Injection;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts;

/// <summary>Content that nothing knows stays at its place in every part of a chart (T16.02.05), in charts that have between them every kind of group, layout, user shape and related part of the corpus.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-005")]
[Requirement("FR-CHM-410")]
[Requirement("FR-CHM-411")]
[Requirement("SR-CHM-135")]
public sealed class ChartPreservationTests
{
    private const int SubsetCharts = 20;

    private static readonly string[] s_roots = ["chartSpace", "chartStyle", "colorStyle", "userShapes"];

    private static readonly Lazy<(string Id, string Part)[]> s_subset = new(Choose);

    public static IEnumerable<object[]> Charts()
    {
        return s_subset.Value.Select(static chart => new object[] { chart.Id, chart.Part });
    }

    [TestMethod]
    public void TheInjector_ReachesEveryKindOfAnchor()
    {
        Assert.HasCount(SubsetCharts, s_subset.Value);
        var counts = new Dictionary<InjectionKind, int>();
        var roots = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string id, string part) in s_subset.Value.Where(static chart => chart.Id.StartsWith(ChartCorpus.GeneratedPrefix, StringComparison.Ordinal)))
        {
            var package = ChartPackage.Read(ChartCorpus.ReadAllBytes(id));
            foreach (string name in Family(package, part))
            {
                Dictionary<InjectionKind, int> added = ChartInjector.Inject(package, name);
                _ = roots.Add(package.Xml(name).Name.LocalName);
                Assert.IsTrue(added.All(static kind => kind.Value > 0) || package.Xml(name).Name.LocalName is "colorStyle" or "userShapes", name + ": " + string.Join(' ', added));
                Assert.AreEqual(added.Values.Sum(), ChartInjector.Find(package, name).Count, name);
                foreach ((InjectionKind kind, int count) in added)
                {
                    counts[kind] = counts.GetValueOrDefault(kind) + count;
                }
            }
        }

        Assert.IsTrue(Enum.GetValues<InjectionKind>().All(kind => counts.GetValueOrDefault(kind) > 0), string.Join(' ', counts));
        CollectionAssert.IsSubsetOf(s_roots, roots.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Charts))]
    public void WithoutAnEdit_ThePartsKeepTheirBytes(string id, string part)
    {
        ChartPackage input = Inject(id, part);
        using Presentation presentation = Load(input.ToArray());

        var output = ChartPackage.Read(ChartScenarios.Save(presentation));

        foreach (string name in Family(input, part))
        {
            CollectionAssert.AreEqual(input[name], output[name], name);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Charts))]
    public void AfterAnEdit_EachPieceIsAtItsPlace(string id, string part)
    {
        ChartPackage input = Inject(id, part);

        var output = ChartPackage.Read(FeatureCorpus.Rewrite(input.ToArray()));

        foreach (string name in Family(input, part))
        {
            AssertSame(ChartInjector.Find(input, name), ChartInjector.Find(output, name, input.Xml(name)), name);
        }
    }

    // A copy in another presentation has other relationships.
    [TestMethod]
    [DynamicData(nameof(Charts))]
    public void InACopy_EachPieceIsAtItsPlace(string id, string part)
    {
        ChartPackage input = Inject(id, part);
        using Presentation target = Copy(input.ToArray(), part);

        using var stream = new MemoryStream();
        target.Save(stream, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });

        var output = ChartPackage.Read(stream.ToArray());
        string[] before = Family(input, part);
        string copy = output.Names.Single(ChartCorpus.IsChart);

        // A new chart part gets the style parts that the input does not have; nothing was injected into them.
        HashSet<string> types = [.. before.Skip(1).Select(name => TypeOf(input, part, name))];
        string[] after = [.. Family(output, copy).Where(name => name == copy || types.Contains(TypeOf(output, copy, name)))];
        Assert.HasCount(before.Length, after);
        for (int index = 0; index < before.Length; index++)
        {
            AssertSame(ChartInjector.Find(input, before[index]), ChartInjector.Find(output, after[index], input.Xml(before[index])), before[index] + " as " + after[index]);
        }
    }

    /// <summary>Copies the first frame with a chart part into a new presentation.</summary>
    internal static Presentation Copy(byte[] package, string part)
    {
        var target = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        Slide slide = target.Slides.Add(target.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        using Presentation source = Load(package);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        IReadOnlyList<string[]> slides = ChartCorpus.Frames(zip);
        int index = Enumerable.Range(0, slides.Count).First(number => slides[number].Contains(part, StringComparer.Ordinal));
        _ = slide.Shapes.Shapes.InsertCopy(0, source.Slides[index].Shapes.Descendants().OfType<ChartShape>().ElementAt(Array.IndexOf(slides[index], part)));
        return target;
    }

    private static void AssertSame(IReadOnlyList<string> expected, IReadOnlyList<string> actual, string part)
    {
        string[] lost = [.. expected.Except(actual)];
        string[] added = [.. actual.Except(expected)];
        Assert.IsTrue(lost.Length == 0 && added.Length == 0 && expected.Count == actual.Count, $"{part}: {lost.Length} of {expected.Count} pieces are not at their place\n{string.Join('\n', lost.Take(12))}\nbut\n{string.Join('\n', added.Take(12))}");
    }

    private static ChartPackage Inject(string id, string part)
    {
        var package = ChartPackage.Read(ChartCorpus.ReadAllBytes(id));
        foreach (string name in Family(package, part))
        {
            _ = ChartInjector.Inject(package, name);
        }

        return package;
    }

    // The chart and the parts that belong to it, by the kind of their relationship.
    private static string[] Family(ChartPackage package, string part)
    {
        return package.Relationships(part).Values.Where(relationship => !relationship.IsLink && relationship.Target.EndsWith(".xml", StringComparison.Ordinal) && ChartInjector.IsChartPart(package.Xml(relationship.Target)))
            .OrderBy(static relationship => relationship.Type, StringComparer.Ordinal).Select(static relationship => relationship.Target).Prepend(part).ToArray();
    }

    private static string TypeOf(ChartPackage package, string part, string target)
    {
        return package.Relationships(part).Values.First(relationship => relationship.Target == target).Type.Replace("http://purl.oclc.org/ooxml/officeDocument/", "http://schemas.openxmlformats.org/officeDocument/2006/", StringComparison.Ordinal);
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false));
    }

    // Takes the chart with the most features that no chart before it has, until there are enough.
    private static (string Id, string Part)[] Choose()
    {
        List<(string Id, ChartEntry Chart)> left = [.. ChartCorpus.Read().SelectMany(static file => file.Charts.Select(chart => (file.Id, chart)))];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<(string Id, string Part)> chosen = [];
        while (chosen.Count < SubsetCharts)
        {
            (string Id, ChartEntry Chart) best = left.MaxBy(chart => chart.Chart.Tags.Count(tag => !seen.Contains(tag)));
            _ = left.Remove(best);
            seen.UnionWith(best.Chart.Tags);
            chosen.Add((best.Id, best.Chart.Part));
        }

        return [.. chosen];
    }
}
