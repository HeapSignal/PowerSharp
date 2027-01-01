// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartFormatOperationTests
{
    [TestMethod]
    public void SetSeriesFormat_SetsMarkerAndSmoothingOfALine()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(ChartVariant.Line));

        ApplyResult result = ChartOps.Apply(deck, """{ "op": "setSeriesFormat", "target": "@/series:0", "marker": { "symbol": "diamond", "size": 9 }, "smooth": true, "line": { "width": "2pt" } }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        DataSeries series = ChartOps.ChartOf(deck).Series[0];
        Assert.AreEqual(MarkerSymbol.Diamond, series.Marker!.Symbol);
        Assert.AreEqual(9, series.Marker.Size);
        Assert.IsTrue(series.Smooth);
        Assert.IsNotNull(series.Format.Line);
    }

    [TestMethod]
    public void SetSeriesFormat_RefusesWhatTheKindDoesNotHave()
    {
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "smooth": true }""", "PSA1606", "/smooth");
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "explosion": 10 }""", "PSA1606", "/explosion");
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "marker": { "size": 9 } }""", "PSA1606", "/marker");
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void Explosion_IsAlsoForPiesIn3D()
    {
        ChartOps.Same("""{ "op": "setSeriesFormat", "target": "@/series:0", "explosion": 20 }""", static chart => chart.Series[0].Explosion = 20, ChartVariant.Pie3D);
        ChartOps.Same("""{ "op": "setPointFormat", "target": "@/series:0/point:1", "explosion": 20 }""", static chart => chart.Series[0].GetOrCreatePointFormat(1).Explosion = 20, ChartVariant.Pie3D);
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void Surfaces_HaveNoLabelsAndPoints()
    {
        _ = ChartOps.Refused("""{ "op": "setDataLabels", "target": "@", "show": { "value": true } }""", "PSA1606", "/target", ChartVariant.Surface3D);
        _ = ChartOps.Refused("""{ "op": "setDataLabels", "target": "@/series:0", "show": { "value": true } }""", "PSA1606", "/target", ChartVariant.Contour);
        _ = ChartOps.Refused("""{ "op": "setPointFormat", "target": "@/series:0/point:1", "fill": "#112233" }""", "PSA1606", "/target", ChartVariant.Surface3D);
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetPointFormat_MarksATotal()
    {
        ChartOps.Same("""{ "op": "setPointFormat", "target": "@/series:0/point:1", "isSubtotal": true }""", static chart => chart.Series[0].Points[1].IsSubtotal = true, ChartVariant.Waterfall);
        _ = ChartOps.Refused("""{ "op": "setPointFormat", "target": "@/series:0/point:1", "isSubtotal": true }""", "PSA1606", "/isSubtotal");
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetChartOptions_ChoosesThePointsOfTheSecondPlot()
    {
        ChartOps.Same(
            """{ "op": "setChartOptions", "target": "@", "ofPie": { "customPoints": [ 0 ] } }""",
            static chart =>
            {
                var group = (OfPieChartGroup)chart.PlotArea.Groups[0];
                group.RemoveCustomSplitPoint(1);
                group.AddCustomSplitPoint(0);
                group.SplitType = OfPieSplitType.Custom;
            },
            ChartVariant.PieOfPie,
            static chart => ((OfPieChartGroup)chart.PlotArea.Groups[0]).AddCustomSplitPoint(1));
        _ = ChartOps.Refused("""{ "op": "setChartOptions", "target": "@", "ofPie": { "customPoints": [ 2 ] } }""", "PSA1604", "/ofPie/customPoints", ChartVariant.PieOfPie);
        _ = ChartOps.Refused("""{ "op": "setChartOptions", "target": "@", "ofPie": { "customPoints": [ 0 ], "splitType": "position" } }""", "PSA1602", "/ofPie/splitType", ChartVariant.PieOfPie);
    }

    // The file of an extended chart has no place for these, so they were lost when the deck was saved, or it could not be saved.
    [TestMethod]
    [Requirement("FR-CHM-427")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:value", "reversed": true """, "/reversed")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:value", "logBase": 10 """, "/logBase")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:value", "crosses": "max" """, "/crosses")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:value", "displayUnits": 5 """, "/displayUnits")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:category", "tickLabelSkip": 2 """, "/tickLabelSkip")]
    [DataRow(""" "op": "setAxis", "target": "@/axis:category", "categoryType": "date" """, "/categoryType")]
    [DataRow(""" "op": "setLegend", "target": "@", "visible": true, "position": "topRight" """, "/position")]
    [DataRow(""" "op": "setLegend", "target": "@", "visible": true, "hiddenEntries": [ 0 ] """, "/hiddenEntries")]
    [DataRow(""" "op": "setDataLabels", "target": "@/series:0/point:0", "text": "a" """, "/text")]
    [DataRow(""" "op": "setDataLabels", "target": "@/series:0", "valueFromCellsRange": "Sheet1!$A$2:$A$3" """, "/valueFromCellsRange")]
    [DataRow(""" "op": "setDataLabels", "target": "@/series:0", "show": { "percentage": true } """, "/show/percentage")]
    [DataRow(""" "op": "setChartLayout", "target": "@/plotArea", "layout": { "x": 0.1, "y": 0.1, "width": 0.5, "height": 0.5 } """, "/layout")]
    [DataRow(""" "op": "setChartOptions", "target": "@", "emptyCellsAs": "zero" """, "/emptyCellsAs")]
    public void ExtendedChart_RefusesWhatItsFileCannotHold(string members, string member)
    {
        _ = ChartOps.Refused("{" + members + "}", "PSA1617", member, ChartVariant.Waterfall);
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetChartText_TakesTheRefsOfLabels()
    {
        ChartOps.Same(
            """{ "op": "setChartText", "target": "@/series:0/dataLabels", "fontSize": 9 }""",
            static chart => chart.Series[0].DataLabels!.TextFormat.DefaultRun.Size = PowerSharp.Primitives.Length.FromPoints(9),
            prepare: static chart => chart.Series[0].GetOrCreateDataLabels().ShowValue = true);
        ChartOps.Same(
            """{ "op": "setChartText", "target": "@/series:0/trendline:0", "bold": true }""",
            static chart => chart.Series[0].Trendlines[0].GetOrCreateLabel().TextFormat.DefaultRun.Bold = true,
            prepare: static chart => chart.Series[0].AddTrendline(TrendlineKind.Linear).DisplayEquation = true);
    }
}
