// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using static PowerSharp.Conformance.Charts.ChartScenarios;

namespace PowerSharp.Conformance.Charts.Workbook;

/// <summary>
/// T16.03.01: edits of chart data from end to end through the public API: change cells or data, recalculate, refresh, save and load again. The caches that must come out are in
/// <c>corpus/charts/workbooks/scenarios/manifest.json</c>, worked out by hand from the rules that <c>corpus/charts/refresh</c> measured, and so are the cells; <see cref="PowerPointEdits"/> compares them with files of PowerPoint for the same edits when those are recorded.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-015")]
[Requirement("FR-CHM-340")]
[Requirement("FR-CHM-341")]
[Requirement("FR-CHM-342")]
public sealed class WorkbookScenarioTests
{
    private static readonly JsonElement s_manifest = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "workbook-scenarios-manifest.json")));

    private static readonly Dictionary<string, (Func<byte[]> Before, Action<Chart> Edit)> s_scenarios = new(StringComparer.Ordinal)
    {
        ["cells-and-formulas"] = (Formulas, CellsAndFormulas),
        ["series-and-categories"] = (static () => Deck(ChartVariant.Line, new NewChartData(["a", "b"], [new("North", [1, 2]), new("South", [3, 4])])), SeriesAndCategories),
        ["hidden-rows"] = (HiddenRow, static chart => Cell(chart.Data.GetWorkbook(), "B4").SetValue(30d)),
        ["blanks-and-errors"] = (static () => Deck(ChartVariant.ClusteredColumn, new NewChartData(["a", "b", "c", "d", "e"], [new("S", [1, 2, 3, 4, 5])])), BlanksAndErrors),
        ["multi-level-categories"] = (static () => Deck(ChartVariant.ClusteredColumn, new NewChartData([new("S", [1, 2, 3])]) { Levels = [["H1", "H2", "H1"], ["2024", null, "2025"]] }), MultiLevelCategories),
        ["waterfall-cells"] = (static () => Deck(ChartVariant.Waterfall, new NewChartData(["start", "more", "less"], [new("Flow", [10, 5, -3])])), WaterfallCells),
        ["treemap-sizes"] = (static () => Deck(ChartVariant.Treemap, new NewChartData([new("Area", [1, 2, 3])]) { Levels = [["Apple", "Pear", "Almond"], ["Fruit", null, "Nuts"]] }), TreemapSizes),
        ["dates-1900"] = (static () => DateDeck(isDate1904: false), Dates),
        ["dates-1904"] = (static () => DateDeck(isDate1904: true), Dates),
        ["unsupported-function"] = (UnsupportedFormula, UnsupportedFunction),
    };

    internal static IEnumerable<string> ScenarioNames => s_scenarios.Keys.Order(StringComparer.Ordinal);

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Scenarios => s_manifest.GetProperty("scenarios").EnumerateArray().Select(static scenario => new object[] { scenario.GetProperty("name").GetString()! });

    [TestMethod]
    public void TheManifestAndTheSuite_HaveTheSameScenarios()
    {
        CollectionAssert.AreEquivalent(s_scenarios.Keys.ToArray(), Scenarios.Select(static scenario => (string)scenario[0]).ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public void EditRecalculateRefreshAndSave(string name)
    {
        JsonElement scenario = s_manifest.GetProperty("scenarios").EnumerateArray().Single(scenario => scenario.GetProperty("name").GetString() == name);
        byte[] before = s_scenarios[name].Before();
        PowerPointEdits.WriteBefore("chart-workbooks", name, before);

        byte[] saved = Edit(name, before);

        string[] expected = [.. scenario.GetProperty("caches").EnumerateArray().Select(static line => line.GetString()!)];
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', Caches(ReadChart(saved))));
        Snapshot.Match(ReadChart(saved).ToString(), name + ".chart", ".xml");
        Snapshot.Match(ReadSheet(saved).ToString(), name + ".sheet", ".xml");

        // What was saved needs no refresh: the cells of the file give the same caches.
        using var loaded = Presentation.Load(new MemoryStream(saved));
        Assert.AreEqual(string.Join('\n', scenario.GetProperty("cells").EnumerateArray().Select(static line => line.GetString())), string.Join('\n', Cells(loaded)));
        _ = ChartOf(loaded).Data.Refresh();
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', Caches(ReadChart(Save(loaded)))));
    }

    // Without a call of Refresh a save does the same.
    [TestMethod]
    public void ASave_RefreshesStaleCaches()
    {
        using var presentation = Presentation.Load(new MemoryStream(Formulas()));
        CellsAndFormulas(ChartOf(presentation));
        Assert.IsTrue(ChartOf(presentation).Series[0].Values.IsCacheStale);

        string[] caches = [.. Caches(ReadChart(Save(presentation)))];

        CollectionAssert.AreEqual(s_manifest.GetProperty("scenarios")[0].GetProperty("caches").EnumerateArray().Select(static line => line.GetString()).ToArray(), caches);
    }

    /// <summary>Makes the deck of a scenario, edits it, refreshes and saves it.</summary>
    internal static byte[] SaveScenario(string name)
    {
        return Edit(name, s_scenarios[name].Before());
    }

    /// <summary>The same edits, made by a person in PowerPoint, as far as their files are recorded.</summary>
    [TestMethod]
    public void TheEditsOfPowerPoint_GiveTheSameCaches()
    {
        PowerPointEdits.AssertRecorded(s_manifest, isWholeChart: false, Edit, TestContext);
    }

    private static byte[] Edit(string name, byte[] before)
    {
        using var presentation = Presentation.Load(new MemoryStream(before));
        Chart chart = ChartOf(presentation);
        s_scenarios[name].Edit(chart);

        _ = chart.Data.GetWorkbook().Recalculate(new RecalculationOptions { Full = true });
        _ = chart.Data.Refresh();

        Assert.IsFalse(chart.Series.Any(static series => series.Values.IsCacheStale || series.Categories.IsCacheStale));
        return Save(presentation);
    }

    private static byte[] Deck(ChartVariant type, NewChartData data)
    {
        using Presentation presentation = New(type, data);
        return Save(presentation);
    }

    private static byte[] Formulas()
    {
        using Presentation presentation = New(ChartVariant.ClusteredColumn, new NewChartData(["a", "b", "c"], [new("Price", [1, 2, 3]), new("Double", [0, 0, 0])]));
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Cell(workbook, "C2").SetFormula("=B2*2");
        Cell(workbook, "C3").SetFormula("=C2+B3");
        Cell(workbook, "C4").SetFormula("=SUM(B2:B4)");
        _ = workbook.Recalculate();
        return Save(presentation);
    }

    private static void CellsAndFormulas(Chart chart)
    {
        Cell(chart.Data.GetWorkbook(), "B2").SetValue(10.5);
        Cell(chart.Data.GetWorkbook(), "A4").SetValue("last");
    }

    private static void SeriesAndCategories(Chart chart)
    {
        chart.Series[0].SetName("Up");
        chart.Series[0].SetValues([5, null, 7]);
        chart.Series[1].SetValues([3, 4, null]);
        chart.Data.Categories.Set(["x", "y", "z"]);
        _ = chart.Data.AddSeries("New", [0.1, 0.2, 0.3]);
        chart.Data.Categories.RemoveAt(0);
    }

    private static byte[] HiddenRow()
    {
        return EditSheet(Deck(ChartVariant.ClusteredBar, new NewChartData(["a", "b", "c", "d"], [new("S", [1, 2, 3, 4])])), static sheet => Row(sheet, 3).SetAttributeValue("hidden", "1"));
    }

    private static void BlanksAndErrors(Chart chart)
    {
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        Cell(workbook, "B2").SetValue((string?)null);
        Cell(workbook, "B3").SetFormula("=NA()");
        Cell(workbook, "B4").SetFormula("=1/0");
        Cell(workbook, "B5").SetValue("text");
        Cell(workbook, "B6").SetValue(true);
        Cell(workbook, "A3").SetValue((string?)null);
    }

    private static void MultiLevelCategories(Chart chart)
    {
        Cell(chart.Data.GetWorkbook(), "A4").SetValue("later");
        Cell(chart.Data.GetWorkbook(), "B3").SetValue("rest");
    }

    private static void WaterfallCells(Chart chart)
    {
        Cell(chart.Data.GetWorkbook(), "B3").SetFormula("=B2/4");
        Cell(chart.Data.GetWorkbook(), "A4").SetValue("end");
    }

    private static void TreemapSizes(Chart chart)
    {
        chart.Series[0].SetSizes([4, 5, 6]);
        Cell(chart.Data.GetWorkbook(), "C4").SetValue(7.25);
    }

    private static byte[] DateDeck(bool isDate1904)
    {
        using Presentation presentation = New(ChartVariant.Line, new NewChartData(["a", "b"], [new("S", [1, 2])]));
        ChartOf(presentation).Date1904 = isDate1904;
        return Save(presentation);
    }

    private static void Dates(Chart chart)
    {
        chart.Data.Categories.SetDates([new DateOnly(2024, 1, 31), new DateOnly(2024, 2, 29)], "yyyy-mm-dd");
        Cell(chart.Data.GetWorkbook(), "A2").SetValue(new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Unspecified));
    }

    private static byte[] UnsupportedFormula()
    {
        return EditSheet(Deck(ChartVariant.ClusteredColumn, new NewChartData(["a", "b"], [new("S", [1, 2])])), static sheet =>
        {
            XElement cell = Row(sheet, 3).Elements().Single(static cell => (string?)cell.Attribute("r") == "B3");
            cell.AddFirst(new XElement(cell.Name.Namespace + "f", "CUBEVALUE(\"a\",\"b\")"));
        });
    }

    private static void UnsupportedFunction(Chart chart)
    {
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        Cell(workbook, "B2").SetValue(8d);
        Assert.AreEqual("CUBEVALUE", string.Join(' ', workbook.Recalculate(new RecalculationOptions { Full = true }).UnsupportedFunctions));
    }
}
