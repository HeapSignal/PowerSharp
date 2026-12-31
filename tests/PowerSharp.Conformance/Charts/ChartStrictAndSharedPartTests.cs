// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Charts;

/// <summary>Strict decks, parts that charts share, and copies of charts (T16.02.07).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class ChartStrictAndSharedPartTests
{
    private const string StrictNamespace = "http://purl.oclc.org/ooxml/drawingml/chart";

    public static IEnumerable<string> Strict()
    {
        return ChartCorpus.Ids("strict");
    }

    public static IEnumerable<string> Shared()
    {
        return ChartCorpus.Ids("shared:");
    }

    public static IEnumerable<string> Files()
    {
        return ChartCorpus.Ids();
    }

    [TestMethod]
    [DynamicData(nameof(Strict))]
    [Requirement("FR-CHM-414")]
    [Requirement("SR-CHM-008")]
    public void AStrictDeck_StaysStrict(string id)
    {
        byte[] input = ChartCorpus.ReadAllBytes(id);
        using Presentation presentation = Load(input);
        ChartShape[] frames = Frames(presentation);
        foreach (ChartShape frame in frames)
        {
            _ = frame.Chart.SetTitle("Edited");
        }

        byte[] saved = ChartScenarios.Save(presentation);

        var package = ChartPackage.Read(saved);
        string[] charts = [.. package.Names.Where(ChartCorpus.IsChart)];
        Assert.IsNotEmpty(charts);
        foreach (string part in charts)
        {
            // Extended charts have one namespace in both classes (FR-CHM-364).
            if (!part.Contains("chartEx", StringComparison.Ordinal))
            {
                Assert.AreEqual(StrictNamespace, package.Xml(part).Name.NamespaceName, part);
            }

            foreach ((string type, _, _) in package.Relationships(part).Values)
            {
                Assert.DoesNotStartWith("http://schemas.openxmlformats.org/officeDocument/", type);
            }
        }

        using Presentation again = Load(saved);
        Assert.IsTrue(Frames(again).All(static frame => frame.Chart.IsReadable && frame.Chart.GetEffectiveTitle() == "Edited"));
        Assert.IsEmpty(StrictChartPercentages.FindRefused(saved));
        // Strict files as PowerPoint wrote them have attributes in Microsoft's extensions that the schemas do not declare, such as c16r3:dispNaAsBlank@val. The edit must add no other finding.
        var validator = new SchemaValidator(PackageSchemaTests.RequireAllSchemas());
        HashSet<SchemaFindingKey> known = [.. validator.Validate(new MemoryStream(StrictChartPercentages.ToSchemaForm(input))).Findings.Select(SchemaFindingKey.Of)];
        SchemaValidationResult result = validator.Validate(new MemoryStream(StrictChartPercentages.ToSchemaForm(saved)));
        Assert.AreEqual(PowerSharp.Packaging.Opc.ConformanceClass.Strict, result.Conformance);
        SchemaFinding[] errors = [.. result.Findings.Where(finding => !known.Contains(SchemaFindingKey.Of(finding)))];
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
    }

    [TestMethod]
    [DynamicData(nameof(Shared))]
    [Requirement("SR-CHM-007")]
    public void SharedParts_StayShared(string id)
    {
        byte[] input = ChartCorpus.ReadAllBytes(id);
        using Presentation presentation = Load(input);
        presentation.Slides[0].Name = "Edited";

        Assert.AreEqual(Sharing(input), Sharing(ChartScenarios.Save(presentation)));
    }

    // The parts of the other charts keep their names and their bytes.
    [TestMethod]
    [DynamicData(nameof(Shared))]
    [Requirement("SR-CHM-007")]
    public void AChangedChart_GetsPartsOfItsOwn(string id)
    {
        byte[] input = ChartCorpus.ReadAllBytes(id);
        var before = ChartPackage.Read(input);
        double?[] cells;
        using (Presentation presentation = Load(input))
        {
            cells = [.. Frames(presentation).Select(static frame => ReadCell(frame.Chart))];
        }

        int count = cells.Length;

        for (int index = 0; index < count; index++)
        {
            using Presentation presentation = Load(input);
            Chart changed = Frames(presentation)[index].Chart;
            _ = changed.SetTitle("Edited");
            if (cells[index] is not null)
            {
                changed.Series[0].SetValues([7, 8]);
            }

            if (changed.UserShapes is { } drawing)
            {
                drawing.Shapes[0].AltText = "Edited";
            }

            byte[] saved = ChartScenarios.Save(presentation);

            var after = ChartPackage.Read(saved);
            Assert.IsEmpty(before.ChartFamily.Concat(before.Names.Where(static name => name.StartsWith("ppt/embeddings/", StringComparison.Ordinal))).Where(name => after.Has(name) && !after[name].AsSpan().SequenceEqual(before[name]) && UsersOf(before, name) > 1), $"{index}: a part of another chart changed.");
            using Presentation again = Load(saved);
            ChartShape[] frames = Frames(again);
            for (int other = 0; other < count; other++)
            {
                Assert.AreEqual(other == index, frames[other].Chart.GetEffectiveTitle() == "Edited", $"{index}: the title of {other}");
                Assert.AreEqual(other == index && cells[other] is not null ? 7d : cells[other], ReadCell(frames[other].Chart), $"{index}: the workbook of {other}");
            }

            // No part of the changed chart is one of another chart, but for the media.
            string[] owners = [.. after.Names.Where(ChartCorpus.IsChart)];
            string own = owners.Single(part => after.Xml(part).Descendants().Any(static element => element.Name.LocalName == "t" && element.Value == "Edited"));
            Assert.IsEmpty(after.Relationships(own).Values.Where(relationship => UsersOf(after, relationship.Target) > 1).Select(static relationship => relationship.Target), $"{index}: parts of {own} that it shares.");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(180_000, CooperativeCancellation = true)]
    [Requirement("FR-CHM-415")]
    public void ACopyInAnotherDeck_HasValidPartsOfItsOwn(string id)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] input = ChartCorpus.ReadAllBytes(id);
        HashSet<string> known = [.. Validate(sets, input).Findings.Select(static finding => finding.Message)];
        using var target = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        SlideLayout layout = target.Masters[0].Layouts.Single(static layout => layout.Name == "Blank");
        List<string> expected = [];
        using (Presentation source = Load(input))
        {
            foreach (Slide slide in source.Slides)
            {
                ChartShape[] frames = [.. slide.Shapes.Descendants().OfType<ChartShape>()];
                Slide copies = target.Slides.Add(layout);
                foreach (ChartShape frame in frames)
                {
                    _ = copies.Shapes.Shapes.InsertCopy(copies.Shapes.Shapes.Count, frame);
                    expected.Add(Describe(frame.Chart));
                }
            }
        }

        byte[] saved = ChartScenarios.Save(target);

        using Presentation again = Load(saved);
        Assert.AreSequenceEqual(expected, [.. Frames(again).Select(static frame => Describe(frame.Chart))]);
        var package = ChartPackage.Read(saved);
        string[] charts = [.. package.Names.Where(ChartCorpus.IsChart)];
        Assert.HasCount(expected.Count, charts);
        foreach (string part in charts)
        {
            Assert.IsEmpty(package.Relationships(part).Values.Where(relationship => !relationship.IsLink && !relationship.Target.StartsWith("ppt/media/", StringComparison.Ordinal) && UsersOf(package, relationship.Target) > 1).Select(static relationship => relationship.Target), part + " shares parts.");
        }

        SchemaFinding[] errors = [.. Validate(sets, saved).Findings.Where(finding => !known.Contains(finding.Message))];
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
    }

    private static SchemaValidationResult Validate(SchemaSets sets, byte[] package)
    {
        return new SchemaValidator(sets).Validate(new MemoryStream(PrintedChartSchema.Convert(package)));
    }

    private static string Describe(Chart chart)
    {
        return chart.Type + " " + string.Join(' ', chart.Series.Select(static series => series.GetEffectiveName() + ":" + string.Join(',', Enumerable.Range(0, series.Values.PointCount).Select(index => series.Values[index].ToString())))) + " " + chart.Data.SourceKind + " " + (chart.UserShapes?.Shapes.Count ?? 0);
    }

    // The first value in the workbook; the parts of LibreOffice have no cells, but numbers in place of the formulas.
    private static double? ReadCell(Chart chart)
    {
        return chart.Series[0].Values.Formula is not { } formula || !formula.Contains('!', StringComparison.Ordinal) ? null : chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number;
    }

    // The parts that more than one chart or slide refers to, with the number of references.
    private static string Sharing(byte[] saved)
    {
        var package = ChartPackage.Read(saved);
        return string.Join('\n', package.Names.Where(static name => name.StartsWith("ppt/charts/", StringComparison.Ordinal) || name.StartsWith("ppt/embeddings/", StringComparison.Ordinal) || name.StartsWith("ppt/drawings/", StringComparison.Ordinal))
            .Where(static name => !name.EndsWith(".rels", StringComparison.Ordinal)).Select(name => name + " " + UsersOf(package, name)));
    }

    private static int UsersOf(ChartPackage package, string target)
    {
        return package.Names.Where(static name => name.EndsWith(".rels", StringComparison.Ordinal) && name.StartsWith("ppt/", StringComparison.Ordinal))
            .Select(static name => name.Replace("_rels/", string.Empty, StringComparison.Ordinal)[..^".rels".Length]).Where(package.Has).Sum(part => package.Relationships(part).Values.Count(relationship => relationship.Target == target));
    }

    private static ChartShape[] Frames(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartShape>())];
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false));
    }
}
