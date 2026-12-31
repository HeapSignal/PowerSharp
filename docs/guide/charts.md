# Charts

The code of this page is one program; `tests/PowerSharp.Tests/Docs/ChartGuideSnippetTests.cs` compiles and runs it. The workbook behind a chart is in [chart-workbooks.md](chart-workbooks.md), and [charts/rendering.md](charts/rendering.md) explains how a chart is drawn.

The code needs the namespaces `System.Text.Json`, `PowerSharp`, `PowerSharp.Charts`, `PowerSharp.Primitives` and `PowerSharp.Primitives.Geometry`.

## Create a chart

`AddChart` takes a type, a frame and data; without data the chart gets a sample. The values are `double?`, because a value can be missing, so numbers of your own need a conversion: `[.. numbers.Select(number => (double?)number)]`. The data is written into an embedded workbook.

```csharp
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5));
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var data = new NewChartData(["Q1", "Q2", "Q3"], [new NewChartSeries("North", [10, 12, 15]), new NewChartSeries("South", [7, 9, 11])]);
Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, bounds, data).Chart;
```

## The chart families

Scatter and bubble series need X values, treemaps and sunbursts need categories (the leaves first), and a bubble series needs sizes. Combination charts are made with one type and a series is given another (`DataSeries.SetType`). Extended charts (treemap, sunburst, waterfall, funnel, histogram, box and whisker, region map) are written as `cx:chartSpace`; PowerPoint versions before 2016 show the fallback.

```csharp
_ = slide.Shapes.Shapes.AddChart(ChartVariant.Pie, bounds);
var points = new NewChartData([new NewChartSeries("Height", [3, 5, 4])]) { XValues = [1, 2, 3] };
_ = slide.Shapes.Shapes.AddChart(ChartVariant.ScatterWithMarkers, bounds, points);
var hierarchy = new NewChartData([new NewChartSeries("Sales", [5, 3, 2])]) { Levels = [["a", "b", "c"], ["x", null, "y"]] };
_ = slide.Shapes.Shapes.AddChart(ChartVariant.Treemap, bounds, hierarchy);
_ = slide.Shapes.Shapes.AddChart(ChartVariant.Waterfall, bounds);
```

## Edit data and categories

Every edit writes the cells of the workbook and the caches of the chart together, as one change.

```csharp
chart.Series[0].SetValues([11, 13, 16]);
_ = chart.Data.AddSeries("East", [4, 5, 6]);
chart.Data.Categories.Set(["Jan", "Feb", "Mar"]);
chart.Data.SwapRowsAndColumns();
chart.Data.SwapRowsAndColumns();
```

`chart.Series[0].Name.PlainText` is the name of a series, and `foreach (ChartValue value in chart.Series[0].Values)` reads its values. `ChartValue.Number` is the number.

## Number formats, types and styles

Format codes follow the invariant syntax of ECMA-376; the culture only decides how a value is shown. A style number is 1 to 48; a palette recolors the series.

```csharp
chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.NumberFormat = new AxisNumberFormat("#,##0.0", false);
_ = chart.SetType(ChartVariant.Line);
chart.ApplyStyle(new ChartStyle(10), "Accessible1");
_ = chart.SetTitle("Revenue");
_ = chart.ShowLegend(LegendPosition.Bottom);
```

`chart.Series[0].GetOrCreateDataLabels()` shows labels at the points of a series; its `ShowValue`, `ShowPercentage` and `ShowCategoryName` say what they hold.

## Specifications and summaries

`ChartSpec` writes a chart down as data that goes to JSON and back; `CreateSummary` describes it in words for alternative text.

```csharp
ChartSpec spec = chart.ToSpec();
string json = JsonSerializer.Serialize(spec, ChartSerialization.Spec);
_ = slide.Shapes.Shapes.AddChart(JsonSerializer.Deserialize(json, ChartSerialization.Spec)!, bounds);
ChartSummary summary = chart.CreateSummary();
chart.Frame.AltText = summary.AltText;
```

## Observed behaviour

PowerPoint keeps its own copy of the caches and only reads the workbook when the data is edited, so the caches must be right; a new table of a chart workbook covers the empty corner cell. Alternative text is not written unless asked.
