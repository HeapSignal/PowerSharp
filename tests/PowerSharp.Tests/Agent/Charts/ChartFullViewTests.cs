// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-426")]
public sealed class ChartFullViewTests
{
    [TestMethod]
    public void Full_AddsTrendlinesAndTheWorkbook()
    {
        JsonElement view = ChartViewJson.Of(ChartViewJson.Sample(), DetailLevel.Full);

        Assert.AreEqual(1, view.GetProperty("trendlines").GetArrayLength());
        Assert.AreEqual(0, view.GetProperty("workbook").GetProperty("formulaCount").GetInt32());
    }

    [TestMethod]
    public void Full_ShowsWhatTheOperationsOfTheChartChange()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[0]);
        string slide = ElementRef.Of(presentation.Slides[0]).ToString();
        var engine = new OperationEngine(OperationRegistry.Core);
        ApplyResult added = engine.ApplyJson(presentation, """{"ops":[{"op":"addChart","as":"c","slide":"SLIDE","bounds":{"x":0,"y":0,"width":"5in","height":"3in"},"type":"clusteredColumn","data":{"categories":["a","b"],"series":[{"name":"s","values":[1,2]}]}}]}""".Replace("SLIDE", slide, StringComparison.Ordinal));
        Assert.IsEmpty(added.Errors, string.Join("; ", added.Errors));
        string chart = added.Operations[0].Created[0] + "/chart";
        ApplyResult changed = engine.ApplyJson(
            presentation,
            """{"ops":[{"op":"setChartOptions","target":"CHART","gapWidth":60,"overlap":-10,"emptyCellsAs":"zero"},{"op":"setDataTable","target":"CHART","visible":true,"legendKeys":true},{"op":"setAxis","target":"CHART/axis:value","majorTickMark":"cross","fontSize":7},{"op":"setChartTitle","target":"CHART","text":"T","fontSize":33},{"op":"setLegend","target":"CHART","visible":true,"fontSize":9,"hiddenEntries":[0]}]}""".Replace("CHART", chart, StringComparison.Ordinal));
        Assert.IsEmpty(changed.Errors, string.Join("; ", changed.Errors));

        JsonElement view = ChartViewJson.Of(presentation.Slides[0].Shapes.Descendants().OfType<ChartShape>().Single().Chart, DetailLevel.Full);
        JsonElement options = view.GetProperty("options");

        Assert.AreEqual(60, options.GetProperty("groups")[0].GetProperty("gapWidth").GetInt32());
        Assert.AreEqual(-10, options.GetProperty("groups")[0].GetProperty("overlap").GetInt32());
        Assert.AreEqual("zero", options.GetProperty("emptyCellsAs").GetString());
        Assert.AreEqual("cross", view.GetProperty("axes").EnumerateArray().Single(static axis => axis.GetProperty("role").GetString() == "value").GetProperty("majorTickMark").GetString());
        Assert.AreEqual(7, view.GetProperty("axes").EnumerateArray().Single(static axis => axis.GetProperty("role").GetString() == "value").GetProperty("font").GetProperty("size").GetDouble());
        Assert.AreEqual(33, options.GetProperty("titleFont").GetProperty("size").GetDouble());
        Assert.AreEqual(9, options.GetProperty("legendFont").GetProperty("size").GetDouble());
        Assert.AreEqual(0, options.GetProperty("hiddenEntries")[0].GetInt32());
        Assert.IsTrue(options.GetProperty("dataTable").GetProperty("legendKeys").GetBoolean());
    }

    [TestMethod]
    public void Full_ShowsDatesLocksAndTheUnitsOfADateAxis()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        ApplyResult result = ChartOps.Apply(
            deck,
            """{ "op": "setChartOptions", "target": "@", "date1904": true, "notAvailableAsBlank": true, "protection": { "data": true } }, { "op": "setAxis", "target": "@/axis:category", "categoryType": "date", "majorUnit": 2, "majorTimeUnit": "months", "labelOffset": 50 }, { "op": "setAxis", "target": "@/axis:value", "crossBetween": "midpointOfCategory", "displayUnits": "thousands", "showDisplayUnitsLabel": false }""");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));

        JsonElement view = ChartViewJson.Of(ChartOps.ChartOf(deck), DetailLevel.Full);

        JsonElement options = view.GetProperty("options");
        Assert.IsTrue(options.GetProperty("date1904").GetBoolean());
        Assert.IsTrue(options.GetProperty("notAvailableAsBlank").GetBoolean());
        Assert.AreEqual("{\"data\":true}", options.GetProperty("protection").GetRawText());
        JsonElement dates = Axis("category");
        Assert.AreEqual(("months", 50), (dates.GetProperty("majorTimeUnit").GetString(), dates.GetProperty("labelOffset").GetInt32()));
        JsonElement values = Axis("value");
        Assert.AreEqual(("midpointOfCategory", false), (values.GetProperty("crossBetween").GetString(), values.GetProperty("showDisplayUnitsLabel").GetBoolean()));

        JsonElement Axis(string role)
        {
            return view.GetProperty("axes").EnumerateArray().Single(axis => axis.GetProperty("role").GetString() == role);
        }
    }

    [TestMethod]
    public void Full_ShowsTheShapeOfColumnsAndLeaderLines()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(ChartVariant.ClusteredColumn3D));
        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setSeriesFormat", "target": "@/series:1", "shape": "cone" }""");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        JsonElement[] series = [.. ChartViewJson.Of(ChartOps.ChartOf(deck), DetailLevel.Full).GetProperty("series").EnumerateArray()];
        Assert.AreEqual("False cone", series[0].TryGetProperty("shape", out _) + " " + series[1].GetProperty("shape").GetString());

        using Presentation pie = ChartOps.Load(ChartOps.Package(ChartVariant.Pie));
        ApplyResult labels = ChartOps.Apply(pie, """{ "op": "setDataLabels", "target": "@/series:0", "show": { "value": true }, "leaderLines": true }""");
        Assert.AreEqual(ApplyStatus.Applied, labels.Status, ChartOps.Errors(labels));
        StringAssert.Contains(ChartViewJson.Of(ChartOps.ChartOf(pie), DetailLevel.Full).GetProperty("dataLabels").GetRawText(), "\"leaderLines\":true", StringComparison.Ordinal);
    }
}
