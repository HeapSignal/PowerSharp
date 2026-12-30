// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>What a member does with a value that is set.</summary>
internal enum MemberSetting
{
    /// <summary>It has a public setter, and the value is written.</summary>
    Written,

    /// <summary>It has no public setter: another call changes it, or it is only read. The rewritten chart shows that it is written.</summary>
    ReadOnly,

    /// <summary>It says that the value cannot be set there.</summary>
    Refused,

    /// <summary>It is one half of a value that is only set as a whole.</summary>
    Half,
}

/// <summary>One value of a mapping row: what the file says and what the model says for it.</summary>
/// <param name="Table">The number of the table.</param>
/// <param name="Row">The row (<see cref="MappingRowAttribute"/>).</param>
/// <param name="Deck">The deck with the chart (<see cref="ChartMappingDecks"/>).</param>
/// <param name="At">The place in the part (<see cref="ChartMarkup"/>).</param>
/// <param name="Xml">What the place is changed to, or null for a deck that has the value as it is.</param>
/// <param name="Model">The member (<see cref="ChartModelPath"/>), or null for what is only kept.</param>
/// <param name="Value">What the member then is.</param>
/// <param name="Written">Another place that has to be in the written part, an equals sign, and its value.</param>
/// <param name="Setting">What happens when the member is set.</param>
internal sealed record MappingCase(string Table, string Row, string Deck, string At, string? Xml, string? Model = null, string? Value = null, string? Written = null, MemberSetting Setting = MemberSetting.Written)
{
    /// <summary>Gets the name that the reports show.</summary>
    public string Name => Table + " " + At + (Xml is null ? string.Empty : " = " + (Xml.Length > 60 ? Xml[..60] : Xml)) + (Model is null ? string.Empty : ", " + Model);
}

/// <summary>The values that <see cref="ChartMappingValueTests"/> reads and writes. They come from the tables of spec 16 section 5, not from what the library does.</summary>
internal static class ChartMappingCases
{
    // The entries of table 5.10.1 that no other test changes, and their members.
    private static readonly (string Name, string Member)[] s_styleElements =
    [
        ("axisTitle", "AxisTitle"), ("categoryAxis", "CategoryAxis"), ("chartArea", "ChartArea"), ("dataLabel", "PointLabel"), ("dataLabelCallout", "DataLabelCallout"),
        ("dataPoint", "DataPoint"), ("dataPoint3D", "DataPoint3D"), ("dataPointLine", "DataPointLine"), ("dataPointMarker", "DataPointMarker"), ("dataPointWireframe", "DataPointWireframe"),
        ("dataTable", "DataTable"), ("downBar", "DownBar"), ("dropLine", "DropLine"), ("errorBar", "ErrorBar"), ("floor", "Floor"),
        ("gridlineMajor", "GridlineMajor"), ("gridlineMinor", "GridlineMinor"), ("hiLoLine", "HighLowLine"), ("leaderLine", "LeaderLine"), ("legend", "Legend"),
        ("plotArea", "PlotArea"), ("plotArea3D", "PlotArea3D"), ("seriesAxis", "SeriesAxis"), ("seriesLine", "SeriesLine"), ("title", "Title"),
        ("trendline", "Trendline"), ("trendlineLabel", "TrendlineLabel"), ("upBar", "UpBar"), ("valueAxis", "ValueAxis"), ("wall", "Wall"),
    ];

    /// <summary>Gets the cases in the order of the tables.</summary>
    public static IReadOnlyList<MappingCase> All { get; } =
    [
        // 5.3.1: the chart space.
        new("5.3.1", "c:data@val", "declared", "c:protection/c:data@val", "0", "Protection.Data", "False"),
        new("5.3.1", "c:formatting@val", "declared", "c:protection/c:formatting@val", "0", "Protection.Formatting", "False"),
        new("5.3.1", "c:selection@val", "declared", "c:protection/c:selection@val", "0", "Protection.Selection", "False"),
        new("5.3.1", "c:userInterface@val", "declared", "c:protection/c:userInterface@val", "0", "Protection.UserInterface", "False"),
        new("5.3.1", "mc:AlternateContent/mc:Choice*", "extensions", "mc:Choice/c14:style@val", "107", "Style.Number", "7", Setting: MemberSetting.ReadOnly),
        new("5.3.1", "mc:Fallback", "extensions", "mc:AlternateContent", "<mc:AlternateContent><mc:Choice Requires=\"x\"><x:kept/></mc:Choice><mc:Fallback><c:style val=\"7\"/></mc:Fallback></mc:AlternateContent>", "Style.Number", "7", "mc:Fallback/c:style@val=7", Setting: MemberSetting.ReadOnly),
        // 5.4: the plot area, its groups and series.
        new("5.4.1", "Chart-group elements*", "libreoffice/bar-line", "c:barChart", null, "PlotArea.Groups[0]!", "BarChartGroup"),
        new("5.4.1", "Chart-group elements*", "libreoffice/bar-line", "c:lineChart", null, "PlotArea.Groups[1]!", "LineChartGroup"),
        new("5.4.2", "c:bubbleChart", "rare/bubbles", "c:plotArea/c:bubbleChart", null, "PlotArea.Groups[0]!", "BubbleChartGroup"),
        new("5.4.2", "c:doughnutChart", "libreoffice/doughnut", "c:plotArea/c:doughnutChart", null, "PlotArea.Groups[0]!", "DoughnutChartGroup"),
        new("5.4.2", "c:ofPieChart", "rare/ofPie", "c:plotArea/c:ofPieChart", null, "PlotArea.Groups[0]!", "OfPieChartGroup"),
        new("5.4.2", "c:radarChart", "rare/radar", "c:plotArea/c:radarChart", null, "PlotArea.Groups[0]!", "RadarChartGroup"),
        new("5.4.2", "c:scatterChart", "rare/scatter", "c:plotArea/c:scatterChart", null, "PlotArea.Groups[0]!", "ScatterChartGroup"),
        new("5.4.2", "c:stockChart", "libreoffice/stock", "c:plotArea/c:stockChart", null, "PlotArea.Groups[0]!", "StockChartGroup"),
        new("5.4.5", "c:shape@val", "rare/solids", "c:ser/c:shape@val", "pyramidToMax", "Series[0].Shape", "PyramidToMax"),

        // 5.5.2: caches.
        new("5.5.2", "c:multiLvlStrCache", "rare/columns", "c:multiLvlStrCache/c:lvl/c:pt/c:v", "leaf", "Series[0].Categories[0,0].Text", "leaf", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:multiLvlStrCache", "rare/columns", "c:multiLvlStrCache/c:lvl/c:pt/c:v#3", "group", "Series[0].Categories[0,1].Text", "group", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:numCache", "columns", "c:numCache/c:formatCode", "0.000", "Series[0].Values.FormatCode", "0.000", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:pt@idx", "columns", "c:val/c:numRef/c:numCache", "<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"4\"/><c:pt idx=\"3\"><c:v>9</c:v></c:pt></c:numCache>", "Series[0].Values[3].Number", "9", "c:val/c:numRef/c:numCache/c:pt@idx=3", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:strCache", "columns", "c:cat/c:strRef/c:strCache/c:pt/c:v", "Q9", "Series[0].Categories[0].Text", "Q9", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:strCache", "columns", "c:cat/c:strRef/c:strCache/c:pt", null, "Series[0].Categories[0].Kind", "Text"),
        new("5.5.2", "c:strRef", "columns", "c:cat/c:strRef/c:f", "Sheet1!$A$3:$A$4", "Series[0].Categories.Formula", "Sheet1!$A$3:$A$4", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:strRef", "rare/columns", "c:cat/c:multiLvlStrRef", "<c:strRef><c:f>Sheet1!$A$2:$A$3</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt></c:strCache></c:strRef>", "Series[0].Categories.LevelCount", "1", "c:cat/c:strRef/c:f=Sheet1!$A$2:$A$3", Setting: MemberSetting.ReadOnly),
        new("5.5.2", "c:strRef", "columns", "c:cat/c:strRef", null, "Series[0].Categories.IsNumeric", "False"),

        // 5.6.2, 5.7 and 5.8: labels, axes, legend and layout.
        new("5.6.2", "c:dLbls/c:delete@val", "rare/lines", "c:lineChart/c:dLbls", null, "PlotArea.Groups[0].DataLabels.IsDeleted", "True", "c:lineChart/c:dLbls/c:delete@val=1"),
        new("5.6.2", "c:dLbls/c:delete@val", "rare/lines", "c:lineChart/c:dLbls", "<c:dLbls><c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbls>", "PlotArea.Groups[0].DataLabels.IsDeleted", "False"),
        new("5.6.2", "c:dLbl/c:delete@val", "rare/columns", "c:dLbl", null, "Series[0].DataLabels.Labels[0].IsDeleted", "True", "c:dLbl/c:delete@val=1"),
        new("5.6.2", "c:dLbl/c:delete@val", "rare/columns", "c:dLbl", "<c:dLbl><c:idx val=\"0\"/><c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbl>", "Series[0].DataLabels.Labels[0].IsDeleted", "False"),
        new("5.7.1", "c:minorTickMark@val", "rare/columns", "c:valAx/c:minorTickMark@val", "cross", "PlotArea.Axes[1].MinorTickMark", "Cross"),
        new("5.7.1", "c:minorTickMark@val", "rare/columns", "c:valAx/c:minorTickMark@val", "none", "PlotArea.Axes[1].MinorTickMark", "None"),
        new("5.7.1", "c:minorTickMark@val", "rare/columns", "c:valAx/c:minorTickMark@val", "out", "PlotArea.Axes[1].MinorTickMark", "Outside"),
        new("5.7.1", "c:scaling", "rare/columns", "c:valAx/c:scaling/c:max@val", "500", "PlotArea.Axes[1].Scaling.Maximum", "500"),
        new("5.7.1", "c:scaling", "rare/columns", "c:valAx/c:scaling", "<c:scaling><c:orientation val=\"minMax\"/></c:scaling>", "PlotArea.Axes[1].Scaling.LogBase", "-"),
        new("5.7.2", "c:majorTimeUnit@val", "declared", "c:dateAx/c:majorTimeUnit@val", "days", "PlotArea.Axes[0].MajorTimeUnit", "Days"),
        new("5.7.2", "c:majorTimeUnit@val", "declared", "c:dateAx/c:majorTimeUnit@val", "years", "PlotArea.Axes[0].MajorTimeUnit", "Years"),
        new("5.7.2", "c:minorTimeUnit@val", "declared", "c:dateAx/c:minorTimeUnit@val", "days", "PlotArea.Axes[0].MinorTimeUnit", "Days"),
        new("5.7.2", "c:minorTimeUnit@val", "declared", "c:dateAx/c:minorTimeUnit@val", "years", "PlotArea.Axes[0].MinorTimeUnit", "Years"),
        new("5.8.2", "c:legendEntry/c:idx@val", "rare/columns", "c:legendEntry/c:idx@val#2", "4", "Legend.Overrides[1].Index", "4", Setting: MemberSetting.ReadOnly),
        new("5.8.3", "c:wMode@val", "rare/columns", "c:legend/c:layout/c:manualLayout/c:wMode@val", "factor", "Legend.Layout.WidthMode", "Factor"),
        new("5.8.3", "c:hMode@val", "rare/columns", "c:legend/c:layout/c:manualLayout/c:hMode@val", "factor", "Legend.Layout.HeightMode", "Factor"),

        // 5.9: extensions.
        new("5.9", "c15:filteredBarSeries", "rare/columns", "c15:filteredBarSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredBarSeries", "rare/columns", "c15:filteredBarSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredLineSeries", "rare/lines", "c15:filteredLineSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredLineSeries", "rare/lines", "c15:filteredLineSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredAreaSeries", "rare/areas", "c15:filteredAreaSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredAreaSeries", "rare/areas", "c15:filteredAreaSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredPieSeries", "rare/pie", "c15:filteredPieSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredPieSeries", "rare/pie", "c15:filteredPieSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredRadarSeries", "rare/radar", "c15:filteredRadarSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredRadarSeries", "rare/radar", "c15:filteredRadarSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredScatterSeries", "rare/scatter", "c15:filteredScatterSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredScatterSeries", "rare/scatter", "c15:filteredScatterSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredBubbleSeries", "rare/bubbles", "c15:filteredBubbleSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredBubbleSeries", "rare/bubbles", "c15:filteredBubbleSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:filteredSurfaceSeries", "rare/surface", "c15:filteredSurfaceSeries/c15:ser/c:idx@val", "9", "PlotArea.Groups[0].FilteredSeries[0].Index", "9", Setting: MemberSetting.ReadOnly),
        new("5.9", "c15:filteredSurfaceSeries", "rare/surface", "c15:filteredSurfaceSeries/c15:ser", null, "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True"),
        new("5.9", "c15:dlblFieldTable", "extensions", "c15:dlblFieldTable/c15:dlblFTEntry/c15:f", "Sheet1!$D$7", "Series[0].DataLabels.Labels[0].CellFieldList[0].Formula", "Sheet1!$D$7", Setting: MemberSetting.ReadOnly),
        new("5.9", "any element in the c16r2 namespace*", "extensions", "c16r2:formatcode2", "0.00"),

        // 5.10: the style and the colors.
        new("5.10.1", "cs:chartStyle@id", "styles", "cs:chartStyle@id", "227", "StylePart.Id", "227"),
        .. s_styleElements.Select(static element => new MappingCase("5.10.1", "cs:" + element.Name, "styles", "cs:chartStyle/cs:" + element.Name + "/cs:effectRef@idx", "2", "StylePart.Entries[Element=" + element.Member + "].EffectRef.Index", "2", Setting: MemberSetting.ReadOnly)),
        new("5.10.1", "cs:extLst", "styles", "cs:chartStyle/cs:extLst/a:ext/x:kept", "more"),
        new("5.10.2", "cs:bodyPr", "styles", "cs:floor/cs:bodyPr@lIns", "50800", "StylePart.Entries[Element=Floor].Body.InsetLeft", "50800", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:styleClr@val", "styles", "cs:floor/cs:fillRef/cs:styleClr@val", "5", "StylePart.Entries[Element=Floor].FillStyleColor.Index", "5", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:styleClr@val", "styles", "cs:floor/cs:fillRef/cs:styleClr@val", "auto", "StylePart.Entries[Element=Floor].FillStyleColor.Index", "-", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:styleClr@val", "styles", "cs:dataPointLine/cs:lnRef/cs:styleClr@val", "3", "StylePart.Entries[Element=DataPointLine].LineStyleColor.Index", "3", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:styleClr@val", "styles", "cs:floor/cs:effectRef/cs:styleClr@val", "4", "StylePart.Entries[Element=Floor].EffectStyleColor.Index", "4", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:styleClr@val", "styles", "cs:floor/cs:fontRef/cs:styleClr@val", "6", "StylePart.Entries[Element=Floor].FontStyleColor.Index", "6", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "reference @mods: @mods", "styles", "cs:floor/cs:fillRef@mods", null, "StylePart.Entries[Element=Floor].FillStyleColor.IgnoreColorStyleTransforms", "True", "cs:floor/cs:fillRef@mods=ignoreCSTransforms"),
        new("5.10.2", "reference @mods: @mods", "styles", "cs:dataPointLine/cs:lnRef@mods", "ignoreCSTransforms", "StylePart.Entries[Element=DataPointLine].LineStyleColor.IgnoreColorStyleTransforms", "True", Setting: MemberSetting.ReadOnly),
        new("5.10.2", "cs:extLst", "styles", "cs:floor/cs:extLst/a:ext/x:kept", "more"),
        new("5.10.3", "DrawingML color elements*", "styles", "cs:colorStyle/a:schemeClr@val#2", "accent5", "ColorStylePart.Colors[1]", "Scheme accent5", Setting: MemberSetting.ReadOnly),
        new("5.10.3", "DrawingML color elements*", "styles", "cs:colorStyle/a:schemeClr", "<a:srgbClr val=\"102030\"/>", "ColorStylePart.Colors[0]", "Srgb 102030", "cs:colorStyle/a:srgbClr@val=102030", Setting: MemberSetting.ReadOnly),
        new("5.10.3", "cs:extLst", "styles", "cs:colorStyle/cs:extLst/a:ext/x:kept", "more"),

        // 5.11.1: the space and the data of extended charts.
        new("5.11.1", "cx:clrMapOvr", "extended/waterfall", "cx:clrMapOvr@bg1", "dk2", "ColorMapOverride.Background1", "Dark2"),
        new("5.11.1", "cx:extLst", "extended/waterfall", "cx:chartSpace/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.1", "cx:f@dir", "extended/waterfall", "cx:strDim/cx:f@dir", "row"),
        new("5.11.1", "cx:f@dir", "extended/waterfall", "cx:numDim/cx:f", "Sheet1!$B$2:$B$9", "Series[0].Values.Formula", "Sheet1!$B$2:$B$9", Setting: MemberSetting.ReadOnly),
        new("5.11.1", "cx:fmtOvrs/cx:fmtOvr@idx", "extended/waterfall", "cx:fmtOvrs/cx:fmtOvr@idx", "3"),
        new("5.11.1", "cx:lvl@name", "extended/waterfall", "cx:strDim/cx:lvl@name", "Sort"),
        new("5.11.1", "cx:nf", "extended/waterfall", "cx:strDim/cx:nf", "Sheet1!$A$9"),
        new("5.11.1", "cx:printSettings", "extended/waterfall", "cx:printSettings/cx:pageMargins@l", "0.9"),
        new("5.11.1", "cx:pt@idx", "extended/waterfall", "cx:numDim/cx:lvl", "<cx:lvl ptCount=\"4\" formatCode=\"General\"><cx:pt idx=\"3\">7.5</cx:pt></cx:lvl>", "Series[0].Values[3].Number", "7.5", "cx:numDim/cx:lvl/cx:pt@idx=3", Setting: MemberSetting.ReadOnly),
        new("5.11.1", "cx:pt@idx", "extended/waterfall", "cx:strDim/cx:lvl/cx:pt#2", "z", "Series[0].Categories[1].Text", "z", Setting: MemberSetting.ReadOnly),
        new("5.11.1", "cx:spPr", "extended/waterfall", "cx:chartSpace/cx:spPr/a:ln@w", "9525", "Format.Line.Width", "9525"),
        new("5.11.1", "cx:txPr", "extended/waterfall", "cx:chartSpace/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "TextFormat.DefaultRun.Size", "304800"),
        new("5.11.1", "cx:strDim@type cat: cx:strDim@type", "extended/map", "cx:strDim@type", null, "Series[0].Categories[1].Text", "India", "cx:strDim@type=cat"),
        new("5.11.1", "cx:strDim@type cat: cx:strDim@type", "extended/map", "cx:strDim@type", "entityId", "Series[0].EntityIds[1].Text", "India", Setting: MemberSetting.ReadOnly),

        // 5.11.2: the plot area and the series of extended charts.
        new("5.11.2", "cx:dataPt", "extended/waterfall", "cx:series/cx:dataPt@idx", "2", "Series[0].PointFormats[0].Index", "2", Setting: MemberSetting.ReadOnly),
        new("5.11.2", "cx:plotArea/cx:spPr", "extended/waterfall", "cx:plotArea/cx:spPr/a:ln@w", "9525", "PlotArea.Format.Line.Width", "9525"),
        new("5.11.2", "cx:plotAreaRegion/cx:plotSurface/cx:spPr", "extended/waterfall", "cx:plotAreaRegion/cx:plotSurface/cx:spPr/a:ln@w", "9525", "PlotArea.SurfaceFormat.Line.Width", "9525"),
        new("5.11.2", "cx:series/cx:extLst", "extended/waterfall", "cx:series/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.2", "cx:series/cx:spPr", "extended/waterfall", "cx:series/cx:spPr/a:ln@w", "9525", "Series[0].Format.Line.Width", "9525"),
        new("5.11.2", "cx:series@hidden", "extended/waterfall", "cx:series@hidden", "1", "PlotArea.Groups[0].FilteredSeries[0].IsFiltered", "True", Setting: MemberSetting.ReadOnly),
        new("5.11.2", "cx:series@uniqueId", "extended/waterfall", "cx:series@uniqueId", "{00000000-0000-4000-8000-000000000009}", "Series[0].UniqueId", "{00000000-0000-4000-8000-000000000009}", Setting: MemberSetting.ReadOnly),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:valueColorPositions@count", "extended/map", "cx:valueColorPositions", "<cx:valueColorPositions count=\"2\"><cx:min><cx:extremeValue/></cx:min><cx:max><cx:number val=\"8\"/></cx:max></cx:valueColorPositions>", "Series[0].Extended.ValueColors.MidPosition", "-", "cx:valueColorPositions@count=2"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:min", "extended/map", "cx:valueColorPositions/cx:min/cx:number@val", "2.5", "Series[0].Extended.ValueColors.MinPosition.Value", "2.5"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:min", "extended/map", "cx:valueColorPositions/cx:min", "<cx:min><cx:extremeValue/></cx:min>", "Series[0].Extended.ValueColors.MinPosition.Kind", "ExtremeValue"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:max", "extended/map", "cx:valueColorPositions/cx:max/cx:number@val", "2.5", "Series[0].Extended.ValueColors.MaxPosition.Value", "2.5"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:max", "extended/map", "cx:valueColorPositions/cx:max", "<cx:max><cx:extremeValue/></cx:max>", "Series[0].Extended.ValueColors.MaxPosition.Kind", "ExtremeValue"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:mid", "extended/map", "cx:valueColorPositions/cx:mid/cx:percent@val", "55", "Series[0].Extended.ValueColors.MidPosition.Value", "55"),
        new("5.11.2", "cx:valueColorPositions@count (2 or 3): cx:mid", "extended/map", "cx:valueColorPositions/cx:mid", "<cx:mid><cx:number val=\"4\"/></cx:mid>", "Series[0].Extended.ValueColors.MidPosition.Kind", "Number"),

        // 5.11.3: the layout of the chart.
        new("5.11.3", "clusteredColumn with cx:binning, cx:aggregation or neither (automatic binning), no Pareto line: cx:binning", "extended/histogram-width", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Histogram"),
        new("5.11.3", "clusteredColumn with cx:binning, cx:aggregation or neither (automatic binning), no Pareto line: cx:binning", "extended/histogram-width", "cx:series@layoutId", null, "Series[0].Extended!", "HistogramBinning"),
        new("5.11.3", "clusteredColumn with cx:binning, cx:aggregation or neither (automatic binning), no Pareto line: cx:aggregation", "extended/histogram-categories", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Histogram"),
        new("5.11.3", "clusteredColumn with cx:binning, cx:aggregation or neither (automatic binning), no Pareto line: cx:aggregation", "extended/histogram-categories", "cx:series@layoutId", null, "Series[0].Extended!", "HistogramBinning"),
        new("5.11.3", "clusteredColumn and a paretoLine series*", "extended/pareto", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Pareto"),
        new("5.11.3", "clusteredColumn and a paretoLine series*", "extended/pareto", "cx:series@layoutId", null, "Series[0].Extended!", "ParetoSettings"),
        new("5.11.3", "boxWhisker", "extended/box", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "BoxWhisker"),
        new("5.11.3", "boxWhisker", "extended/box", "cx:series@layoutId", null, "Series[0].Extended!", "BoxWhiskerSettings"),
        new("5.11.3", "funnel", "extended/funnel", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Funnel"),
        new("5.11.3", "funnel", "extended/funnel", "cx:series@layoutId", null, "Series[0].Extended!", "FunnelSettings"),
        new("5.11.3", "regionMap", "extended/map", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "RegionMap"),
        new("5.11.3", "regionMap", "extended/map", "cx:series@layoutId", null, "Series[0].Extended!", "RegionMapSettings"),
        new("5.11.3", "sunburst", "extended/sunburst", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Sunburst"),
        new("5.11.3", "sunburst", "extended/sunburst", "cx:series@layoutId", null, "Series[0].Extended!", "SunburstSettings"),
        new("5.11.3", "treemap", "extended/treemap", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Treemap"),
        new("5.11.3", "treemap", "extended/treemap", "cx:series@layoutId", null, "Series[0].Extended!", "TreemapSettings"),
        new("5.11.3", "waterfall", "extended/waterfall", "cx:series@layoutId", null, "PlotArea.Groups[0].Layout", "Waterfall"),
        new("5.11.3", "waterfall", "extended/waterfall", "cx:series@layoutId", null, "Series[0].Extended!", "WaterfallSettings"),
        new("5.11.3", "funnel", "extended/funnel", "cx:catScaling@gapWidth", "0.2", "Series[0].Extended.GapWidth", "20"),
        new("5.11.3", "clusteredColumn and a paretoLine series*", "extended/pareto", "cx:series/cx:spPr/a:ln@w", "9525", "Series[0].Extended.LineFormat.Line.Width", "9525"),
        new("5.11.3", "clusteredColumn and a paretoLine series*", "extended/pareto", "cx:layoutPr/cx:aggregation", "<cx:binning><cx:binCount val=\"6\"/></cx:binning>", "Series[0].Extended.Binning.BinCount", "6", "cx:binning/cx:binCount@val=6"),

        // 5.11.4: the settings of the layouts.
        new("5.11.4", "cx:aggregation", "extended/histogram-width", "cx:layoutPr/cx:binning", "<cx:aggregation/>", "Series[0].Extended.Mode", "ByCategory"),
        new("5.11.4", "cx:binning: cx:binning", "extended/histogram-width", "cx:layoutPr/cx:binning", "<cx:binning/>", "Series[0].Extended.Mode", "Automatic"),
        new("5.11.4", "cx:binning: cx:binning", "extended/histogram-width", "cx:layoutPr/cx:binning", "<cx:binning><cx:binCount val=\"3\"/></cx:binning>", "Series[0].Extended.Mode", "BinCount", Setting: MemberSetting.Refused),
        new("5.11.4", "cx:binning: cx:binning", "extended/histogram-count", "cx:layoutPr/cx:binning", "<cx:binning><cx:binSize val=\"3\"/></cx:binning>", "Series[0].Extended.Mode", "BinWidth", Setting: MemberSetting.Refused),
        new("5.11.4", "cx:binning/cx:binCount", "extended/histogram-count", "cx:binning/cx:binCount@val", "12", "Series[0].Extended.BinCount", "12"),
        new("5.11.4", "cx:binning/cx:binSize", "extended/histogram-width", "cx:binning/cx:binSize@val", "7.25", "Series[0].Extended.BinWidth", "7.25"),
        new("5.11.4", "cx:binning@intervalClosed", "extended/histogram-width", "cx:binning@intervalClosed", "l", "Series[0].Extended.Closure", "Left"),
        new("5.11.4", "cx:binning@intervalClosed", "extended/histogram-count", "cx:binning@intervalClosed", "r", "Series[0].Extended.Closure", "Right"),
        new("5.11.4", "cx:binning@underflow", "extended/histogram-width", "cx:binning@underflow", "3.5", "Series[0].Extended.Underflow.Value", "3.5"),
        new("5.11.4", "cx:binning@underflow", "extended/histogram-width", "cx:binning@underflow", "auto", "Series[0].Extended.Underflow.Kind", "Automatic"),
        new("5.11.4", "cx:binning@overflow", "extended/histogram-width", "cx:binning@overflow", "40", "Series[0].Extended.Overflow.Value", "40", Setting: MemberSetting.Half),
        new("5.11.4", "cx:binning@overflow", "extended/histogram-width", "cx:binning@overflow", "40", "Series[0].Extended.Overflow.Kind", "Value", Setting: MemberSetting.Half),
        new("5.11.4", "cx:layoutPr/cx:extLst", "extended/waterfall", "cx:layoutPr/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.4", "cx:parentLabelLayout@val", "extended/treemap", "cx:parentLabelLayout@val", "none", "Series[0].Extended.ParentLabelLayout", "None"),
        new("5.11.4", "cx:parentLabelLayout@val", "extended/treemap", "cx:parentLabelLayout@val", "banner", "Series[0].Extended.ParentLabelLayout", "Banner"),
        new("5.11.4", "cx:statistics@quartileMethod", "extended/box", "cx:statistics@quartileMethod", "inclusive", "Series[0].Extended.QuartileMethod", "Inclusive"),
        new("5.11.4", "cx:visibility@connectorLines", "extended/waterfall", "cx:layoutPr/cx:visibility@connectorLines", "0", "Series[0].Extended.ShowConnectorLines", "False"),
        new("5.11.4", "cx:visibility@meanLine", "extended/box", "cx:visibility@meanLine", "1", "Series[0].Extended.ShowMeanLine", "True"),
        new("5.11.4", "cx:visibility@meanMarker", "extended/box", "cx:visibility@meanMarker", "0", "Series[0].Extended.ShowMeanMarkers", "False"),
        new("5.11.4", "cx:visibility@outliers", "extended/box", "cx:visibility@outliers", "0", "Series[0].Extended.ShowOutliers", "False"),

        // 5.11.5: the axes of extended charts.
        new("5.11.5", "cx:axis/cx:extLst", "extended/waterfall", "cx:axis/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.5", "cx:axis@hidden", "extended/waterfall", "cx:axis@hidden#2", "1", "PlotArea.Axes[1].IsHidden", "True"),
        new("5.11.5", "cx:axis@id", "extended/pareto", "cx:axis@id#2", null, "PlotArea.Axes[1].Id", "1", "cx:axis@id#2=1"),
        new("5.11.5", "cx:axis@id", "extended/waterfall", "cx:axis@id#2", "7", "PlotArea.Axes[1].Id", "7", Setting: MemberSetting.ReadOnly),
        new("5.11.5", "cx:minorGridlines", "extended/waterfall", "cx:minorGridlines/cx:spPr/a:ln@w", "9525", "PlotArea.Axes[1].MinorGridlines.Format.Line.Width", "9525"),
        new("5.11.5", "cx:minorGridlines", "extended/waterfall", "cx:axis/cx:minorGridlines", "", "PlotArea.Axes[1].MinorGridlines", "-", Setting: MemberSetting.ReadOnly),
        new("5.11.5", "cx:majorTickMarks@type", "extended/waterfall", "cx:majorTickMarks@type", "cross", "PlotArea.Axes[1].MajorTickMark", "Cross"),
        new("5.11.5", "cx:majorTickMarks@type", "extended/waterfall", "cx:majorTickMarks@type", "none", "PlotArea.Axes[1].MajorTickMark", "None"),
        new("5.11.5", "cx:majorTickMarks@type", "extended/waterfall", "cx:majorTickMarks@type", "in", "PlotArea.Axes[1].MajorTickMark", "Inside"),
        new("5.11.5", "cx:minorTickMarks@type", "extended/waterfall", "cx:minorTickMarks@type", "cross", "PlotArea.Axes[1].MinorTickMark", "Cross"),
        new("5.11.5", "cx:minorTickMarks@type", "extended/waterfall", "cx:minorTickMarks@type", "none", "PlotArea.Axes[1].MinorTickMark", "None"),
        new("5.11.5", "cx:minorTickMarks@type", "extended/waterfall", "cx:minorTickMarks@type", "out", "PlotArea.Axes[1].MinorTickMark", "Outside"),
        new("5.11.5", "cx:numFmt@formatCode", "extended/waterfall", "cx:axis/cx:numFmt@formatCode", "#,##0", "PlotArea.Axes[1].NumberFormat.FormatCode", "#,##0"),
        new("5.11.5", "cx:numFmt@sourceLinked", "extended/waterfall", "cx:axis/cx:numFmt@sourceLinked", "1", "PlotArea.Axes[1].NumberFormat.SourceLinked", "True"),
        new("5.11.5", "cx:spPr", "extended/waterfall", "cx:axis/cx:spPr/a:ln@w", "9525", "PlotArea.Axes[1].Format.Line.Width", "9525"),
        new("5.11.5", "cx:txPr", "extended/waterfall", "cx:axis/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "PlotArea.Axes[1].TextFormat.DefaultRun.Size", "304800"),
        new("5.11.5", "cx:title", "extended/waterfall", "cx:axis/cx:title/cx:tx/cx:rich/a:p/a:r/a:t", "Money", "PlotArea.Axes[1].Title.Text.PlainText", "Money", Setting: MemberSetting.ReadOnly),
        new("5.11.5", "cx:title", "extended/waterfall", "cx:axis/cx:title/cx:spPr/a:ln@w", "9525", "PlotArea.Axes[1].Title.Format.Line.Width", "9525"),
        new("5.11.5", "cx:title", "extended/waterfall", "cx:axis/cx:title/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "PlotArea.Axes[1].Title.TextFormat.DefaultRun.Size", "304800"),
        new("5.11.5", "cx:units/cx:unitsLabel", "extended/waterfall", "cx:units/cx:unitsLabel/cx:tx/cx:txData/cx:v", "Times 100", "PlotArea.Axes[1].DisplayUnits.Label.Text.PlainText", "Times 100", Setting: MemberSetting.ReadOnly),
        new("5.11.5", "cx:units/cx:unitsLabel", "extended/waterfall", "cx:units/cx:unitsLabel/cx:spPr/a:ln@w", "9525", "PlotArea.Axes[1].DisplayUnits.Label.Format.Line.Width", "9525"),
        new("5.11.5", "cx:units/cx:unitsLabel", "extended/waterfall", "cx:units/cx:unitsLabel", "", "PlotArea.Axes[1].DisplayUnits.ShowLabel", "False"),
        new("5.11.5", "cx:valScaling@majorUnit", "extended/waterfall", "cx:valScaling@majorUnit", "0.5", "PlotArea.Axes[1].MajorUnit", "0.5"),
        new("5.11.5", "cx:valScaling@majorUnit", "extended/waterfall", "cx:valScaling@majorUnit", "auto", "PlotArea.Axes[1].MajorUnit", "-"),
        new("5.11.5", "cx:valScaling@minorUnit", "extended/waterfall", "cx:valScaling@minorUnit", "0.5", "PlotArea.Axes[1].MinorUnit", "0.5"),
        new("5.11.5", "cx:valScaling@minorUnit", "extended/waterfall", "cx:valScaling@minorUnit", "auto", "PlotArea.Axes[1].MinorUnit", "-"),
        new("5.11.5", "cx:valScaling@min", "extended/waterfall", "cx:valScaling@min", "0.5", "PlotArea.Axes[1].Scaling.Minimum", "0.5"),
        new("5.11.5", "cx:valScaling@min", "extended/waterfall", "cx:valScaling@min", "auto", "PlotArea.Axes[1].Scaling.Minimum", "-"),

        // 5.11.6: title, legend, labels and points of extended charts.
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:dataLabels/cx:dataLabel@idx", "extended/waterfall", "cx:dataLabels/cx:dataLabel@idx", "1", "Series[0].DataLabels.Labels[0].Index", "1", Setting: MemberSetting.ReadOnly),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: @pos", "extended/waterfall", "cx:dataLabels/cx:dataLabel@pos", "ctr", "Series[0].DataLabels.Labels[Index=0].Position", "Center", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:numFmt", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:numFmt@formatCode", "0.000", "Series[0].DataLabels.Labels[Index=0].NumberFormat.FormatCode", "0.000"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:spPr", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:spPr/a:ln@w", "9525", "Series[0].DataLabels.Labels[Index=0].Format.Line.Width", "9525"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:txPr", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "Series[0].DataLabels.Labels[Index=0].TextFormat.DefaultRun.Size", "304800"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:visibility", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:visibility@seriesName", "1", "Series[0].DataLabels.Labels[Index=0].ShowSeriesName", "True"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:visibility", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:visibility@categoryName", "1", "Series[0].DataLabels.Labels[Index=0].ShowCategoryName", "True"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:visibility", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:visibility@value", "0", "Series[0].DataLabels.Labels[Index=0].ShowValue", "False"),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:separator", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:separator", " | ", "Series[0].DataLabels.Labels[Index=0].Separator", " | "),
        new("5.11.6", "cx:dataLabels/cx:dataLabel@idx: cx:extLst", "extended/waterfall", "cx:dataLabels/cx:dataLabel/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.6", "cx:dataLabels/cx:dataLabelHidden@idx", "extended/waterfall", "cx:dataLabels/cx:dataLabelHidden@idx", "1", "Series[0].DataLabels.Labels[Index=1].IsDeleted", "True", Setting: MemberSetting.ReadOnly),
        new("5.11.6", "cx:dataLabels/cx:numFmt", "extended/waterfall", "cx:dataLabels/cx:numFmt@formatCode", "0.000", "Series[0].DataLabels.NumberFormat.FormatCode", "0.000"),
        new("5.11.6", "cx:dataLabels/cx:separator", "extended/waterfall", "cx:dataLabels/cx:separator", " | ", "Series[0].DataLabels.Separator", " | "),
        new("5.11.6", "cx:dataLabels/cx:spPr: cx:dataLabels/cx:spPr", "extended/waterfall", "cx:dataLabels/cx:spPr/a:ln@w", "9525", "Series[0].DataLabels.Format.Line.Width", "9525"),
        new("5.11.6", "cx:dataLabels/cx:spPr: cx:txPr", "extended/waterfall", "cx:dataLabels/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "Series[0].DataLabels.TextFormat.DefaultRun.Size", "304800"),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "ctr", "Series[0].DataLabels.Position", "Center", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "inBase", "Series[0].DataLabels.Position", "InsideBase", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "inEnd", "Series[0].DataLabels.Position", "InsideEnd", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "l", "Series[0].DataLabels.Position", "Left", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "r", "Series[0].DataLabels.Position", "Right", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "t", "Series[0].DataLabels.Position", "Top", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "b", "Series[0].DataLabels.Position", "Bottom", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataLabels@pos", "extended/waterfall", "cx:dataLabels@pos", "bestFit", "Series[0].DataLabels.Position", "BestFit", Setting: MemberSetting.Refused),
        new("5.11.6", "cx:dataPt@idx: cx:dataPt@idx", "extended/waterfall", "cx:dataPt@idx", "0", "Series[0].PointFormats[0].Index", "0", Setting: MemberSetting.ReadOnly),
        new("5.11.6", "cx:dataPt@idx: cx:spPr", "extended/waterfall", "cx:dataPt/cx:spPr/a:ln@w", "9525", "Series[0].PointFormats[0].Format.Line.Width", "9525"),
        new("5.11.6", "cx:dataPt@idx: cx:extLst", "extended/waterfall", "cx:dataPt/cx:extLst/cx:ext/x:kept", "more"),
        new("5.11.6", "cx:legend/cx:spPr: cx:legend/cx:spPr", "extended/waterfall", "cx:legend/cx:spPr/a:ln@w", "9525", "Legend.Format.Line.Width", "9525"),
        new("5.11.6", "cx:legend/cx:spPr: cx:txPr", "extended/waterfall", "cx:legend/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "Legend.TextFormat.DefaultRun.Size", "304800"),
        new("5.11.6", "cx:legend@align", "extended/waterfall", "cx:legend@align", "ctr", "Legend.SideAlignment", "Center"),
        new("5.11.6", "cx:legend@align", "extended/waterfall", "cx:legend@align", "max", "Legend.SideAlignment", "Maximum"),
        new("5.11.6", "cx:title@align", "extended/waterfall", "cx:chart/cx:title@align", "min", "Title.SideAlignment", "Minimum"),
        new("5.11.6", "cx:title@align", "extended/waterfall", "cx:chart/cx:title@align", "max", "Title.SideAlignment", "Maximum"),
        new("5.11.6", "cx:legend@pos", "extended/waterfall", "cx:legend@pos", "l", "Legend.Position", "Left"),
        new("5.11.6", "cx:legend@pos", "extended/waterfall", "cx:legend@pos", "t", "Legend.Position", "Top"),
        new("5.11.6", "cx:legend@pos", "extended/waterfall", "cx:legend@pos", "b", "Legend.Position", "Bottom"),
        new("5.11.6", "cx:title@pos", "extended/waterfall", "cx:chart/cx:title@pos", "l", "Title.SidePosition", "Left"),
        new("5.11.6", "cx:title@pos", "extended/waterfall", "cx:chart/cx:title@pos", "r", "Title.SidePosition", "Right"),
        new("5.11.6", "cx:title@pos", "extended/waterfall", "cx:chart/cx:title@pos", "b", "Title.SidePosition", "Bottom"),
        new("5.11.6", "cx:legend@overlay", "extended/waterfall", "cx:legend@overlay", "1", "Legend.Overlay", "True"),
        new("5.11.6", "cx:title@overlay", "extended/waterfall", "cx:chart/cx:title@overlay", "1", "Title.Overlay", "True"),
        new("5.11.6", "cx:title/cx:tx: cx:title/cx:tx", "extended/waterfall", "cx:chart/cx:title/cx:tx/cx:rich/a:p/a:r/a:t", "Money", "Title.Text.PlainText", "Money", Setting: MemberSetting.ReadOnly),
        new("5.11.6", "cx:title/cx:tx: cx:spPr", "extended/waterfall", "cx:chart/cx:title/cx:spPr/a:ln@w", "9525", "Title.Format.Line.Width", "9525"),
        new("5.11.6", "cx:title/cx:tx: cx:txPr", "extended/waterfall", "cx:chart/cx:title/cx:txPr/a:p/a:pPr/a:defRPr@sz", "2400", "Title.TextFormat.DefaultRun.Size", "304800"),
        new("5.11.6", "cx:title/cx:tx: cx:extLst", "extended/waterfall", "cx:chart/cx:title/cx:extLst/cx:ext/x:kept", "more"),

        // 5.12.1: the drawing of a chart.
        new("5.12.1", "c:userShapes", "user-shapes", "c:userShapes", null, "UserShapes.Shapes.Count", "6"),
        new("5.12.1", "c:userShapes", "user-shapes", "cdr:relSizeAnchor", "", "UserShapes.Shapes.Count", "5", "cdr:relSizeAnchor/cdr:grpSp/cdr:nvGrpSpPr/cdr:cNvPr@name=Group", Setting: MemberSetting.ReadOnly),
        new("5.12.1", "cdr:relSizeAnchor", "user-shapes", "cdr:relSizeAnchor", null, "UserShapes.Anchors[0].Kind", "RelativeSize"),
        new("5.12.1", "cdr:absSizeAnchor", "user-shapes", "cdr:absSizeAnchor", null, "UserShapes.Anchors[1].Kind", "AbsoluteSize"),
        new("5.12.1", "cdr:sp: cdr:sp", "user-shapes", "cdr:relSizeAnchor/cdr:sp", null, "UserShapes.Shapes[0]!", "VectorShape"),
        new("5.12.1", "cdr:sp: cdr:sp", "user-shapes", "cdr:relSizeAnchor/cdr:sp/cdr:nvSpPr/cdr:cNvPr@name", "Renamed", "UserShapes.Shapes[0].Name", "Renamed"),
        new("5.12.1", "cdr:grpSp", "user-shapes", "cdr:relSizeAnchor/cdr:grpSp", null, "UserShapes.Shapes[2]!", "ShapeGroup"),
        new("5.12.1", "cdr:grpSp", "user-shapes", "cdr:relSizeAnchor/cdr:grpSp/cdr:nvGrpSpPr/cdr:cNvPr@name", "Renamed", "UserShapes.Shapes[2].Name", "Renamed"),
        new("5.12.1", "cdr:cxnSp", "user-shapes", "cdr:relSizeAnchor/cdr:cxnSp", null, "UserShapes.Shapes[3]!", "Connector"),
        new("5.12.1", "cdr:cxnSp", "user-shapes", "cdr:relSizeAnchor/cdr:cxnSp/cdr:nvCxnSpPr/cdr:cNvPr@name", "Renamed", "UserShapes.Shapes[3].Name", "Renamed"),
        new("5.12.1", "cdr:pic", "user-shapes", "cdr:relSizeAnchor/cdr:pic", null, "UserShapes.Shapes[4]!", "PictureShape"),
        new("5.12.1", "cdr:pic", "user-shapes", "cdr:relSizeAnchor/cdr:pic/cdr:nvPicPr/cdr:cNvPr@name", "Renamed", "UserShapes.Shapes[4].Name", "Renamed"),
        new("5.12.1", "cdr:graphicFrame", "user-shapes", "cdr:relSizeAnchor/cdr:graphicFrame", null, "UserShapes.Shapes[5]!", "Table"),
        new("5.12.1", "cdr:graphicFrame", "user-shapes", "cdr:relSizeAnchor/cdr:graphicFrame/cdr:nvGraphicFramePr/cdr:cNvPr@name", "Renamed", "UserShapes.Shapes[5].Name", "Renamed"),
        new("5.12.1", "cdr:ext@cx", "user-shapes", "cdr:absSizeAnchor/cdr:ext@cx", "700000", "UserShapes.Anchors[1].Width", "700000"),
        new("5.12.1", "cdr:ext@cy", "user-shapes", "cdr:absSizeAnchor/cdr:ext@cy", "700000", "UserShapes.Anchors[1].Height", "700000"),
        new("5.12.1", "cdr:from/cdr:x", "user-shapes", "cdr:relSizeAnchor/cdr:from/cdr:x", "0.25", "UserShapes.Anchors[0].FromX", "0.25"),
        new("5.12.1", "cdr:from/cdr:y", "user-shapes", "cdr:relSizeAnchor/cdr:from/cdr:y", "0.25", "UserShapes.Anchors[0].FromY", "0.25"),
        new("5.12.1", "cdr:to/cdr:x", "user-shapes", "cdr:relSizeAnchor/cdr:to/cdr:x", "0.25", "UserShapes.Anchors[0].ToX", "0.25"),
        new("5.12.1", "cdr:to/cdr:y", "user-shapes", "cdr:relSizeAnchor/cdr:to/cdr:y", "0.25", "UserShapes.Anchors[0].ToY", "0.25"),
        new("5.12.1", "cdr:sp@macro: @fLocksText", "user-shapes", "cdr:sp@fLocksText", "0"),
        new("5.12.1", "cdr:sp@macro: @fPublished", "user-shapes", "cdr:sp@fPublished", "1"),
        new("5.12.1", "other children of an anchor", "user-shapes", "cdr:relSizeAnchor", "+<x:kept>more</x:kept>", null, null, "cdr:relSizeAnchor/x:kept=more"),
    ];
}
