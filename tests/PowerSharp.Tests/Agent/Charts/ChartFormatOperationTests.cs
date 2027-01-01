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

    [TestMethod]
    [Requirement("FR-CHM-107")]
    public void SetAxis_SetsTheUnitsOfADateAxis()
    {
        ChartOps.Same(
            """{ "op": "setAxis", "target": "@/axis:category", "categoryType": "date", "baseTimeUnit": "days", "majorUnit": 3, "majorTimeUnit": "months", "minorTimeUnit": "days" }""",
            static chart =>
            {
                ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!;
                axis.SetCategoryKind(AxisKind.Date);
                axis.BaseTimeUnit = TimeUnit.Days;
                (axis.MajorUnit, axis.MajorTimeUnit) = (3, TimeUnit.Months);
                (axis.MinorUnit, axis.MinorTimeUnit) = (1, TimeUnit.Days);
            });
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:category", "categoryType": "date", "majorUnit": "auto", "majorTimeUnit": "months" }""", "PSA3806", "/majorTimeUnit");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:category", "majorTimeUnit": "months" }""", "PSA1606", "/majorTimeUnit");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "minorTimeUnit": "months" }""", "PSA1606", "/minorTimeUnit");
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetAxis_SetsTheLabelsOfTheCategories()
    {
        ChartOps.Same(
            """{ "op": "setAxis", "target": "@/axis:category", "noMultiLevelLabels": true, "labelAlignment": "left", "labelOffset": 250 }""",
            static chart =>
            {
                ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!;
                axis.NoMultiLevelLabels = true;
                axis.LabelAlignment = LabelAlignment.Left;
                axis.LabelOffset = 250;
            });
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:category", "labelOffset": 1001 }""", "PSA3806", "/labelOffset");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "labelAlignment": "left" }""", "PSA1606", "/labelAlignment");
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetAxis_SetsWhereTheValueAxisCrosses()
    {
        ChartOps.Same("""{ "op": "setAxis", "target": "@/axis:value", "crossBetween": "midpointOfCategory" }""", static chart => chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.CrossBetween = CrossBetween.MidpointOfCategory, ChartVariant.Line);
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:category", "crossBetween": "between" }""", "PSA1606", "/crossBetween");
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetAxis_NamesTheDisplayUnitOrNot()
    {
        ChartOps.Same(
            """{ "op": "setAxis", "target": "@/axis:value", "displayUnits": "thousands", "showDisplayUnitsLabel": false }""",
            static chart => chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Thousands, showLabel: false));
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "showDisplayUnitsLabel": true }""", "PSA1606", "/showDisplayUnitsLabel");
    }

    // The part of an extended chart has hidden axes, not deleted ones, so the change was lost with the save.
    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetAxis_HidesAnAxisOfAnExtendedChart()
    {
        ChartOps.Same("""{ "op": "setAxis", "target": "@/axis:value", "visible": false }""", static chart => chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.IsHidden = true, ChartVariant.BoxAndWhisker);
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetChartOptions_SetsDatesLocksAndErrors()
    {
        ChartOps.Same("""{ "op": "setChartOptions", "target": "@", "date1904": true }""", static chart => chart.Date1904 = true);
        ChartOps.Same("""{ "op": "setChartOptions", "target": "@", "notAvailableAsBlank": true }""", static chart => chart.DisplayNotAvailableAsBlank = true);
        ChartOps.Same(
            """{ "op": "setChartOptions", "target": "@", "protection": { "data": true, "formatting": false } }""",
            static chart => chart.Protection = new ChartProtection(Data: true, Selection: true),
            prepare: static chart => chart.Protection = new ChartProtection(Formatting: true, Selection: true));
        ChartOps.Same("""{ "op": "setChartOptions", "target": "@", "protection": { "data": false } }""", static chart => chart.Protection = null, prepare: static chart => chart.Protection = new ChartProtection(Data: true));
        foreach (string member in new[] { "\"date1904\": true", "\"protection\": { \"data\": true }", "\"notAvailableAsBlank\": true" })
        {
            _ = ChartOps.Refused("{ \"op\": \"setChartOptions\", \"target\": \"@\", " + member + " }", "PSA1617", "/" + member.Split('"')[1], ChartVariant.Waterfall);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-427")]
    public void SetChartOptions_SetsTheGapOfAnExtendedChart()
    {
        ChartOps.Same("""{ "op": "setChartOptions", "target": "@", "gapWidth": 80 }""", static chart => chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.CategoryGapWidth = 80, ChartVariant.Waterfall);
    }

    [TestMethod]
    [Requirement("FR-CHM-143")]
    [DataRow(ChartVariant.Waterfall)]
    [DataRow(ChartVariant.Histogram)]
    [DataRow(ChartVariant.Pareto)]
    public void SetDataLabels_PlacesTheLabelsOfExtendedColumns(ChartVariant type)
    {
        foreach ((string name, DataLabelPosition position) in new[] { ("center", DataLabelPosition.Center), ("insideEnd", DataLabelPosition.InsideEnd), ("insideBase", DataLabelPosition.InsideBase), ("outsideEnd", DataLabelPosition.OutsideEnd) })
        {
            using Presentation deck = ChartOps.Load(ChartOps.Package(type));
            ApplyResult result = ChartOps.Apply(deck, "{ \"op\": \"setDataLabels\", \"target\": \"@/series:0\", \"show\": { \"value\": true }, \"position\": \"" + name + "\" }");

            Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
            using Presentation saved = ChartOps.Load(Formats.Pptx.Charts.ChartDeck.Save(deck));
            Assert.AreEqual(position, ChartOps.ChartOf(saved).Series[0].DataLabels!.Position);
        }

        _ = ChartOps.Refused("""{ "op": "setDataLabels", "target": "@/series:0", "position": "left" }""", "PSA1613", "/position", type);
    }

    [TestMethod]
    [Requirement("FR-CHM-143")]
    public void SetDataLabels_HasNoPositionsForATreemap()
    {
        _ = ChartOps.Refused("""{ "op": "setDataLabels", "target": "@/series:0", "position": "center" }""", "PSA1613", "/position", ChartVariant.Treemap);
    }
}
