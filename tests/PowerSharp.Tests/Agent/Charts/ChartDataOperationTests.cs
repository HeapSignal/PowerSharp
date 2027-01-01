// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-429")]
public sealed class ChartDataOperationTests
{
    [TestMethod]
    public void SetChartData_ReplacesTheSeriesAndTheCategories()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartData", "target": "@", "categories": [ "x", "y", "z" ], "series": [ { "name": "East", "values": [ 7, null, 9 ] } ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Chart chart = ChartOps.ChartOf(deck);
        Assert.AreEqual("East 7,_,9", DataCharts.Values(chart));
        Assert.AreEqual("x,y,z", DataCharts.Labels(chart));
    }

    [TestMethod]
    public void SetChartData_ByNameKeepsTheSeriesOfThatName()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart => chart.Series[1].InvertIfNegative = true));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartData", "target": "@", "matchSeriesBy": "name", "series": [ { "name": "South", "values": [ 30, 40 ] }, { "name": "North", "values": [ 10, 20 ] } ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual("North 10,20 / South 30,40", DataCharts.Values(ChartOps.ChartOf(deck)));
    }

    [TestMethod]
    public void SetChartData_ChangesOneSeries()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartData", "target": "@", "seriesUpdates": [ { "series": "South", "values": [ 8, 9 ] } ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual("North 1,2 / South 8,9", DataCharts.Values(ChartOps.ChartOf(deck)));
    }

    [TestMethod]
    public void SetPointValue_WithAWrongExpectedValue_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setPointValue", "target": "@/series:0/point:0", "value": 9, "expectValue": 5 }""", "PSA3802", "/expectValue");
    }

    [TestMethod]
    public void DeleteSeries_WithAnotherName_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "deleteSeries", "target": "@/series:0", "expectText": "South" }""", "PSA3802", "/expectText");
    }

    [TestMethod]
    public void MoveSeries_OutsideTheSeries_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "moveSeries", "target": "@/series:0", "position": 2 }""", "PSA1604", "/position");
    }

    [TestMethod]
    public void SetChartData_WithSeriesAndUpdates_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "series": [], "seriesUpdates": [] }""", "PSA1602", "/seriesUpdates");
    }

    // The values of a treemap are its sizes, and those of a map its colors.
    [TestMethod]
    [DataRow(ChartVariant.Treemap)]
    [DataRow(ChartVariant.Sunburst)]
    [DataRow(ChartVariant.RegionMap)]
    [Requirement("FR-CHM-429")]
    public void SetPointValue_OfAnExtendedChart_WritesWhatItDraws(ChartVariant type)
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(type));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setPointValue", "target": "@/series:0/point:1", "value": 9, "expectValue": 2 }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        DataSeries series = ChartOps.ChartOf(deck).Series[0];
        Assert.AreEqual(9d, (series.Sizes ?? series.ColorValues)!.GetValue(1, 0).Number);
        Assert.AreEqual(0, series.Values.PointCount);
    }

    [TestMethod]
    [Requirement("FR-CHM-429")]
    public void SetChartData_TakesSizes()
    {
        ChartOps.Same("""{ "op": "setChartData", "target": "@", "seriesUpdates": [ { "series": 0, "sizes": [ 8, 9 ] } ] }""", static chart => chart.Series[0].SetValues([8, 9]), ChartVariant.Treemap);
        _ = ChartOps.Refused("""{ "op": "setChartData", "target": "@", "seriesUpdates": [ { "series": 0, "sizes": [ 8, 9 ] } ] }""", "PSA1602", "/sizes");
    }

    [TestMethod]
    [Requirement("FR-CHM-030")]
    [DataRow("""{ "op": "deleteSeries", "target": "@/series:0" }""")]
    [DataRow("""{ "op": "swapRowsAndColumns", "target": "@" }""")]
    public void StockChart_KeepsThreeOrFourSeries(string operation)
    {
        _ = ChartOps.Refused(operation, "PSA1602", "/target", deckBytes: ChartDeck.Save(DataCharts.New(ChartVariant.HighLowClose).Presentation!));
    }
}
