// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>What an element of a chart inherits from, and what its automatic format is (spec 16 section 6.1).</summary>
internal static class ChartInheritanceChains
{
    /// <summary>Makes the query of a declared format: the format itself, those that it inherits from, and the automatic one.</summary>
    internal static FormatQuery QueryOf(ChartElementFormat format)
    {
        var owner = format.Parent as ChartElement;
        var appearance = ChartAppearance.Of(format.ChartOrNull);
        switch (owner)
        {
            case DataSeries series:
                return Query(format, null, null, DataFormat(appearance, series.GroupOrNull, AutomaticColorResolver.SeriesColor(appearance, series)));
            case DataPointFormat { Parent: DataSeries series } point:
                return PointQuery(appearance, series, point.Index, format);
            case Marker { Parent: DataSeries series }:
                return Query(format, null, null, MarkerFormat(appearance, AutomaticColorResolver.SeriesColor(appearance, series)));
            case Marker { Parent: DataPointFormat { Parent: DataSeries series } point }:
                return Query(format, series.Marker?.Format, null, MarkerFormat(appearance, AutomaticColorResolver.PointColor(appearance, series, point.Index)));
            case HierarchyLevelFormat { Parent: DataSeries series } level:
                return Query(format, series.PointFormatList.Find(level.PointIndex)?.Format, series.Format, LevelFormat(appearance, series, level));
            case PointLabel { Parent: DataLabelSettings settings }:
                return Query(format, settings.Format, GroupLabels(settings)?.Format, default);
            case DataLabelSettings settings:
                return Query(format, GroupLabels(settings)?.Format, null, default);
            case BandFormat band:
                return Query(format, null, null, AutomaticChartFormatting.FilledData(appearance.Style, AutomaticColorResolver.BandColor(appearance, band.Index, band.Index + 1), appearance.Theme));
            default:
                return Query(format, null, null, AutomaticChartFormatting.Structure(RoleOf(format, owner), appearance.Style, appearance.Theme, appearance.IsOffice2007));
        }
    }

    /// <summary>Makes the query of a point, which may have no format of its own.</summary>
    internal static FormatQuery PointQuery(ChartAppearance appearance, DataSeries series, int point, ChartElementFormat? own)
    {
        return Query(own, series.Format, null, DataFormat(appearance, series.GroupOrNull, AutomaticColorResolver.PointColor(appearance, series, point)));
    }

    /// <summary>Makes the query of an inverted negative point. The inversion replaces the fill of the series, and the line of the series stays.</summary>
    internal static (FormatQuery Fill, FormatQuery Line) InvertedQueries(ChartAppearance appearance, DataSeries series, int point, ChartElementFormat? own)
    {
        ColorSpec color = AutomaticColorResolver.PointColor(appearance, series, point);
        AutomaticFormat inverted = AutomaticChartFormatting.Inverted(appearance.Style, color, series.InvertedFillColor, appearance.Theme);
        return (Query(own, null, null, inverted), Query(own, series.Format, null, inverted));
    }

    internal static AutomaticFormat DataFormat(ChartAppearance appearance, ChartGroup? group, ColorSpec color)
    {
        return AutomaticColorResolver.IsDrawnAsLines(group)
            ? AutomaticChartFormatting.LineData(appearance.Style, color, appearance.Theme)
            : AutomaticChartFormatting.FilledData(appearance.Style, color, appearance.Theme);
    }

    internal static AutomaticFormat MarkerFormat(ChartAppearance appearance, ColorSpec color)
    {
        return AutomaticChartFormatting.Marker(appearance.Style, color, appearance.Theme);
    }

    internal static FormatQuery Query(ChartElementFormat? own, ChartElementFormat? parent, ChartElementFormat? next, AutomaticFormat automatic)
    {
        return FormatQuery.OfStyle(own?.Shape, parent?.Shape, null, automatic.Fill, automatic.Line, automatic.Effect, next?.Shape);
    }

    /// <summary>Gets the text format of an element and those that it inherits from, without the chart space.</summary>
    internal static (ChartTextAppearance? Own, ChartTextAppearance? Parent, ChartTextAppearance? Next) TextFormatsOf(ChartElement? element)
    {
        return element switch
        {
            Chart chart => (chart.TextFormat, null, null),
            ChartAxis axis => (axis.TextFormat, null, null),
            ChartHeading title => (title.TextFormat, null, null),
            Legend legend => (legend.TextFormat, null, null),
            LegendEntry entry => (entry.TextFormat, (entry.Parent as Legend)?.TextFormat, null),
            PointLabel { Parent: DataLabelSettings settings } label => (label.TextFormat, settings.TextFormat, GroupLabels(settings)?.TextFormat),
            DataLabelSettings settings => (settings.TextFormat, GroupLabels(settings)?.TextFormat, null),
            DataLabelProperties label => (label.TextFormat, null, null),
            TrendlineLabel label => (label.TextFormat, null, null),
            ChartDataTable table => (table.TextFormat, null, null),
            _ => default,
        };
    }

    internal static ChartTextRole TextRoleOf(ChartElement? element)
    {
        return element is not ChartHeading ? ChartTextRole.Other : element.Parent is Chart ? ChartTextRole.ChartHeading : ChartTextRole.AxisTitle;
    }

    /// <summary>Gets the labels of the group of a series, when the series has settings of its own.</summary>
    internal static DataLabelSettings? GroupLabels(DataLabelSettings settings)
    {
        return (settings.Parent as DataSeries)?.GroupOrNull?.DataLabels;
    }

    private static AutomaticFormat LevelFormat(ChartAppearance appearance, DataSeries series, HierarchyLevelFormat level)
    {
        ColorSpec color = AutomaticColorResolver.PointColor(appearance, series, level.PointIndex);
        ExtendedChartLayout layout = (series.GroupOrNull as ExtendedChartGroup)?.Layout ?? ExtendedChartLayout.Treemap;
        return AutomaticChartFormatting.FilledData(appearance.Style, AutomaticColorResolver.LevelColor(layout, color, level.Level), appearance.Theme);
    }

    private static ChartFormatRole RoleOf(ChartElementFormat format, ChartElement? owner)
    {
        switch (owner)
        {
            case Chart:
                return ChartFormatRole.ChartArea;
            case PlotArea plotArea:
                return ReferenceEquals(plotArea.SurfaceFormat, format) ? ChartFormatRole.None : ChartFormatRole.PlotArea;
            case ChartSurface { Parent: Chart chart } surface:
                return ReferenceEquals(chart.Floor, surface) ? ChartFormatRole.Floor : ChartFormatRole.Wall;
            case ChartAxis:
                return ChartFormatRole.Axis;
            case ChartLines { Parent: ChartAxis axis } lines:
                return ReferenceEquals(axis.MajorGridlines, lines) ? ChartFormatRole.MajorGridlines : ChartFormatRole.MinorGridlines;
            case UpDownBars bars:
                return ReferenceEquals(bars.UpBars, format) ? ChartFormatRole.UpBars : ChartFormatRole.DownBars;
            case ChartLines or Trendline or ErrorBars:
                return ChartFormatRole.Lines;
            case ChartDataTable:
                return ChartFormatRole.DataTable;
            default:
                return ChartFormatRole.None;
        }
    }
}