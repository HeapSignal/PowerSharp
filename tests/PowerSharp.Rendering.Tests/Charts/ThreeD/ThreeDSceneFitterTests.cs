// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.05, FR-CHR-026 and RR-CHR-156.</summary>
[TestClass]
public sealed class ThreeDSceneFitterTests
{
    // Two series of three categories with labels and all three axes.
    private static Chart AddChart(ChartTestDeck deck, int elevation, int rotation, bool isRightAngle, BarGrouping grouping = BarGrouping.Standard, int? height = null)
    {
        Chart chart = deck.AddChart();
        BarChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: true), 1, 2, 3);
        group.Grouping = grouping;
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        ChartAxis values = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        values.Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        if (grouping == BarGrouping.Standard)
        {
            _ = ChartTestDeck.AddAxis(chart, 3, AxisKind.Series, 1, AxisPosition.Bottom);
        }

        _ = FamilyTestChart.AddSeries(group, 1, null, 4, 7, 5);
        _ = FamilyTestChart.AddSeries(group, 2, null, 6, 3, 8);
        (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.RightAngleAxes, chart.View3D.Perspective, chart.View3D.HeightPercent) = (elevation, rotation, isRightAngle, 30, height);
        return chart;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fit_TwelveViews_StayInThePlotArea(bool isRightAngle)
    {
        foreach (int elevation in new[] { -20, 15, 60 })
        {
            foreach (int rotation in new[] { 0, 20, 110, 200, 290 })
            {
                using var deck = new ChartTestDeck();
                ChartFrameLayout layout = deck.LayOut(AddChart(deck, elevation, rotation, isRightAngle));
                ChartRect plot = layout.PlotInner;

                foreach (ScenePoint point in ThreeDSceneFitter.GetPoints(layout.Space!))
                {
                    ChartPlace place = layout.Space!.Projection.Project(point);
                    Assert.IsTrue(place.X >= plot.X - 0.01 && place.X <= plot.Right + 0.01 && place.Y >= plot.Y - 0.01 && place.Y <= plot.Bottom + 0.01, $"{elevation} {rotation}: {place} of {plot}");
                }

                Assert.IsTrue(layout.AxisLabels.All(static label => label.Bounds.X > -1 && label.Bounds.Right < 501 && label.Bounds.Y > -1 && label.Bounds.Bottom < 301), $"{elevation} {rotation}");
            }
        }
    }

    // Three categories and two series with the gaps of 150: the depth is 2/3 of the width for rows, and (1 + 1.5) / (2 + 1.5) / 3 of it side by side.
    [TestMethod]
    [DataRow(BarGrouping.Standard, 100, 2.0 / 3, 2.0 / 3)]
    [DataRow(BarGrouping.Clustered, 50, 0.5, 2.5 / 3.5 / 3)]
    [DataRow(BarGrouping.Stacked, 200, 2.0, 1.0 / 3)]
    public void GetBox_Percentages_GiveTheSizes(BarGrouping grouping, int height, double expectedHeight, double expectedDepth)
    {
        using var deck = new ChartTestDeck();

        SceneBox box = deck.LayOut(AddChart(deck, 15, 20, false, grouping, height)).Space!.Box;

        Assert.AreEqual(1, box.Width);
        Assert.AreEqual(expectedHeight, box.Height, 1e-9);
        Assert.AreEqual(expectedDepth, box.Depth, 1e-9);
    }

    // The values stand at the outer edge, the categories below the front, and the names of the series beside the right side.
    [TestMethod]
    public void Place_Axes_AreOnTheOuterEdges()
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(AddChart(deck, 15, 20, false));
        ChartSpace space = layout.Space!;

        ChartRect top = Find("10").Bounds;
        Assert.AreEqual(At(0, space.Box.Height, 0).Y, top.CenterY, 0.01);
        Assert.IsLessThan(At(0, space.Box.Height, 0).X, top.Right);
        ChartRect middle = Find("C2").Bounds;
        Assert.AreEqual(At(0.5, 0, 0).X, middle.CenterX, 0.01);
        Assert.IsGreaterThan(At(0.5, 0, 0).Y, middle.Y);
        ChartRect first = Find("S0").Bounds;
        Assert.AreEqual(At(1, 0, space.Box.Depth / 4).Y, first.CenterY, 0.01);
        Assert.IsGreaterThan(At(1, 0, space.Box.Depth / 4).X, first.X);

        ChartPlacedText Find(string text)
        {
            return layout.AxisLabels.Single(label => label.Text.Input.Text == text);
        }

        ChartPlace At(double x, double y, double z)
        {
            return space.Projection.Project(new ScenePoint(x, y, z));
        }
    }

    // Measured in PowerPoint with a chart of 500 points: the free side has 11 points, and labels of the values at the right get no room.
    [TestMethod]
    [DataRow(60, false)]
    [DataRow(110, true)]
    [DataRow(160, false)]
    [DataRow(200, true)]
    [DataRow(250, false)]
    [DataRow(340, false)]
    public void Place_AutomaticLayout_KeepsRoomAtOneSide(int rotation, bool isLeftFree)
    {
        using var deck = new ChartTestDeck();

        ChartRect plot = deck.LayOut(AddChart(deck, 15, rotation, false)).PlotInner;

        (double free, double taken) = isLeftFree ? (plot.X, 500 - plot.Right) : (500 - plot.Right, plot.X);
        Assert.AreEqual(11.05, free, 0.2);
        Assert.IsGreaterThan(15, taken);
    }

    [TestMethod]
    public void Place_FromBelow_HasOnlyTheValues()
    {
        using var deck = new ChartTestDeck();

        ChartFrameLayout layout = deck.LayOut(AddChart(deck, -20, 20, false));

        Assert.IsTrue(layout.AxisLabels.All(static label => char.IsAsciiDigit(label.Text.Input.Text[0])));
        Assert.IsFalse(layout.AxisLabels.IsEmpty);
    }

    // The box of a chart of two series and three categories in PowerPoint 16 for macOS, as distances from the edges of the plot area: lying bars with
    // an automatic height (4), with a height of 50 and 300 percent, and columns with an automatic one and with 300 percent.
    [TestMethod]
    [DataRow(4.0 / 3, 1, 384, 288, 20, 2.4, 2.8, -4.0, -1.6)]
    [DataRow(4.0 / 3, 1, 384, 288, 45, 1.6, 10.9, -4.5, -9.8)]
    [DataRow(3, 1, 576, 192, 20, 15.3, 2.8, -17.0, -1.6)]
    [DataRow(4.0 / 7, 1, 192, 336, 20, 1.6, 16.0, -2.8, -15.0)]
    [DataRow(0.5, 1, 384, 288, 20, 113.3, 1.2, -113.8, -0.7)]
    [DataRow(3, 1, 384, 288, 20, 1.8, 79.8, -3.3, -78.6)]
    [DataRow(1, 0.75, 384, 288, 20, 2.3, 2.8, -3.8, -1.6)]
    [DataRow(1, 3, 384, 288, 20, 141.1, 0.8, -141.5, -0.5)]
    public void Fit_RightAngles_LeavesTheRoomOfPowerPoint(double boxWidth, double boxHeight, double areaWidth, double areaHeight, int rotation, double left, double top, double right, double bottom)
    {
        ScenePoint[] corners = new SceneCell(0, boxWidth, 0, boxHeight, 0, 2.5 / 3.5 / 3).GetCorners();

        var projection = ChartProjection.Fit(ChartView.Create(15, rotation, 30, true), corners, new ChartRect(0, 0, areaWidth, areaHeight), boxWidth);

        ChartPlace[] places = [.. corners.Select(projection.Project)];
        Assert.AreEqual(left, places.Min(static place => place.X), 0.8);
        Assert.AreEqual(top, places.Min(static place => place.Y), 0.8);
        Assert.AreEqual(areaWidth + right, places.Max(static place => place.X), 0.8);
        Assert.AreEqual(areaHeight + bottom, places.Max(static place => place.Y), 0.8);
    }

    // From below there is no floor, and its thickness takes no room, but it does with perspective (measured).
    // In an image PowerPoint for Windows has 2.9 pixels around the scene and 8 behind it (views 4, 5, 7, 8, 10 and 11 of charts-view3d), which are 2.175 and 6 points.
    [TestMethod]
    public void Fit_RightAnglesInAnImage_LeavesMoreRoom()
    {
        ScenePoint[] corners = new SceneCell(0, 1, 0, 0.5, 0, 0).GetCorners();
        var area = new ChartRect(0, 0, 400, 300);

        double exact = GetLeft(SceneRoom.Exact);
        double image = GetLeft(SceneRoom.Image);

        Assert.AreEqual(1.875, exact, 0.03);
        Assert.AreEqual(2.175, image, 0.03);
        Assert.AreEqual(exact, GetLeft(null));

        double GetLeft(SceneRoom? room)
        {
            var projection = ChartProjection.Fit(ChartView.Create(0, 0, 30, true), corners, area, 1, room);
            return corners.Min(corner => projection.Project(corner).X);
        }
    }

    [TestMethod]
    [DataRow(-15, true, true)]
    [DataRow(15, true, false)]
    [DataRow(-15, false, false)]
    public void Fit_ThickFloorFromBelow_TakesNoRoomWithRightAngles(int elevation, bool isRightAngle, bool isSame)
    {
        Assert.AreEqual(isSame, Math.Abs(GetScale(0) - GetScale(25)) < 1e-9);

        double GetScale(int thickness)
        {
            using var deck = new ChartTestDeck();
            Chart chart = AddChart(deck, elevation, 20, isRightAngle, height: 200);
            chart.Floor.Thickness = thickness;
            return deck.LayOut(chart).Space!.Projection.Scale;
        }
    }
}
