// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>Which types can be together (T16.18.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-240")]
[Requirement("FR-CHM-241")]
[Requirement("FR-CHM-242")]
[Requirement("FR-CHM-243")]
[Requirement("FR-CHM-244")]
[Requirement("FR-CHM-246")]
[Requirement("TR-CHM-017")]
public sealed class ChartCombinationRulesTests
{
    [TestMethod]
    [DataRow(ChartVariant.ClusteredColumn3D, ChartVariant.ClusteredColumn3D, AxisGroup.Primary, null)]
    [DataRow(ChartVariant.ClusteredColumn3D, ChartVariant.Line, AxisGroup.Primary, ChartCombinationRule.Mixed2DAnd3D)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Area3D, AxisGroup.Primary, ChartCombinationRule.Mixed2DAnd3D)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Waterfall, AxisGroup.Primary, ChartCombinationRule.ExtendedNotCombinable)]
    [DataRow(ChartVariant.Bubble, ChartVariant.Bubble, AxisGroup.Primary, null)]
    [DataRow(ChartVariant.Bubble, ChartVariant.ScatterWithMarkers, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Contour, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartVariant.Pie, ChartVariant.Pie, AxisGroup.Primary, null)]
    [DataRow(ChartVariant.Pie, ChartVariant.Doughnut, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Pie, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartVariant.Radar, ChartVariant.RadarWithMarkers, AxisGroup.Primary, null)]
    [DataRow(ChartVariant.Radar, ChartVariant.Line, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.HighLowClose, AxisGroup.Secondary, null)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.HighLowClose, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartVariant.Line, ChartVariant.HighLowClose, AxisGroup.Secondary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Line, AxisGroup.Primary, null)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.Line, AxisGroup.Secondary, null)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.StackedColumn, AxisGroup.Secondary, null)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.StackedColumn, AxisGroup.Primary, ChartCombinationRule.TooManyAxisGroups)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.ScatterWithMarkers, AxisGroup.Secondary, null)]
    [DataRow(ChartVariant.ClusteredColumn, ChartVariant.ScatterWithMarkers, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    public void EveryRule_HasBothAnswers(ChartVariant existing, ChartVariant requested, AxisGroup axisGroup, ChartCombinationRule? expected)
    {
        Chart chart = DataCharts.New(existing);
        long version = chart.Presentation!.Version;
        Assert.AreEqual(expected is null, ChartTypes.CanCombine(chart, requested, axisGroup));
        Assert.AreEqual(expected, ChartCombinationRules.Find([.. chart.PlotArea.GroupList], ChartPresets.Find(requested)!.CreateGroup(), axisGroup)?.Rule);
        Assert.AreEqual(version, chart.Presentation.Version);
    }

    [TestMethod]
    public void CanCombine_SaysWhatTheEditDoes()
    {
        ChartVariant[] types =
        [
            ChartVariant.ClusteredColumn, ChartVariant.ClusteredColumn3D, ChartVariant.Line, ChartVariant.Line3D, ChartVariant.Area, ChartVariant.Area3D, ChartVariant.Pie, ChartVariant.Pie3D, ChartVariant.PieOfPie,
            ChartVariant.Doughnut, ChartVariant.Radar, ChartVariant.ScatterWithMarkers, ChartVariant.HighLowClose, ChartVariant.Contour, ChartVariant.Surface3D, ChartVariant.Bubble,
        ];
        foreach (ChartVariant existing in types)
        {
            // Without a sheet: the first series stays, so that the second one meets it.
            Chart chart = DataCharts.New(existing);
            DataSeries moving = chart.Data.AddSeries("Moving", [1, 2]);
            foreach (ChartVariant requested in types)
            {
                foreach (AxisGroup axisGroup in Enum.GetValues<AxisGroup>())
                {
                    bool canCombine = ChartTypes.CanCombine(chart, requested, axisGroup);
                    bool isDone = true;
                    try
                    {
                        moving.SetType(requested, axisGroup);
                        Assert.AreEqual(axisGroup, ChartTypes.GetTraits(requested).HasAxes ? moving.Group.AxisGroup : axisGroup);
                    }
                    catch (ChartCombinationException error)
                    {
                        isDone = false;
                        Assert.AreEqual(requested, error.Requested);
                    }

                    Assert.AreEqual(canCombine, isDone, existing + " with " + requested + " " + axisGroup);
                    moving.SetType(existing);
                }
            }
        }
    }

    [TestMethod]
    public void Refusal_NamesTheRule_AndChangesNothing()
    {
        Chart chart = DataCharts.New();
        long version = chart.Presentation!.Version;
        string references = DataCharts.Refs(chart);

        ChartCombinationException error = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Series[0].SetType(ChartVariant.Pie));

        Assert.AreEqual((ChartCombinationRule.AxesNotCombinable, ChartVariant.Pie, (ChartGroupKind?)ChartGroupKind.Bar), (error.Rule, error.Requested, error.Conflicting));
        Assert.AreEqual((version, references, 1), (chart.Presentation.Version, DataCharts.Refs(chart), chart.PlotArea.Groups.Count));
        Assert.IsFalse(ChartTypes.CanCombine(chart, ChartVariant.Combination));
        Assert.IsFalse(ChartTypes.CanCombine(chart, ChartVariant.VolumeHighLowClose));
    }
}
