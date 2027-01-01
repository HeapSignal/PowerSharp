// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-431")]
public sealed class ChartTypeOperationTests
{
    [TestMethod]
    public void SetChartType_ChangesTheType()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartType", "target": "@", "type": "line" }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual(ChartVariant.Line, ChartOps.ChartOf(deck).Type);
    }

    [TestMethod]
    public void SetChartType_WithAWrongName_OffersCloseNames()
    {
        OpError error = ChartOps.Refused("""{ "op": "setChartType", "target": "@", "type": "clusterdColumn" }""", "PSA1601", "/type");

        StringAssert.Contains(error.Hint, "clusteredColumn", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void SetSeriesType_ToAKindThatDoesNotCombine_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setSeriesType", "target": "@/series:0", "type": "pie" }""", "PSA1603", "/type");
    }

    [TestMethod]
    [Requirement("FR-CHM-233")]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Waterfall, "waterfall")]
    [DataRow(ChartVariant.Line, ChartVariant.Pareto, "pareto")]
    [DataRow(ChartVariant.Waterfall, ChartVariant.ClusteredBar, "clusteredBar")]
    [DataRow(ChartVariant.Treemap, ChartVariant.Funnel, "funnel")]
    public void SetChartType_GoesBetweenTheKindsOfCharts(ChartVariant from, ChartVariant to, string name)
    {
        ChartOps.Same("{ \"op\": \"setChartType\", \"target\": \"@\", \"type\": \"" + name + "\" }", chart => _ = chart.SetType(to), from);
    }

    [TestMethod]
    [Requirement("FR-CHM-233")]
    public void SetChartType_TellsWhatTheChartLost()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart => _ = chart.Series[1].AddTrendline(TrendlineKind.Linear)));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setChartType", "target": "@", "type": "boxAndWhisker" }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        StringAssert.Contains(result.Operations[0].Diagnostics.Single(static warning => warning.Code == "PSA1606").Message, "Trendlines of series 1", System.StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-CHM-233")]
    public void SetChartType_ToATreemapWithoutCategories_IsRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setChartType", "target": "@", "type": "treemap" }""", "PSA1602", "/type", prepare: static chart =>
        {
            foreach (DataSeries series in chart.Series)
            {
                series.Categories.SetContent(ChartValueContent.Empty);
            }
        });
    }
}
