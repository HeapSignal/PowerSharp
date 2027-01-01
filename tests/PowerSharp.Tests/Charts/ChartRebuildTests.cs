// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts;

/// <summary>FR-CHM-233: a change between classic and extended types makes a part of the other kind around the same data.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-233")]
public sealed class ChartRebuildTests
{
    private static readonly ChartVariant[] s_extended =
    [
        ChartVariant.Waterfall, ChartVariant.Treemap, ChartVariant.Sunburst, ChartVariant.Funnel, ChartVariant.Histogram, ChartVariant.Pareto, ChartVariant.BoxAndWhisker, ChartVariant.RegionMap,
    ];

    [TestMethod]
    public void AnExtendedType_KeepsDataNamesAndTitles()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        _ = chart.SetTitle("Sales");
        _ = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.SetTitle("USD");
        string before = DataCharts.Refs(chart);

        ChartTypeChangeResult result = chart.SetType(ChartVariant.BoxAndWhisker);

        Assert.AreEqual((ChartVariant.ClusteredColumn, ChartVariant.BoxAndWhisker), (result.Previous, result.Current));
        Assert.AreEqual((ChartKind.Extended, ChartKind.Extended), (chart.Kind, chart.Frame.ChartKind));
        Chart saved = DataCharts.Reload(chart);
        Assert.AreEqual((ChartVariant.BoxAndWhisker, ChartKind.Extended, before), (saved.Type, saved.Kind, DataCharts.Refs(saved)));
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(saved));
        Assert.AreEqual("a,b", DataCharts.Labels(saved));
        Assert.AreEqual(("Sales", "USD"), (saved.GetEffectiveTitle(), saved.PlotArea.GetAxis(AxisRole.PrimaryValue)!.Title!.GetEffectiveText()));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(saved, 3, 3), "the workbook");
    }

    [TestMethod]
    public void EveryType_CanBecomeAnExtendedOneAndBack()
    {
        ChartVariant[] classic = [.. ChartTypes.All.Where(static type => ChartPresets.Find(type) is { Kind: not ChartGroupKind.Extended, StockSeries: 0 })];
        Chart chart = DataCharts.Small();
        foreach (ChartVariant type in classic.Zip(Enumerable.Repeat(s_extended, 20).SelectMany(static types => types)).SelectMany(static pair => new[] { pair.Second, pair.First }).Concat(s_extended).Concat(s_extended.Reverse()))
        {
            _ = chart.SetType(type);

            Assert.AreEqual(type, chart.Type);
            Assert.AreEqual("North 1,2 / South 3,4", string.Join(" / ", All(chart).Select(static series => series.Name.PlainText + " " + DataCharts.Text(ChartDataLayout.GetPlotted(series)))), type.ToString());
            Assert.AreEqual(ChartTypes.GetTraits(type).HasAxes, chart.PlotArea.Axes.Count > 0, type.ToString());
        }
    }

    [TestMethod]
    [DataRow(ChartVariant.Treemap)]
    [DataRow(ChartVariant.Waterfall)]
    [DataRow(ChartVariant.RegionMap)]
    public void ATypeWithOneSeries_HidesTheOthersAndShowsThemAgain(ChartVariant type)
    {
        Chart chart = DataCharts.Small();

        _ = chart.SetType(type);
        chart = DataCharts.Reload(chart);
        Assert.AreEqual("False True", string.Join(' ', All(chart).Select(static series => series.IsFiltered)));

        _ = chart.SetType(ChartVariant.Line);
        chart = DataCharts.Reload(chart);
        Assert.AreEqual("False False", string.Join(' ', All(chart).Select(static series => series.IsFiltered)));
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    public void TheFile_HasOnlyThePartOfTheNewKind()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        _ = chart.SetType(ChartVariant.Funnel);

        byte[] extended = ChartDeck.Save(chart.Presentation!);
        Assert.AreEqual((0, 1, 1), Count(extended));
        StringAssert.Contains(Slide(extended), "AlternateContent", StringComparison.Ordinal);
        CollectionAssert.AreEqual(extended, ChartDeck.Save(chart.Presentation!), "a second save");

        Chart reloaded = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(extended))).Chart;
        _ = reloaded.SetType(ChartVariant.ClusteredBar);
        byte[] classic = ChartDeck.Save(reloaded.Presentation!);
        Assert.AreEqual((1, 0, 1), Count(classic));
        Assert.IsFalse(Slide(classic).Contains("AlternateContent", StringComparison.Ordinal), "the block of the extended chart is gone");
        Assert.AreEqual("http://schemas.openxmlformats.org/drawingml/2006/chart", reloaded.Frame.GraphicDataUri);
    }

    [TestMethod]
    public void WhatTheNewKindCannotHold_IsReported()
    {
        Chart chart = DataCharts.Small();
        _ = chart.Series[0].AddTrendline(TrendlineKind.Linear);
        chart.Protection = new ChartProtection(Data: true);

        ChartTypeChangeResult result = chart.SetType(ChartVariant.Histogram);

        CollectionAssert.IsSubsetOf(new[] { new DroppedChartProperty(0, "Trendlines"), new DroppedChartProperty(null, "Protection") }, result.Dropped.ToArray());
    }

    [TestMethod]
    public void AParetoChartWithTexts_HasABarForEachCause()
    {
        Chart chart = DataCharts.Small();

        _ = chart.SetType(ChartVariant.Pareto);

        Assert.AreEqual(HistogramBinMode.ByCategory, ((ParetoSettings)chart.Series[0].Extended!).Binning!.Mode);
    }

    [TestMethod]
    public void ATreemapWithoutCategories_IsRefusedAndTheChartStays()
    {
        Chart chart = DataCharts.Small();
        foreach (DataSeries series in chart.Series)
        {
            series.Categories.SetContent(ChartValueContent.Empty);
        }

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => chart.SetType(ChartVariant.Treemap));
        Assert.AreEqual(ChartVariant.ClusteredColumn, chart.Type);
    }

    // The hidden ones too.
    private static DataSeries[] All(Chart chart)
    {
        return [.. chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList)];
    }

    private static (int Classic, int Extended, int Workbooks) Count(byte[] file)
    {
        using var package = new ZipArchive(new MemoryStream(file));
        string[] names = [.. package.Entries.Select(static entry => entry.FullName)];
        return (names.Count(static name => name.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && char.IsDigit(name["ppt/charts/chart".Length])),
            names.Count(static name => name.StartsWith("ppt/charts/chartEx", StringComparison.Ordinal)),
            names.Count(static name => name.EndsWith(".xlsx", StringComparison.Ordinal)));
    }

    private static string Slide(byte[] file)
    {
        using var package = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(package.GetEntry("ppt/slides/slide1.xml")!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
