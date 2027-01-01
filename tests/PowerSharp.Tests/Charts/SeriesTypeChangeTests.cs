// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>Types and axes of single series (T16.18.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-234")]
[Requirement("FR-CHM-047")]
[Requirement("FR-CHM-111")]
[Requirement("FR-CHM-032")]
public sealed class SeriesTypeChangeTests
{
    [TestMethod]
    public void LineOnSecondaryAxes_AndBack()
    {
        Chart chart = DataCharts.New();
        DataSeries line = chart.Series[2];

        line.SetType(ChartVariant.Line, AxisGroup.Secondary);

        Assert.AreEqual((ChartVariant.Combination, AxisGroup.Secondary, 4), (chart.Type, line.Group.AxisGroup, chart.PlotArea.Axes.Count));
        ChartAxis category = chart.PlotArea.Axes[2];
        ChartAxis value = chart.PlotArea.Axes[3];
        uint largest = Math.Max(chart.PlotArea.Axes[0].Id, chart.PlotArea.Axes[1].Id);
        Assert.AreEqual((largest + 1, largest + 2), (category.Id, value.Id));
        Assert.AreEqual((AxisKind.Category, AxisPosition.Bottom, true, value.Id), (category.Kind, category.Position, category.IsDeleted, category.CrossAxisId));
        Assert.AreEqual((AxisKind.Value, AxisPosition.Right, false, category.Id, AxisCrosses.Maximum), (value.Kind, value.Position, value.IsDeleted, value.CrossAxisId, value.Crosses));
        Assert.IsNull(value.MajorGridlines);
        Assert.AreEqual((ChartVariant.Combination, AxisGroup.Secondary), (DataCharts.Reload(chart).Type, DataCharts.Reload(chart).Series[2].Group.AxisGroup));

        line.SetAxisGroup(AxisGroup.Primary);
        Assert.AreEqual((ChartVariant.Line, 2, 2), (line.Type, chart.PlotArea.Axes.Count, chart.PlotArea.Groups.Count));

        line.SetType(ChartVariant.ClusteredColumn);
        Assert.AreEqual((ChartVariant.ClusteredColumn, 1), (chart.Type, chart.PlotArea.Groups.Count));
        Assert.AreEqual("Series 1 Series 2 Series 3", string.Join(' ', chart.Series.Select(static series => series.Name.PlainText)));
    }

    [TestMethod]
    public void LastSecondarySeries_TakesTheAxesWithIt()
    {
        Chart chart = DataCharts.New();
        chart.Series[1].SetAxisGroup(AxisGroup.Secondary);
        Assert.HasCount(4, chart.PlotArea.Axes);
        chart.Data.RemoveSeries(chart.Series[1]);
        Assert.AreEqual((2, 1), (chart.PlotArea.Axes.Count, chart.PlotArea.Groups.Count));
    }

    [TestMethod]
    public void LastPrimarySeries_LeavesThePrimaryAxesToTheOthers()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].SetType(ChartVariant.Line, AxisGroup.Secondary);
        uint primary = chart.PlotArea.Axes[0].Id;
        chart.Data.RemoveSeries(chart.Series[0]);
        Assert.AreEqual((2, primary, AxisGroup.Primary, false), (chart.PlotArea.Axes.Count, chart.PlotArea.Axes[0].Id, chart.Series[0].Group.AxisGroup, chart.PlotArea.Axes[0].IsDeleted));
    }

    [TestMethod]
    public void SecondaryAxes_OfBars_AreAtTheirSides()
    {
        Chart chart = DataCharts.New(ChartVariant.ClusteredBar);
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 33;
        chart.Series[0].SetAxisGroup(AxisGroup.Secondary);
        Assert.AreEqual((AxisPosition.Left, AxisPosition.Top), (chart.PlotArea.Axes[2].Position, chart.PlotArea.Axes[3].Position));
        Assert.AreEqual(33, ((BarChartGroup)chart.PlotArea.Groups[1]).GapWidth);
    }

    [TestMethod]
    public void RefusedMoves_ChangeNothing()
    {
        Chart pie = DataCharts.New(ChartVariant.Pie);
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => pie.Series[0].SetAxisGroup(AxisGroup.Secondary));

        // Nothing would be left on the primary axes.
        Chart single = DataCharts.New(ChartVariant.ClusteredColumn, new NewChartData([new("Only", [1, 2])]) { Levels = [["a", "b"]] });
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => single.Series[0].SetAxisGroup(AxisGroup.Secondary));
        _ = Assert.ThrowsExactly<ArgumentException>(() => single.Series[0].SetType(ChartVariant.VolumeHighLowClose));
        Assert.AreEqual((ChartVariant.ClusteredColumn, 2), (single.Type, single.PlotArea.Axes.Count));
    }

    [TestMethod]
    public void SeriesWithoutCompany_ChangesTheWholeChart()
    {
        Chart chart = DataCharts.New(ChartVariant.Pie);
        chart.Series[0].SetType(ChartVariant.ScatterWithSmoothLines);
        Assert.AreEqual((ChartVariant.ScatterWithSmoothLines, 2, ChartDimension.XValues), (chart.Type, chart.PlotArea.Axes.Count, chart.Series[0].Categories.Dimension));
        chart.Series[0].SetType(ChartVariant.Cone3D);
        Assert.AreEqual((ChartVariant.Cone3D, 3), (chart.Type, chart.PlotArea.Axes.Count));
    }

    // A part is of one kind, so a chart with one series cannot cross over either.
    [TestMethod]
    [DataRow(ChartVariant.Treemap, ChartVariant.Line)]
    [DataRow(ChartVariant.Waterfall, ChartVariant.ClusteredColumn)]
    [DataRow(ChartVariant.Pie, ChartVariant.Treemap)]
    [Requirement("FR-CHM-220")]
    public void OnlySeries_CannotChangeBetweenClassicAndExtended(ChartVariant from, ChartVariant to)
    {
        Chart chart = DataCharts.New(from);

        ChartCombinationException exception = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Series[0].SetType(to));

        Assert.AreEqual((ChartCombinationRule.ExtendedNotCombinable, from), (exception.Rule, chart.Type));
    }

    // CT_SurfaceSer and CT_SurfaceChart have neither labels nor points, so the deck is saved without them.
    [TestMethod]
    [DataRow(ChartVariant.Surface3D)]
    [DataRow(ChartVariant.WireframeContour)]
    [Requirement("SR-CHM-031")]
    public void SurfaceWithLabels_CanBeSaved(ChartVariant type)
    {
        Chart chart = DataCharts.New(type);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;

        Chart read = DataCharts.Reload(chart);

        Assert.AreEqual((type, (DataLabelSettings?)null), (read.Type, read.PlotArea.Groups[0].DataLabels));
    }

    // The file of an extended chart has labels only for its series.
    [TestMethod]
    [DataRow(ChartVariant.Waterfall)]
    [DataRow(ChartVariant.Funnel)]
    [Requirement("FR-CHM-219")]
    public void LabelsOfAnExtendedGroup_AreSavedWithItsSeries(ChartVariant type)
    {
        Chart chart = DataCharts.New(type);
        chart.Series[0].RemoveDataLabels();
        DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowCategoryName, labels.NumberFormat) = (true, true, new AxisNumberFormat("0.00", SourceLinked: false));

        DataLabelSettings? read = DataCharts.Reload(chart).Series[0].DataLabels;

        Assert.AreEqual((true, true, "0.00"), (read?.ShowValue, read?.ShowCategoryName, read?.NumberFormat?.FormatCode));
    }

    [TestMethod]
    [Requirement("FR-CHM-232")]
    public void ChangeToASurface_DropsLabelsAndPoints()
    {
        Chart chart = DataCharts.New(ChartVariant.ClusteredColumn);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
        chart.Series[1].GetOrCreatePointFormat(1).Format.Fill = new PowerSharp.Formatting.NoFill();

        ChartTypeChangeResult result = chart.SetType(ChartVariant.Surface3D);

        string dropped = string.Join(' ', result.Dropped.Select(static item => item.SeriesIndex + ":" + item.Property));
        Assert.AreEqual("0:DataLabels 1:PointFormats :DataLabels", dropped);
        Assert.AreEqual(ChartVariant.Surface3D, DataCharts.Reload(chart).Type);
    }

    [TestMethod]
    [Requirement("FR-CHM-234")]
    public void SetType_ToAnotherExtendedLayout_IsRefused()
    {
        Chart chart = DataCharts.New(ChartVariant.Sunburst);

        ChartCombinationException exception = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Series[0].SetType(ChartVariant.Treemap));

        Assert.AreEqual(ChartCombinationRule.ExtendedNotCombinable, exception.Rule);
        Assert.AreEqual(ChartVariant.Sunburst, chart.Type);
    }
}
