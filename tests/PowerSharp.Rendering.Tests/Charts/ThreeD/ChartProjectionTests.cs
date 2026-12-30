// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.01 and RR-CHR-150. The expected places are computed with the formulas of spec 17 section 6.10 by hand.</summary>
[TestClass]
public sealed class ChartProjectionTests
{
    private static readonly ChartRect s_area = new(50, 30, 400, 240);

    private static ScenePoint[] Corners(double width, double height, double depth)
    {
        return new SceneCell(0, width, 0, height, 0, depth).GetCorners();
    }

    private static void AssertPlace(ChartPlace actual, double x, double y, double tolerance = 1e-6)
    {
        Assert.AreEqual(x, actual.X, tolerance);
        Assert.AreEqual(y, actual.Y, tolerance);
    }

    // At 30 and 30 degrees the depth goes half of its length to the right and upwards: 2.5 by 1.5 units. PowerPoint keeps 1.875 points around them, at 400 points for a unit, and
    // twice that behind them, so that three times that is added to both. The camera is so far away that it moves nothing by more than a fifth of a point.
    [TestMethod]
    public void Project_RightAngles_ShiftsTheDepthInsideOfThePadding()
    {
        var projection = ChartProjection.Fit(ChartView.Create(30, 30, 30, true), Corners(2, 1, 1), s_area);

        const double Padding = 1.875 / 400;
        const double Scale = 240 / (1.5 + (3 * Padding));
        double left = 250 - ((2.5 + (3 * Padding)) / 2 * Scale) + (Padding * Scale);
        const double Bottom = 270 - (Padding * Scale);
        AssertPlace(projection.Project(new ScenePoint(0, 0, 0)), left, Bottom, 0.2);
        AssertPlace(projection.Project(new ScenePoint(2, 0, 0)), left + (2 * Scale), Bottom, 0.2);
        AssertPlace(projection.Project(new ScenePoint(2, 1, 1)), left + (2.5 * Scale), Bottom - (1.5 * Scale), 0.2);
        Assert.AreEqual(Scale, projection.Scale, 0.2);
    }

    // No perspective is a field of view of a tenth of a degree.
    [TestMethod]
    public void Project_FromTheFrontWithoutPerspective_IsNearlyFlat()
    {
        var projection = ChartProjection.Fit(ChartView.Create(0, 0, 0, false), Corners(1, 1, 5), s_area);

        (double front, double back) = GetHalves(0.1, 5);
        Assert.AreEqual(120 * 35.0 / 36, front, 0.1);
        AssertPlace(projection.Project(new ScenePoint(0, 0, 0)), 250 - front, 150 + front);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 5)), 250 + back, 150 - back);
    }

    // The camera is moved back from where the front fills the area, and the back is smaller by the ratio of the distances.
    [TestMethod]
    public void Project_FromTheFrontWithPerspective_ShrinksTheBack()
    {
        var projection = ChartProjection.Fit(ChartView.Create(0, 0, 60, false), Corners(1, 1, 0.5), s_area);

        (double front, double back) = GetHalves(30, 0.5);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 0)), 250 + front, 150 - front);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 0.5)), 250 + back, 150 - back);
    }

    [TestMethod]
    public void Project_FromAbove_ShowsTheDepthUpwards()
    {
        var projection = ChartProjection.Fit(ChartView.Above, Corners(2, 7, 1), s_area);

        double unit = 400 * 35.0 / 36 / 2;
        AssertPlace(projection.Project(new ScenePoint(0, 7, 0)), 250 - unit, 150 + (unit / 2), 0.15);
        AssertPlace(projection.Project(new ScenePoint(2, 7, 1)), 250 + unit, 150 - (unit / 2), 0.15);
    }

    // Half of the height, in points, of the front and of the back of a box with the height 1 that is seen from the front.
    private static (double Front, double Back) GetHalves(double field, double depth)
    {
        double tangent = Math.Tan(field / 2 * Math.PI / 180);
        double filling = 0.5 / tangent;
        double distance = ((filling + (depth / 2)) * 36 / 35) - (depth / 2);
        return (120 / tangent * 0.5 / distance, 120 / tangent * 0.5 / (distance + depth));
    }

    // Every rotation of the grid fills the area: the farthest points are nearly at the edge in one direction, and none is beyond it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fit_TwelveViews_FillTheArea(bool isRightAngle)
    {
        foreach (int elevation in new[] { 0, 15, 45, 90 })
        {
            foreach (int rotation in new[] { 0, 20, 110, 200, 290 })
            {
                ScenePoint[] corners = Corners(1, 0.7, 0.4);
                var projection = ChartProjection.Fit(ChartView.Create(elevation, rotation, 30, isRightAngle), corners, s_area);
                ChartPlace[] places = [.. corners.Select(projection.Project)];

                double x = places.Max(static place => Math.Abs(place.X - 250)) / 200;
                double y = places.Max(static place => Math.Abs(place.Y - 150)) / 120;
                Assert.IsLessThanOrEqualTo(1, Math.Max(x, y), $"{elevation} {rotation}");
                Assert.IsGreaterThan(0.95, Math.Max(x, y), $"{elevation} {rotation}");
            }
        }
    }

    // The disc of a pie that is wider than high has 35/36 of the width, whatever its thickness (views 3, 6 and 15 of charts-view3d).
    [TestMethod]
    [DataRow(0.0)]
    [DataRow(15.0)]
    public void Fit_Pie_IsAsWideAsTheAreaLessItsMargin(double elevation)
    {
        ScenePoint[] rim = [.. Enumerable.Range(0, 144).Select(static i => DeterministicMath.SinCos(i * Math.Tau / 144)).SelectMany(static at => new ScenePoint[] { new(at.Sin, 0, at.Cos), new(at.Sin, 0.2, at.Cos) })];
        var area = new ChartRect(0, 0, 360, 300);

        ChartPlace[] places = [.. rim.Select(ChartProjection.Fit(ChartView.Create(elevation, 0, 30, false), rim, area, isRound: true).Project)];

        Assert.AreEqual(350, places.Max(static place => place.X) - places.Min(static place => place.X), 0.05);
    }

    [TestMethod]
    [DataRow(120.0, 400.0, 300.0, 90.0, 360.0)]
    [DataRow(-120.0, -5.0, -1.0, -90.0, 0.0)]
    public void Create_OutOfRange_IsClamped(double x, double y, double perspective, double expectedX, double expectedY)
    {
        var view = ChartView.Create(x, y, perspective, false);

        Assert.IsTrue(view.IsClamped);
        Assert.AreEqual(expectedX, view.RotationX);
        Assert.AreEqual(expectedY, view.RotationY);
        Assert.IsFalse(ChartView.Create(15, 20, 30, false).IsClamped);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(240)]
    public void Draw_EndsOfTheRange_ReportNothing(int perspective)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        _ = FamilyTestChart.AddSeries(group, 200, null, 3, 5);
        deck.Slide.Shapes.Shapes.OfType<ChartShape>().Single().Chart.View3D.Perspective = perspective;

        _ = deck.Build();

        deck.Sink.AssertNone();
    }
}
