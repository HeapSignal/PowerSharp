// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Charts;

/// <summary>Derives the type of a series and of a chart from its elements (spec 16 section 6.4).</summary>
internal static class ChartTypeDeriver
{
    private static readonly EffectiveGroup<Chart, ChartVariant> s_charts = new("ChartVariant", Derive);
    private static readonly EffectiveGroup<DataSeries, ChartVariant> s_series = new("ChartSeriesType", Derive);

    public static ChartVariant GetType(Chart chart)
    {
        return s_charts.Get(chart);
    }

    public static ChartVariant GetType(DataSeries series)
    {
        return s_series.Get(series);
    }

    private static ChartVariant Derive(Chart chart)
    {
        IReadOnlyList<DataSeries> series = chart.Series;
        if (series.Count == 0)
        {
            return ChartVariant.Unknown;
        }

        ChartVariant type = GetType(series[0]);
        bool isBar3DOnly = true;
        bool isMixed = false;
        foreach (DataSeries item in series)
        {
            isBar3DOnly &= item.Group.Kind == ChartGroupKind.Bar3D;
            isMixed |= GetType(item) != type;
        }

        // Shapes that differ within a 3D bar group have no preset.
        return !isMixed ? type : isBar3DOnly && chart.PlotArea.Groups.Count == 1 ? ChartVariant.Unknown : ChartVariant.Combination;
    }

    private static ChartVariant Derive(DataSeries series)
    {
        return series.GroupOrNull switch
        {
            BarChartGroup { Is3D: false } bar => GetVolumeStock(bar) ?? GetBar(bar),
            BarChartGroup bar => GetBar3D(bar, series.Shape ?? bar.Shape),
            LineChartGroup { Is3D: true } line => line.Grouping == LineGrouping.Standard ? ChartVariant.Line3D : ChartVariant.Unknown,
            LineChartGroup line => (HasMarkers(series) ? ChartVariant.LineWithMarkers : ChartVariant.Line) + (int)line.Grouping,
            AreaChartGroup area => (area.Is3D ? ChartVariant.Area3D : ChartVariant.Area) + (int)area.Grouping,
            PieChartGroup pie => series.Explosion > 0 ? pie.Is3D ? ChartVariant.ExplodedPie3D : ChartVariant.ExplodedPie : pie.Is3D ? ChartVariant.Pie3D : ChartVariant.Pie,
            DoughnutChartGroup => series.Explosion > 0 ? ChartVariant.ExplodedDoughnut : ChartVariant.Doughnut,
            OfPieChartGroup ofPie => ofPie.OfPieType == OfPieType.Pie ? ChartVariant.PieOfPie : ChartVariant.BarOfPie,
            RadarChartGroup radar => radar.Style == RadarStyle.Filled ? ChartVariant.FilledRadar : HasMarkers(series) ? ChartVariant.RadarWithMarkers : ChartVariant.Radar,
            ScatterChartGroup => GetScatter(series),
            StockChartGroup stock => GetVolumeStock(stock) ?? GetStock(stock),
            SurfaceChartGroup surface => surface.Is3D
                ? surface.Wireframe ? ChartVariant.WireframeSurface3D : ChartVariant.Surface3D
                : surface.Wireframe ? ChartVariant.WireframeContour : ChartVariant.Contour,
            BubbleChartGroup bubble => bubble.Bubble3D || series.Bubble3D ? ChartVariant.BubbleWith3D : ChartVariant.Bubble,
            ExtendedChartGroup extended => GetType(extended.Layout),
            _ => ChartVariant.Unknown,
        };
    }

    private static ChartVariant GetBar(BarChartGroup bar)
    {
        ChartVariant first = bar.Direction == BarDirection.Column ? ChartVariant.ClusteredColumn : ChartVariant.ClusteredBar;

        // A 2D group that says standard is drawn as clustered.
        return bar.Grouping == BarGrouping.Standard ? first : first + (int)bar.Grouping;
    }

    private static ChartVariant GetBar3D(BarChartGroup bar, BarShape shape)
    {
        bool isColumn = bar.Direction == BarDirection.Column;
        if (!isColumn && bar.Grouping == BarGrouping.Standard)
        {
            return ChartVariant.Unknown;
        }

        ChartVariant first = shape switch
        {
            BarShape.Cylinder => isColumn ? ChartVariant.ClusteredCylinder : ChartVariant.ClusteredHorizontalCylinder,
            BarShape.Cone or BarShape.ConeToMax => isColumn ? ChartVariant.ClusteredCone : ChartVariant.ClusteredHorizontalCone,
            BarShape.Pyramid or BarShape.PyramidToMax => isColumn ? ChartVariant.ClusteredPyramid : ChartVariant.ClusteredHorizontalPyramid,
            _ => isColumn ? ChartVariant.ClusteredColumn3D : ChartVariant.ClusteredBar3D,
        };
        return first + (int)bar.Grouping;
    }

    private static ChartVariant GetScatter(DataSeries series)
    {
        bool hasMarkers = HasMarkers(series);
        bool hasLines = series.Format.Line is not { Fill: NoFill };
        return (hasLines, hasMarkers, series.Smooth) switch
        {
            (false, true, _) => ChartVariant.ScatterWithMarkers,
            (true, true, false) => ChartVariant.ScatterWithStraightLinesAndMarkers,
            (true, false, false) => ChartVariant.ScatterWithStraightLines,
            (true, true, true) => ChartVariant.ScatterWithSmoothLinesAndMarkers,
            (true, false, true) => ChartVariant.ScatterWithSmoothLines,
            _ => ChartVariant.Unknown,
        };
    }

    private static ChartVariant GetStock(StockChartGroup stock)
    {
        return stock.Series.Count switch
        {
            3 => ChartVariant.HighLowClose,
            4 => ChartVariant.OpenHighLowClose,
            _ => ChartVariant.Unknown,
        };
    }

    // One clustered column group for the volume and one stock group are one type.
    private static ChartVariant? GetVolumeStock(ChartGroup group)
    {
        if (group.Parent is not PlotArea { Groups: [var first, var second] })
        {
            return null;
        }

        StockChartGroup? stock = first as StockChartGroup ?? second as StockChartGroup;
        BarChartGroup? volume = first as BarChartGroup ?? second as BarChartGroup;
        return stock is null || volume is not { Is3D: false, Direction: BarDirection.Column, Grouping: BarGrouping.Clustered }
            ? null
            : GetStock(stock) switch
            {
                ChartVariant.HighLowClose => ChartVariant.VolumeHighLowClose,
                ChartVariant.OpenHighLowClose => ChartVariant.VolumeOpenHighLowClose,
                _ => null,
            };
    }

    // The flags of the groups do not decide whether markers are drawn (measured, docs/notes/chart-observations.md).
    private static bool HasMarkers(DataSeries series)
    {
        return series.Marker is not { Symbol: MarkerSymbol.None };
    }

    /// <summary>Gets the type of an extended chart.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The type.</returns>
    public static ChartVariant GetType(ExtendedChartLayout layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Treemap => ChartVariant.Treemap,
            ExtendedChartLayout.Sunburst => ChartVariant.Sunburst,
            ExtendedChartLayout.Histogram => ChartVariant.Histogram,
            ExtendedChartLayout.Pareto => ChartVariant.Pareto,
            ExtendedChartLayout.BoxWhisker => ChartVariant.BoxAndWhisker,
            ExtendedChartLayout.Waterfall => ChartVariant.Waterfall,
            ExtendedChartLayout.Funnel => ChartVariant.Funnel,
            ExtendedChartLayout.RegionMap => ChartVariant.RegionMap,
            _ => ChartVariant.Unknown,
        };
    }

    /// <summary>Tells whether a type is one of the extended charts.</summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for those of [MS-ODRAWXML].</returns>
    public static bool IsExtended(ChartVariant type)
    {
        return type is ChartVariant.Treemap or ChartVariant.Sunburst or ChartVariant.Histogram or ChartVariant.Pareto or ChartVariant.BoxAndWhisker or ChartVariant.Waterfall or ChartVariant.Funnel or ChartVariant.RegionMap;
    }
}
