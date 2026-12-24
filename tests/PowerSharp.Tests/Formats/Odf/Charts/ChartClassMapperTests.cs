// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Charts;

/// <summary>One case for each row of table 5.9 of spec 23, and what the table leaves open.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartClassMapperTests
{
    [TestMethod]
    [DataRow("bar", "", ChartVariant.ClusteredColumn)]
    [DataRow("bar", "chart:vertical=\"true\"", ChartVariant.ClusteredBar)]
    [DataRow("bar", "chart:stacked=\"true\"", ChartVariant.StackedColumn)]
    [DataRow("bar", "chart:vertical=\"true\" chart:stacked=\"true\"", ChartVariant.StackedBar)]
    [DataRow("bar", "chart:percentage=\"true\"", ChartVariant.PercentStackedColumn)]
    [DataRow("bar", "chart:vertical=\"true\" chart:stacked=\"true\" chart:percentage=\"true\"", ChartVariant.PercentStackedBar)]
    [DataRow("bar", "chart:three-dimensional=\"true\"", ChartVariant.ClusteredColumn3D)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:stacked=\"true\"", ChartVariant.StackedColumn3D)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:deep=\"true\"", ChartVariant.Column3D)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:vertical=\"true\"", ChartVariant.ClusteredBar3D)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:solid-type=\"cylinder\"", ChartVariant.ClusteredCylinder)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:solid-type=\"cone\" chart:stacked=\"true\"", ChartVariant.StackedCone)]
    [DataRow("bar", "chart:three-dimensional=\"true\" chart:solid-type=\"pyramid\" chart:deep=\"true\"", ChartVariant.Pyramid3D)]
    [DataRow("line", "chart:symbol-type=\"none\"", ChartVariant.Line)]
    [DataRow("line", "chart:symbol-type=\"automatic\"", ChartVariant.LineWithMarkers)]
    [DataRow("line", "chart:symbol-type=\"none\" chart:stacked=\"true\"", ChartVariant.StackedLine)]
    [DataRow("line", "chart:symbol-type=\"automatic\" chart:percentage=\"true\"", ChartVariant.PercentStackedLineWithMarkers)]
    [DataRow("line", "chart:three-dimensional=\"true\"", ChartVariant.Line3D)]
    [DataRow("area", "", ChartVariant.Area)]
    [DataRow("area", "chart:stacked=\"true\"", ChartVariant.StackedArea)]
    [DataRow("area", "chart:percentage=\"true\"", ChartVariant.PercentStackedArea)]
    [DataRow("area", "chart:three-dimensional=\"true\"", ChartVariant.Area3D)]
    [DataRow("circle", "", ChartVariant.Pie)]
    [DataRow("circle", "chart:three-dimensional=\"true\"", ChartVariant.Pie3D)]
    [DataRow("ring", "", ChartVariant.Doughnut)]
    [DataRow("radar", "chart:symbol-type=\"automatic\"", ChartVariant.RadarWithMarkers)]
    [DataRow("filled-radar", "", ChartVariant.FilledRadar)]
    [DataRow("surface", "chart:three-dimensional=\"true\"", ChartVariant.Surface3D)]
    [Requirement("FR-ODP-271")]
    public void Chart_OfAClass_HasTheType(string chartClass, string plot, ChartVariant expected)
    {
        using var run = OdfChartRun.Plot(chartClass, plot);

        Assert.AreEqual(expected, run.Chart.Type);
        CollectionAssert.AreEqual((double?[])[1, 2, 3], OdfChartRun.Numbers(run.Chart.Series[0].Values));
    }

    [TestMethod]
    [DataRow("chart:lines=\"false\" chart:symbol-type=\"automatic\"", ChartVariant.ScatterWithMarkers)]
    [DataRow("chart:lines=\"true\" chart:symbol-type=\"automatic\"", ChartVariant.ScatterWithStraightLinesAndMarkers)]
    [DataRow("chart:lines=\"true\" chart:symbol-type=\"none\"", ChartVariant.ScatterWithStraightLines)]
    [DataRow("chart:lines=\"true\" chart:symbol-type=\"automatic\" chart:interpolation=\"cubic-spline\"", ChartVariant.ScatterWithSmoothLinesAndMarkers)]
    [DataRow("chart:lines=\"true\" chart:symbol-type=\"none\" chart:interpolation=\"b-spline\"", ChartVariant.ScatterWithSmoothLines)]
    [Requirement("FR-ODP-271")]
    [Requirement("FR-ODP-272")]
    public void Scatter_WithADomain_HasHorizontalValues(string plot, ChartVariant expected)
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:scatter\"",
            "<chart:plot-area chart:style-name=\"plot\"><chart:axis chart:dimension=\"x\" chart:name=\"primary-x\"/><chart:axis chart:dimension=\"y\" chart:name=\"primary-y\"/>"
            + "<chart:series chart:values-cell-range-address=\"local-table.$C$2:.$C$4\" chart:label-cell-address=\"local-table.$C$1\"><chart:domain table:cell-range-address=\"local-table.$B$2:.$B$4\"/></chart:series></chart:plot-area>" + OdfChartRun.Table(2),
            OdfChartRun.Style("plot", plot));

        DataSeries series = run.Chart.Series[0];
        Assert.AreEqual(expected, run.Chart.Type);
        CollectionAssert.AreEqual((double?[])[1, 2, 3], OdfChartRun.Numbers(series.XValues));
        CollectionAssert.AreEqual((double?[])[11, 12, 13], OdfChartRun.Numbers(series.YValues));
    }

    [TestMethod]
    [Requirement("FR-ODP-271")]
    [Requirement("FR-ODP-272")]
    public void Bubble_WithTwoDomains_HasPlacesAndSizes()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:bubble\"",
            "<chart:plot-area><chart:series chart:values-cell-range-address=\"local-table.$D$2:.$D$4\" chart:label-cell-address=\"local-table.$D$1\">"
            + "<chart:domain table:cell-range-address=\"local-table.$C$2:.$C$4\"/><chart:domain table:cell-range-address=\"local-table.$B$2:.$B$4\"/></chart:series></chart:plot-area>" + OdfChartRun.Table(3));

        DataSeries series = run.Chart.Series[0];
        Assert.AreEqual(ChartVariant.Bubble, run.Chart.Type);
        CollectionAssert.AreEqual((double?[])[1, 2, 3], OdfChartRun.Numbers(series.XValues));
        CollectionAssert.AreEqual((double?[])[11, 12, 13], OdfChartRun.Numbers(series.YValues));
        CollectionAssert.AreEqual((double?[])[21, 22, 23], OdfChartRun.Numbers(series.BubbleSizes!));
    }

    [TestMethod]
    [DataRow(3, false, ChartVariant.HighLowClose, "S2,S1,S3")]
    [DataRow(4, false, ChartVariant.OpenHighLowClose, "S1,S3,S2,S4")]
    [DataRow(4, true, ChartVariant.VolumeHighLowClose, "S1,S3,S2,S4")]
    [DataRow(5, true, ChartVariant.VolumeOpenHighLowClose, "S1,S2,S4,S3,S5")]
    [Requirement("FR-ODP-271")]
    public void Stock_HasOneTypeForEachNumberOfSeries(int count, bool hasVolume, ChartVariant expected, string names)
    {
        string[] series = [.. Enumerable.Range(0, count).Select(index => index == 0 && hasVolume ? "chart:class=\"chart:bar\"|" : "|")];

        using var run = OdfChartRun.Plot("stock", "chart:japanese-candle-stick=\"true\"", series);

        Assert.AreEqual(expected, run.Chart.Type);

        // ODF has the low before the high.
        Assert.AreEqual(names, string.Join(',', run.Chart.Series.Select(static item => item.GetEffectiveName())));
    }

    [TestMethod]
    [Requirement("FR-ODP-271")]
    public void Pie_WithAnOffsetOfAllSlices_IsExploded()
    {
        using var run = OdfChartRun.Plot("circle", "chart:pie-offset=\"10\"", ["chart:style-name=\"s\"|"], styles: OdfChartRun.Style("s", "chart:pie-offset=\"10\""));

        Assert.AreEqual(ChartVariant.ExplodedPie, run.Chart.Type);
        Assert.AreEqual(10, run.Chart.Series[0].Explosion);
    }

    [TestMethod]
    [Requirement("FR-ODP-271")]
    public void Gantt_IsAStackedBarAndReported()
    {
        using var run = OdfChartRun.Plot("gantt");

        Assert.AreEqual(ChartVariant.StackedBar, run.Chart.Type);
        Assert.IsGreaterThan(0, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [DataRow("chart:class=\"chart:unheard-of\"")]
    [DataRow("chart:class=\"other:bar\"")]
    [Requirement("FR-ODP-279")]
    public void UnknownClass_IsTheReplacementPictureAndReported(string attributes)
    {
        using var run = OdfChartRun.Open(attributes, "<chart:plot-area><chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$4\"/></chart:plot-area>" + OdfChartRun.Table(1));

        Assert.IsInstanceOfType<PictureShape>(run.Shape);
        Assert.AreEqual(1, run.Read.Count("PS2318"));
    }

    [TestMethod]
    [Requirement("FR-ODP-279")]
    public void StockWithTwoPrices_IsTheReplacementPicture()
    {
        using var run = OdfChartRun.Plot("stock");

        Assert.IsInstanceOfType<PictureShape>(run.Shape);
        Assert.AreEqual(1, run.Read.Count("PS2318"));
    }
}
