// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T25.15.01, spec 17 section 6.10.5: the lines, marks and titles of the axes of 3D charts as PowerPoint draws them.</summary>
[TestClass]
public sealed class SpaceAxisLayoutTests
{
    // Values from -10 to 10, and three series in rows.
    private static Chart AddChart(ChartTestDeck deck, bool isHorizontal = false)
    {
        Chart chart = deck.AddChart();
        var group = new BarChartGroup(is3D: true) { Grouping = isHorizontal ? BarGrouping.Clustered : BarGrouping.Standard, Direction = isHorizontal ? BarDirection.Bar : BarDirection.Column };
        _ = ChartTestDeck.AddGroup(chart, group, isHorizontal ? [1, 2] : [1, 2, 3]);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, isHorizontal ? AxisPosition.Left : AxisPosition.Bottom);
        ChartAxis values = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, isHorizontal ? AxisPosition.Bottom : AxisPosition.Left);
        values.Scaling = new AxisScaling(Minimum: -10, Maximum: 10);
        if (!isHorizontal)
        {
            _ = ChartTestDeck.AddAxis(chart, 3, AxisKind.Series, 1, AxisPosition.Bottom);
        }

        for (byte i = 1; i <= 3; i++)
        {
            _ = FamilyTestChart.AddSeries(group, i, null, 4, -7);
        }

        (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.RightAngleAxes, chart.View3D.Perspective) = (15, 20, false, 30);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.Format.Line = FamilyTestChart.Line((byte)axis.Id);
        }

        return chart;
    }

    // The scene fills the pixels, and what is reported of the layout stays exact.
    [TestMethod]
    public void LayOut_ForAnImage_FitsTheSceneIntoWholePixels()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
        ChartFrameLayout exact = deck.LayOut(chart, input);

        ChartFrameLayout image = deck.LayOut(chart, input, toPixels: static area => new ChartRect(area.X - 3, area.Y - 2, area.Width + 7, area.Height + 5));

        Assert.AreEqual(exact.PlotInner, exact.SceneArea);
        Assert.AreEqual(exact.PlotInner, image.PlotInner);
        Assert.AreEqual(exact.PlotInner.Width + 7, image.SceneArea.Width, 1e-9);
        Assert.AreEqual(exact.Axes!.PrimaryValue!.Scale, image.Axes!.PrimaryValue!.Scale);
        Assert.IsGreaterThan(GetWidth(exact), GetWidth(image));

        static double GetWidth(ChartFrameLayout layout)
        {
            SceneBox box = layout.Space!.Box;
            ChartPlace[] corners = [.. new SceneCell(0, box.Width, 0, box.Height, 0, box.Depth).GetCorners().Select(layout.Space.Projection.Project)];
            return corners.Max(static place => place.X) - corners.Min(static place => place.X);
        }
    }

    // Views 13 and 14 of charts-view3d: the axis of the series is a point, over which the letters of the first name are.
    [TestMethod]
    public void LayOut_FrontWithoutPerspective_StacksTheLettersOfAName()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.Perspective) = (0, 0, 0);
        DataSeries first = chart.PlotArea.Groups[0].Series[0];
        first.Name.SetLiteral("Ab 1");

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartPlacedText name = layout.AxisLabels.Single(static label => label.Tick?.Role == AxisRole.Series);
        Assert.AreEqual("A\nb\n \n1", name.Text.Input.Text);
        double line = name.Bounds.Height / 4;

        // The room is that of the letters and 1.827 em, of which 6 points reach over the outer area.
        Assert.AreEqual((4 * line) + 18.27 - 6, layout.PlotOuter.Bottom - layout.PlotInner.Bottom, 0.01);
        Assert.AreEqual(layout.Space!.Projection.Project(new ScenePoint(layout.Space.Box.Width, 0, 0)).X, name.Bounds.X + (name.Bounds.Width / 2), 0.01);
    }

    [TestMethod]
    public void LayOut_MinorMarksOfTheSeries_AreBetweenTheMajorOnes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        chart.PlotArea.Axes[2].MinorTickMark = TickMark.None;
        int without = CountLines(deck, chart);

        chart.PlotArea.Axes[2].MinorTickMark = TickMark.Outside;

        Assert.AreEqual(without + 3, CountLines(deck, chart));
    }

    // The outline of the floor is there also when the categories cross above it, and so is the line of the least value of horizontal bars.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LayOut_CrossingAboveTheLeastValue_DrawsALineThere(bool isHorizontal)
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck, isHorizontal);
        chart.PlotArea.Axes[0].Crosses = AxisCrosses.Minimum;
        int atTheLeast = CountLines(deck, chart);

        chart.PlotArea.Axes[0].Crosses = AxisCrosses.AutoZero;

        Assert.AreEqual(atTheLeast + 1, CountLines(deck, chart));
    }

    [TestMethod]
    public void LayOut_TitleOfTheCategories_IsBeyondTheFloor()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        _ = chart.PlotArea.Axes[0].SetTitle("Year");

        ChartFrameLayout layout = deck.LayOut(chart);

        Assert.IsGreaterThan(layout.Space!.Projection.Project(new ScenePoint(0, 0, 0)).Y, layout.AxisTitles.Single().Title.Bounds.Y);
    }

    private static int CountLines(ChartTestDeck deck, Chart chart)
    {
        ChartSpace space = deck.LayOut(chart).Space!;
        return space.FrontLines.Concat(space.BackLines).Sum(static line => line.Path.SubpathCount);
    }
}
