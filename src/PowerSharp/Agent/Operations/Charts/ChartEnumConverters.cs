// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Operations.Charts;

internal sealed class ChartAxisGroupConverter() : EnumNameConverter<AxisGroup>(JsonNamingPolicy.CamelCase);

internal sealed class ChartLegendPositionConverter() : EnumNameConverter<LegendPosition>(JsonNamingPolicy.CamelCase);

internal sealed class ChartDataLabelPositionConverter() : EnumNameConverter<DataLabelPosition>(JsonNamingPolicy.CamelCase);

internal sealed class ChartTickLabelPositionConverter() : EnumNameConverter<TickLabelPosition>(JsonNamingPolicy.CamelCase);

internal sealed class ChartTickMarkConverter() : EnumNameConverter<TickMark>(JsonNamingPolicy.CamelCase);

internal sealed class ChartTimeUnitConverter() : EnumNameConverter<TimeUnit>(JsonNamingPolicy.CamelCase);

internal sealed class ChartCrossBetweenConverter() : EnumNameConverter<CrossBetween>(JsonNamingPolicy.CamelCase);

internal sealed class ChartLabelAlignmentConverter() : EnumNameConverter<LabelAlignment>(JsonNamingPolicy.CamelCase);

internal sealed class ChartAxisPositionConverter() : EnumNameConverter<AxisPosition>(JsonNamingPolicy.CamelCase);

internal sealed class ChartMarkerSymbolConverter() : EnumNameConverter<MarkerSymbol>(JsonNamingPolicy.CamelCase);

internal sealed class ChartBarShapeConverter() : EnumNameConverter<BarShape>(JsonNamingPolicy.CamelCase);

internal sealed class ChartTrendlineTypeConverter() : EnumNameConverter<TrendlineKind>(JsonNamingPolicy.CamelCase);

internal sealed class ChartErrorBarDirectionConverter() : EnumNameConverter<ErrorBarDirection>(JsonNamingPolicy.CamelCase);

internal sealed class ChartErrorBarTypeConverter() : EnumNameConverter<ErrorBarSides>(JsonNamingPolicy.CamelCase);

internal sealed class ChartErrorBarValueTypeConverter() : EnumNameConverter<ErrorAmountKind>(JsonNamingPolicy.CamelCase);

internal sealed class ChartBlanksDisplayConverter() : EnumNameConverter<BlanksDisplay>(JsonNamingPolicy.CamelCase);

internal sealed class ChartBubbleSizeConverter() : EnumNameConverter<BubbleSizeRepresents>(JsonNamingPolicy.CamelCase);

internal sealed class ChartRadarStyleConverter() : EnumNameConverter<RadarStyle>(JsonNamingPolicy.CamelCase);

internal sealed class ChartScatterStyleConverter() : EnumNameConverter<ScatterStyle>(JsonNamingPolicy.CamelCase);

internal sealed class ChartOfPieTypeConverter() : EnumNameConverter<OfPieType>(JsonNamingPolicy.CamelCase);

internal sealed class ChartOfPieSplitConverter() : EnumNameConverter<OfPieSplitType>(JsonNamingPolicy.CamelCase);

internal sealed class ChartSeriesMatchConverter() : EnumNameConverter<ChartSeriesMatch>(JsonNamingPolicy.CamelCase);

internal sealed class ChartBinModeConverter() : EnumNameConverter<HistogramBinMode>(JsonNamingPolicy.CamelCase);

internal sealed class ChartBinClosureConverter() : EnumNameConverter<BinIntervalClosure>(JsonNamingPolicy.CamelCase);

internal sealed class ChartQuartileConverter() : EnumNameConverter<QuartileMethod>(JsonNamingPolicy.CamelCase);

internal sealed class ChartParentLabelConverter() : EnumNameConverter<ParentLabelLayout>(JsonNamingPolicy.CamelCase);

internal sealed class ChartRegionLabelConverter() : EnumNameConverter<RegionLabelLayout>(JsonNamingPolicy.CamelCase);

internal sealed class ChartProjectionConverter() : EnumNameConverter<RegionMapProjection>(JsonNamingPolicy.CamelCase);

internal sealed class ChartMapAreaConverter() : EnumNameConverter<RegionMapArea>(JsonNamingPolicy.CamelCase);

internal sealed class ChartPictureFormatConverter() : EnumNameConverter<PictureFormat>(JsonNamingPolicy.CamelCase);

internal sealed class ChartSidePositionConverter() : EnumNameConverter<ChartSidePosition>(JsonNamingPolicy.CamelCase);

internal sealed class ChartSideAlignmentConverter() : EnumNameConverter<ChartSideAlignment>(JsonNamingPolicy.CamelCase);

internal sealed class ChartColorScalePositionKindConverter() : EnumNameConverter<ColorScalePositionKind>(JsonNamingPolicy.CamelCase);
