// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

/// <summary>Lays out the decks of task T16.14.01, which PowerPoint 16.0 build 20625 saved.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("SR-CHR-050")]
[Requirement("SR-CHR-052")]
public sealed class ExtendedDeckLayoutTests
{
    [TestMethod]
    [DataRow("boxwhisker", "BoxWhiskerFamilyRenderer")]
    [DataRow("funnel", "FunnelFamilyRenderer")]
    [DataRow("hier-three", "SunburstFamilyRenderer")]
    [DataRow("hier-two", "SunburstFamilyRenderer")]
    [DataRow("histogram", "HistogramFamilyRenderer")]
    [DataRow("pareto", "ParetoFamilyRenderer")]
    [DataRow("regionmap", "RegionMapFamilyRenderer")]
    [DataRow("sunburst", "SunburstFamilyRenderer")]
    [DataRow("treemap", "TreemapFamilyRenderer")]
    [DataRow("waterfall", "WaterfallFamilyRenderer")]
    public void Build_DeckOfPowerPoint_HasItsRenderer(string name, string renderer)
    {
        using Presentation presentation = Open(name);

        Assert.AreEqual(renderer, ChartRenderInputBuilder.Build(GetChart(presentation)).Groups[0].Renderer!.GetType().Name);
    }

    // The plot areas that PowerPoint draws, in points of the slide. The font of the tests has narrower digits than that of the decks, which moves the left edge by up to 2 points.
    [TestMethod]
    [DataRow("histogram", 100.4, 543.2, 340.6)]
    [DataRow("pareto", 100.8, 514.7, 340.6)]
    [DataRow("waterfall", 98.9, 543.5, 340.6)]
    public void Layout_DeckOfPowerPoint_HasThePlotAreaOfPowerPoint(string name, double left, double right, double bottom)
    {
        using Presentation presentation = Open(name);
        Chart chart = GetChart(presentation);
        using var deck = new ChartTestDeck();
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);

        ChartRect plot = deck.LayOut(chart, input, ChartRenderParameters.Default.For(input)).PlotInner;

        double x = chart.Frame.DeclaredTransform!.Offset!.Value.X.ToPoints();
        double y = chart.Frame.DeclaredTransform.Offset.Value.Y.ToPoints();
        Assert.AreEqual(left, x + plot.X, 2.5);
        Assert.AreEqual(right, x + plot.Right, 3);
        Assert.AreEqual(bottom, y + plot.Bottom, 1.5);
    }

    // The public layout takes the distances of the extended kinds: 6 points around the plot area, where the other kinds have 11.
    [TestMethod]
    [DataRow(ChartVariant.Waterfall, 6.0)]
    [DataRow(ChartVariant.ClusteredColumn, 11.0)]
    public void GetActualLayout_NewChart_HasTheDistancesOfItsKind(ChartVariant type, double expected)
    {
        using var deck = new ChartTestDeck();
        ChartShape frame = deck.Slide.Shapes.Shapes.AddChart(type, Tests.Text.FitTestDeck.Bounds(100, 50, 840, 480));

        ChartLayout layout = frame.GetActualLayout();

        Assert.AreEqual(expected, 840 - layout.PlotAreaOuter.Right.ToPoints(), 1);
    }

    private static Chart GetChart(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Descendants().OfType<ChartShape>().Single().Chart;
    }

    private static Presentation Open(string name)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/chartex-" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/chartex-" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    [TestMethod]
    [DataRow(ChartVariant.Treemap)]
    [DataRow(ChartVariant.Sunburst)]
    [DataRow(ChartVariant.BoxAndWhisker)]
    [DataRow(ChartVariant.Waterfall)]
    [DataRow(ChartVariant.Funnel)]
    [DataRow(ChartVariant.Histogram)]
    [DataRow(ChartVariant.Pareto)]
    [Requirement("FR-CHR-124")]
    public void NumbersAndDates_AsCategories_AreDrawn(ChartVariant type)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        ChartShape frame = deck.Slides[0].Shapes.Shapes.AddChart(type, new Rect2D(new Point2D(Length.Zero, Length.Zero), new Size2D(Length.FromPoints(480), Length.FromPoints(300))));

        frame.Chart.Data.Categories.SetNumbers([1.5, 2.5, 4]);
        Assert.IsNotEmpty(frame.GetActualLayout(new ChartLayoutOptions()).Series);
        frame.Chart.Data.Categories.SetDates([new(2025, 1, 1), new(2025, 2, 1), new(2025, 3, 1)]);
        Assert.IsNotEmpty(frame.GetActualLayout(new ChartLayoutOptions()).Series);
    }

    // The file has no element for either, so the chart looks as it does after saving. The logarithm of a negative step was no number.
    [TestMethod]
    [DataRow(ChartVariant.BoxAndWhisker)]
    [DataRow(ChartVariant.Waterfall)]
    [Requirement("FR-CHR-150")]
    public void LogarithmicAndReversedScales_DoNotApply(ChartVariant type)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        ChartShape frame = deck.Slides[0].Shapes.Shapes.AddChart(type, new Rect2D(new Point2D(Length.Zero, Length.Zero), new Size2D(Length.FromPoints(480), Length.FromPoints(300))));
        frame.Chart.Series[0].SetValues([5, -8, 3]);
        ChartBox before = frame.GetActualLayout(new ChartLayoutOptions()).Series[0].Points[^1].Bounds;
        ChartAxis axis = frame.Chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;

        axis.Scaling = axis.Scaling with { LogBase = 10, Orientation = AxisOrientation.MaxMin };

        Assert.AreEqual(before, frame.GetActualLayout(new ChartLayoutOptions()).Series[0].Points[^1].Bounds);
    }
}
