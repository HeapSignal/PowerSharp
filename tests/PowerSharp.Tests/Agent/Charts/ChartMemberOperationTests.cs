// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>
/// Every public setting of a chart has an operation that changes it, or a reason why it has none (AP9 of spec 01). The members come from the assembly, so a new one without a row fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-427")]
public sealed class ChartMemberOperationTests
{
    // The member, and the parameter of the operation that sets it. A text that begins with a dash is the reason why an agent has no use for the member.
    private static readonly Dictionary<string, string> s_members = new(StringComparer.Ordinal)
    {
        ["AreaChartGroup.GapDepth"] = "setChartOptions/gapDepth",
        ["AreaChartGroup.Grouping"] = "setChartType/type",
        ["BarChartGroup.Direction"] = "setChartType/type",
        ["BarChartGroup.GapDepth"] = "setChartOptions/gapDepth",
        ["BarChartGroup.GapWidth"] = "setChartOptions/gapWidth",
        ["BarChartGroup.Grouping"] = "setChartType/type",
        ["BarChartGroup.Overlap"] = "setChartOptions/overlap",
        ["BarChartGroup.Shape"] = "setSeriesFormat/shape",
        ["BoxWhiskerSettings.QuartileMethod"] = "setChartExOptions/quartileMethod",
        ["BoxWhiskerSettings.ShowInnerPoints"] = "setChartExOptions/showInnerPoints",
        ["BoxWhiskerSettings.ShowMeanLine"] = "setChartExOptions/showMeanLine",
        ["BoxWhiskerSettings.ShowMeanMarkers"] = "setChartExOptions/showMeanMarkers",
        ["BoxWhiskerSettings.ShowOutliers"] = "setChartExOptions/showOutliers",
        ["BubbleChartGroup.Bubble3D"] = "setSeriesFormat/bubble3D",
        ["BubbleChartGroup.BubbleScale"] = "setChartOptions/bubbleScale",
        ["BubbleChartGroup.ShowNegativeBubbles"] = "setChartOptions/showNegativeBubbles",
        ["BubbleChartGroup.SizeRepresents"] = "setChartOptions/sizeRepresents",
        ["Chart.AutoTitleDeleted"] = "setChartTitle/text",
        ["Chart.ColorMapOverride"] = "setColorMap/map",
        ["Chart.Date1904"] = "setChartOptions/date1904",
        ["Chart.DisplayNotAvailableAsBlank"] = "setChartOptions/notAvailableAsBlank",
        ["Chart.EditingLanguage"] = "setChartOptions/editingLanguage",
        ["Chart.EmptyCellsAs"] = "setChartOptions/emptyCellsAs",
        ["Chart.PlotVisibleOnly"] = "setChartOptions/plotVisibleOnly",
        ["Chart.Protection"] = "setChartOptions/protection",
        ["Chart.RoundedCorners"] = "setChartOptions/roundedCorners",
        ["Chart.ShowLabelsAboveMaximum"] = "setChartOptions/showDataLabelsOverMax",
        ["Chart.Style"] = "setChartStyle/style",
        ["ChartAxis.AutoCategoryKind"] = "setAxis/categoryType",
        ["ChartAxis.BaseTimeUnit"] = "setAxis/baseTimeUnit",
        ["ChartAxis.CategoryGapWidth"] = "setChartOptions/gapWidth",
        ["ChartAxis.CrossBetween"] = "setAxis/crossBetween",
        ["ChartAxis.Crosses"] = "setAxis/crosses",
        ["ChartAxis.CrossesAt"] = "setAxis/crosses",
        ["ChartAxis.DisplayUnits"] = "setAxis/displayUnits",
        ["ChartAxis.IsDeleted"] = "setAxis/visible",
        ["ChartAxis.IsHidden"] = "setAxis/visible",
        ["ChartAxis.LabelAlignment"] = "setAxis/labelAlignment",
        ["ChartAxis.LabelOffset"] = "setAxis/labelOffset",
        ["ChartAxis.MajorTickMark"] = "setAxis/majorTickMark",
        ["ChartAxis.MajorTimeUnit"] = "setAxis/majorTimeUnit",
        ["ChartAxis.MajorUnit"] = "setAxis/majorUnit",
        ["ChartAxis.MinorTickMark"] = "setAxis/minorTickMark",
        ["ChartAxis.MinorTimeUnit"] = "setAxis/minorTimeUnit",
        ["ChartAxis.MinorUnit"] = "setAxis/minorUnit",
        ["ChartAxis.NoMultiLevelLabels"] = "setAxis/noMultiLevelLabels",
        ["ChartAxis.NumberFormat"] = "setAxis/numberFormat",
        ["ChartAxis.Position"] = "setAxis/position",
        ["ChartAxis.Scaling"] = "setAxis/min",
        ["ChartAxis.TickLabelPosition"] = "setAxis/tickLabelPosition",
        ["ChartAxis.TickLabelRotation"] = "setAxis/labelRotation",
        ["ChartAxis.TickLabelSkip"] = "setAxis/tickLabelSkip",
        ["ChartAxis.TickMarkSkip"] = "setAxis/tickMarkSkip",
        ["ChartColorStylePart.Id"] = "- The number names the part that the style of the chart comes from; it changes no color by itself. setChartStyle sets what shows.",
        ["ChartColorStylePart.Method"] = "- The rule by which PowerPoint offers colors in its dialog. The colors of the series are set one by one, with setSeriesFormat.",
        ["ChartData.AutoUpdate"] = "linkExternalWorkbook/autoUpdate",
        ["ChartDataTable.ShowHorizontalBorder"] = "setDataTable/horizontalBorder",
        ["ChartDataTable.ShowLegendKeys"] = "setDataTable/legendKeys",
        ["ChartDataTable.ShowOutline"] = "setDataTable/outline",
        ["ChartDataTable.ShowVerticalBorder"] = "setDataTable/verticalBorder",
        ["ChartElementFormat.Effects"] = "setSeriesFormat/effects",
        ["ChartElementFormat.Fill"] = "setSeriesFormat/fill",
        ["ChartElementFormat.Line"] = "setSeriesFormat/line",
        ["ChartElementFormat.Scene3D"] = "- The camera and the light of one element are kept from the file, but PowerSharp draws charts without them, so an agent could not see what it did. setView3D turns the whole chart.",
        ["ChartElementFormat.Shape3D"] = "- The bevel and the material of one element are kept from the file, but PowerSharp draws charts without them, so an agent could not see what it did.",
        ["ChartGroup.VaryColors"] = "setChartOptions/varyColors",
        ["ChartHeading.Layout"] = "setChartLayout/layout",
        ["ChartHeading.Overlay"] = "setChartTitle/overlay",
        ["ChartHeading.SideAlignment"] = "setChartTitle/sideAlignment",
        ["ChartHeading.SidePosition"] = "setChartTitle/sidePosition",
        ["ChartStylePart.Id"] = "- The number names the part that the style of the chart comes from; it changes no element by itself. setChartStyle sets what shows.",
        ["ChartSurface.PictureOptions"] = "setView3D/floor/pictureOptions",
        ["ChartSurface.Thickness"] = "setView3D/floor/thickness",
        ["DataLabelProperties.CalloutShape"] = "setDataLabels/calloutShape",
        ["DataLabelProperties.IsDeleted"] = "setDataLabels/delete",
        ["DataLabelProperties.NumberFormat"] = "setDataLabels/numberFormat",
        ["DataLabelProperties.Position"] = "setDataLabels/position",
        ["DataLabelProperties.Separator"] = "setDataLabels/separator",
        ["DataLabelProperties.ShowBubbleSize"] = "setDataLabels/show/bubbleSize",
        ["DataLabelProperties.ShowCategoryName"] = "setDataLabels/show/categoryName",
        ["DataLabelProperties.ShowLegendKey"] = "setDataLabels/show/legendKey",
        ["DataLabelProperties.ShowPercentage"] = "setDataLabels/show/percentage",
        ["DataLabelProperties.ShowSeriesName"] = "setDataLabels/show/seriesName",
        ["DataLabelProperties.ShowValue"] = "setDataLabels/show/value",
        ["DataLabelProperties.ShowValueFromCells"] = "setDataLabels/show/valueFromCells",
        ["DataLabelSettings.ShowLeaderLines"] = "setDataLabels/leaderLines",
        ["DataPointFormat.Bubble3D"] = "setPointFormat/bubble3D",
        ["DataPointFormat.Explosion"] = "setPointFormat/explosion",
        ["DataPointFormat.InvertIfNegative"] = "setPointFormat/invertIfNegative",
        ["DataPointFormat.PictureOptions"] = "setPointFormat/pictureOptions",
        ["DataSeries.Bubble3D"] = "setSeriesFormat/bubble3D",
        ["DataSeries.Explosion"] = "setSeriesFormat/explosion",
        ["DataSeries.InvertIfNegative"] = "setSeriesFormat/invertIfNegative",
        ["DataSeries.InvertedFillColor"] = "setSeriesFormat/invertedFill",
        ["DataSeries.Order"] = "moveSeries/position",
        ["DataSeries.PictureOptions"] = "setSeriesFormat/pictureOptions",
        ["DataSeries.Shape"] = "setSeriesFormat/shape",
        ["DataSeries.Smooth"] = "setSeriesFormat/smooth",
        ["DisplayUnits.ShowLabel"] = "setAxis/showDisplayUnitsLabel",
        ["DoughnutChartGroup.FirstSliceAngle"] = "setChartOptions/firstSliceAngle",
        ["DoughnutChartGroup.HoleSize"] = "setChartOptions/holeSize",
        ["ErrorBars.NoEndCap"] = "setErrorBars/noEndCap",
        ["ErrorBars.Type"] = "setErrorBars/type",
        ["ErrorBars.Value"] = "setErrorBars/value",
        ["ErrorBars.ValueType"] = "setErrorBars/valueType",
        ["FunnelSettings.GapWidth"] = "setChartOptions/gapWidth",
        ["HistogramBinning.BinCount"] = "setChartExOptions/binning/binCount",
        ["HistogramBinning.BinWidth"] = "setChartExOptions/binning/binWidth",
        ["HistogramBinning.Closure"] = "setChartExOptions/binning/intervalClosed",
        ["HistogramBinning.Mode"] = "setChartExOptions/binning/mode",
        ["HistogramBinning.Overflow"] = "setChartExOptions/binning/overflow",
        ["HistogramBinning.Underflow"] = "setChartExOptions/binning/underflow",
        ["Legend.Layout"] = "setChartLayout/layout",
        ["Legend.Overlay"] = "setLegend/overlay",
        ["Legend.Position"] = "setLegend/position",
        ["Legend.SideAlignment"] = "setLegend/sideAlignment",
        ["LegendEntry.IsDeleted"] = "setLegend/hiddenEntries",
        ["LineChartGroup.GapDepth"] = "setChartOptions/gapDepth",
        ["LineChartGroup.Grouping"] = "setChartType/type",
        ["LineChartGroup.ShowMarkers"] = "setChartType/type",
        ["Marker.Size"] = "setSeriesFormat/marker/size",
        ["Marker.Symbol"] = "setSeriesFormat/marker/symbol",
        ["OfPieChartGroup.GapWidth"] = "setChartOptions/gapWidth",
        ["OfPieChartGroup.OfPieType"] = "setChartOptions/ofPie/type",
        ["OfPieChartGroup.SecondPieSize"] = "setChartOptions/ofPie/secondPieSize",
        ["OfPieChartGroup.SplitPosition"] = "setChartOptions/ofPie/splitPosition",
        ["OfPieChartGroup.SplitType"] = "setChartOptions/ofPie/splitType",
        ["PieChartGroup.FirstSliceAngle"] = "setChartOptions/firstSliceAngle",
        ["PlotArea.Layout"] = "setChartLayout/layout",
        ["PointLabel.Layout"] = "setChartLayout/layout",
        ["RadarChartGroup.Style"] = "setChartOptions/radarStyle",
        ["RegionMapSettings.Area"] = "setChartExOptions/area",
        ["RegionMapSettings.CultureLanguage"] = "setChartExOptions/cultureLanguage",
        ["RegionMapSettings.CultureRegion"] = "setChartExOptions/cultureRegion",
        ["RegionMapSettings.Projection"] = "setChartExOptions/projection",
        ["RegionMapSettings.RegionLabels"] = "setChartExOptions/regionLabels",
        ["RegionMapSettings.ValueColors"] = "setChartExOptions/valueColors",
        ["ScatterChartGroup.Style"] = "setChartOptions/scatterStyle",
        ["SurfaceChartGroup.Wireframe"] = "setChartOptions/wireframe",
        ["TreemapSettings.ParentLabelLayout"] = "setChartExOptions/parentLabelLayout",
        ["Trendline.Backward"] = "setTrendline/backward",
        ["Trendline.DisplayEquation"] = "setTrendline/displayEquation",
        ["Trendline.DisplayRSquared"] = "setTrendline/displayRSquared",
        ["Trendline.Forward"] = "setTrendline/forward",
        ["Trendline.Intercept"] = "setTrendline/intercept",
        ["Trendline.Name"] = "setTrendline/name",
        ["Trendline.Order"] = "setTrendline/order",
        ["Trendline.Period"] = "setTrendline/period",
        ["Trendline.Type"] = "setTrendline/type",
        ["TrendlineLabel.Layout"] = "setChartLayout/layout",
        ["TrendlineLabel.NumberFormat"] = "setTrendline/numberFormat",
        ["UpDownBars.GapWidth"] = "setChartLines/upDownBars/gapWidth",
        ["View3D.DepthPercent"] = "setView3D/depthPercent",
        ["View3D.HeightPercent"] = "setView3D/heightPercent",
        ["View3D.Perspective"] = "setView3D/perspective",
        ["View3D.RightAngleAxes"] = "setView3D/rightAngleAxes",
        ["View3D.RotationX"] = "setView3D/rotX",
        ["View3D.RotationY"] = "setView3D/rotY",
        ["WaterfallSettings.ShowConnectorLines"] = "setChartExOptions/showConnectorLines",
    };

    [TestMethod]
    public void EverySettingOfAChart_HasAnOperationOrAReason()
    {
        string[] members =
        [
            .. typeof(Chart).Assembly.GetExportedTypes().Where(static type => typeof(ChartElement).IsAssignableFrom(type))
                .SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.GetSetMethod() is not null).Select(property => type.Name + "." + property.Name))
                .Order(StringComparer.Ordinal),
        ];

        Assert.IsGreaterThan(100, members.Length);
        Assert.IsEmpty(members.Except(s_members.Keys), "Name the operation that sets the member, or why there is none: " + string.Join(", ", members.Except(s_members.Keys)));
        Assert.IsEmpty(s_members.Keys.Except(members), "No such member: " + string.Join(", ", s_members.Keys.Except(members)));
    }

    [TestMethod]
    public void EveryNamedParameter_IsInTheSchemaOfTheOperation()
    {
        string[] missing = [.. s_members.Values.Where(static value => value[0] != '-').Distinct().Where(static value => !IsParameter(value.Split('/')))];

        Assert.IsEmpty(missing, string.Join(", ", missing));
    }

    private static bool IsParameter(string[] path)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("schemas/agent/operations/" + path[0] + ".schema.json")));
        JsonElement[] found = [schema.RootElement];
        foreach (string name in path[1..])
        {
            found = [.. found.SelectMany(at => Forms(schema.RootElement, at)).Where(at => at.TryGetProperty("properties", out JsonElement members) && members.TryGetProperty(name, out _)).Select(at => at.GetProperty("properties").GetProperty(name))];
        }

        return found.Length > 0;
    }

    // The schema itself, what it refers to, and its choices.
    private static IEnumerable<JsonElement> Forms(JsonElement root, JsonElement schema)
    {
        yield return schema;
        if (schema.TryGetProperty("$ref", out JsonElement reference))
        {
            foreach (JsonElement form in Forms(root, root.GetProperty("$defs").GetProperty(reference.GetString()!.Split('/')[^1])))
            {
                yield return form;
            }
        }

        if (schema.TryGetProperty("anyOf", out JsonElement choices))
        {
            foreach (JsonElement form in choices.EnumerateArray().SelectMany(choice => Forms(root, choice)))
            {
                yield return form;
            }
        }
    }
}
