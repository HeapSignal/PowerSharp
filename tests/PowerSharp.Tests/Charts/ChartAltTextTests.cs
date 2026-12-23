// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartAltTextTests
{
    [TestMethod]
    [DataRow(ChartVariant.ClusteredColumn, "Clustered column chart")]
    [DataRow(ChartVariant.Line, "Line chart")]
    [DataRow(ChartVariant.Pie, "Pie chart")]
    [DataRow(ChartVariant.StackedArea, "Stacked area chart")]
    public void NamesTypeSubjectExtremesAndTrend(ChartVariant type, string start)
    {
        Assert.AreEqual(
            start + " of North and South: highest 4 (South, b), lowest 1 (North, a); North rises, South rises.",
            Untitled(type).CreateSummary().AltText);
    }

    [TestMethod]
    public void TitleAndCategoryAxisAreNamed()
    {
        Chart chart = DataCharts.Small();
        _ = chart.SetTitle("Sales.");
        _ = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.SetTitle("quarter");
        StringAssert.StartsWith(chart.CreateSummary().AltText, "Sales. Clustered column chart of North and South by quarter: ");
    }

    [TestMethod]
    public void LongTextsAreCutAtAWord()
    {
        string cut = Untitled().CreateSummary(new ChartSummaryOptions { MaxAltTextLength = 33 }).AltText;
        Assert.AreEqual("Clustered column chart of North\u2026", cut);
        Assert.IsLessThanOrEqualTo(33, cut.Length);
    }

    [TestMethod]
    public void TheLanguageOfTheChartSelectsATemplate()
    {
        Chart chart = Untitled();
        chart.EditingLanguage = "de-AT";
        var german = new ChartSummaryTemplate
        {
            Language = "de",
            SubjectWithoutAxis = "{type} f\u00fcr {series}",
            And = " und ",
            Highest = "H\u00f6chstwert {value}",
            Lowest = "Tiefstwert {value}",
            Increasing = "{name} steigt",
            TypeNames = new Dictionary<ChartVariant, string> { [ChartVariant.ClusteredColumn] = "S\u00e4ulendiagramm" },
        };
        ChartSummary summary = chart.CreateSummary(new ChartSummaryOptions { Templates = [german] });
        Assert.AreEqual("S\u00e4ulendiagramm f\u00fcr North und South: H\u00f6chstwert 4, Tiefstwert 1; North steigt, South steigt.", summary.AltText);
        StringAssert.StartsWith(chart.CreateSummary().AltText, "Clustered column chart");
    }

    private static Chart Untitled(ChartVariant type = ChartVariant.ClusteredColumn)
    {
        Chart chart = DataCharts.Small(type);
        chart.RemoveTitle();
        return chart;
    }
}
