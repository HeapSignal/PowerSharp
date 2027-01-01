// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

/// <summary>Changes a chart to or from an extended type (FR-CHM-233). The two kinds have parts with other schemas, and each extended layout has data dimensions of its own, so the chart is built anew around its data.</summary>
internal static class ChartRebuilder
{
    /// <summary>Builds the chart anew.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="preset">The configuration of the new type.</param>
    /// <param name="previous">The type before.</param>
    /// <param name="series">All series in their order, hidden ones included.</param>
    /// <returns>What the chart lost.</returns>
    public static ChartTypeChangeResult Rebuild(Chart chart, ChartPreset preset, ChartVariant previous, IReadOnlyList<DataSeries> series)
    {
        if (chart.IsPivotChart || !chart.IsReadable)
        {
            string message = "The chart " + (chart.IsPivotChart ? "shows a pivot table" : "could not be read") + " and cannot be changed from the type " + previous + " to " + preset.Type + ".";
            chart.Data.Reporter.ReportAndThrow(
                new Diagnostic { Code = FormatErrorCodes.Write, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message },
                new FeatureNotSupportedException(FormatErrorCodes.Write, message));
        }

        if (LacksCategories(chart, preset))
        {
            throw new InvalidOperationException("A chart of the type " + preset.Type + " needs categories, and the chart has none. Set them with Data.Categories first.");
        }

        List<DroppedChartProperty> dropped = [];
        FindDropped(chart, preset, series, dropped);
        SeriesData[] data = [.. series.Select(SeriesData.Of)];
        ShowOne(data, wasOne: HoldsOne(ChartPresets.Find(previous)), isOne: HoldsOne(preset));
        string? title = chart.GetEffectiveTitle();
        bool isAutomatic = chart.Title is null or { Text.Kind: ChartTextKind.None } && !(chart.Kind == ChartKind.Classic && chart.Series.Count == 1);
        (AxisRole Role, string Text)[] axisTitles = [.. GetAxisTitles(chart)];

        using var batch = ChangeBatch.Begin(chart);
        chart.Reset(preset.Kind == ChartGroupKind.Extended ? ChartKind.Extended : ChartKind.Classic);

        // A classic chart starts as columns, which the usual change makes the type of.
        ChartPreset first = preset.Kind == ChartGroupKind.Extended ? preset : ChartPresets.Find(ChartVariant.ClusteredColumn)!;
        ChartGroup group = first.CreateGroup();
        group.AxisIds = ChartPresets.AddAxes(chart.PlotArea, first);
        chart.PlotArea.GroupList.AttachLast(group);
        foreach (SeriesData item in data)
        {
            item.AddTo(group);
        }

        if (preset.Kind == ChartGroupKind.Extended)
        {
            ChartPresets.ShowLabels(chart, preset.Type);
        }
        else if (preset.Type != first.Type)
        {
            dropped.AddRange(ChartTypeChanger.Change(chart, preset.Type, new ChartTypeChangeOptions()).Dropped);
        }

        ChartPresets.ApplyDefaults(chart, preset.Type, chart.Series.Count);
        if (title is null)
        {
            chart.RemoveTitle();
        }
        else if (!isAutomatic)
        {
            _ = chart.SetTitle(title);
        }

        foreach ((AxisRole role, string text) in axisTitles)
        {
            if (chart.PlotArea.GetAxis(role) is { } axis)
            {
                _ = axis.SetTitle(text);
            }
            else if (!dropped.Contains(new DroppedChartProperty(null, "Axes.Title")))
            {
                dropped.Add(new DroppedChartProperty(null, "Axes.Title"));
            }
        }

        if (chart.Kind == ChartKind.Classic)
        {
            ChartStyleApplier.Apply(chart, chart.Style, palette: null, keepOverrides: true);
        }

        return new ChartTypeChangeResult(previous, preset.Type, dropped.AsReadOnly());
    }

    /// <summary>Tells whether a type has only its categories to name what it shows, and the chart has none.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="preset">The configuration of the type.</param>
    /// <returns>The answer.</returns>
    public static bool LacksCategories(Chart chart, ChartPreset preset)
    {
        return preset is { HasAxes: false, Layout: not null } && chart.Series.All(static series => series.Categories.Source == ChartValueSource.None);
    }

    private static bool HoldsOne(ChartPreset? preset)
    {
        return preset?.Layout is ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst or ExtendedChartLayout.Waterfall or ExtendedChartLayout.Funnel or ExtendedChartLayout.RegionMap;
    }

    // A layout with one series hides the others, and a type with more shows them again.
    private static void ShowOne(SeriesData[] data, bool wasOne, bool isOne)
    {
        if (!isOne)
        {
            foreach (SeriesData item in data)
            {
                item.IsFiltered &= !wasOne;
            }

            return;
        }

        int shown = Math.Max(Array.FindIndex(data, static item => !item.IsFiltered), 0);
        for (int index = 0; index < data.Length; index++)
        {
            data[index].IsFiltered = index != shown;
        }
    }

    private static IEnumerable<(AxisRole Role, string Text)> GetAxisTitles(Chart chart)
    {
        foreach (AxisRole role in (AxisRole[])[AxisRole.PrimaryCategory, AxisRole.PrimaryValue])
        {
            if (chart.PlotArea.GetAxis(role)?.Title?.GetEffectiveText() is { Length: > 0 } text)
            {
                yield return (role, text);
            }
        }
    }

    private static void FindDropped(Chart chart, ChartPreset preset, IReadOnlyList<DataSeries> series, List<DroppedChartProperty> dropped)
    {
        bool isExtended = preset.Kind == ChartGroupKind.Extended;
        Add(null, nameof(Chart.View3D), chart.Traits.Is3D);
        Add(null, nameof(PlotArea.DataTable), chart.PlotArea.DataTable is not null);
        Add(null, nameof(Chart.UserShapes), chart.UserShapes is not null);
        Add(null, nameof(Chart.Protection), isExtended && chart.Protection is not null);
        foreach (DataSeries item in series)
        {
            Add(item.Index, nameof(DataSeries.Format), item.Format.Fill is not null || item.Format.Line is not null);
            Add(item.Index, nameof(DataSeries.Marker), item.Marker is not null);
            Add(item.Index, nameof(DataSeries.PointFormats), item.PointFormats.Count > 0);
            Add(item.Index, nameof(DataSeries.DataLabels), item.DataLabels is not null);
            Add(item.Index, nameof(DataSeries.Trendlines), item.Trendlines.Count > 0);
            Add(item.Index, nameof(DataSeries.ErrorBars), item.ErrorBars.Count > 0);
            Add(item.Index, nameof(DataSeries.BubbleSizes), item.BubbleSizes is not null);
            Add(item.Index, nameof(DataSeries.EntityIds), item.EntityIds is not null);
            Add(item.Index, nameof(DataSeries.ColorValues), item.ColorValues is { Source: not ChartValueSource.None, IsNumeric: false });
            Add(item.Index, nameof(WaterfallSettings.Subtotals), item.Subtotals.Count > 0);
            Add(item.Index, nameof(ChartGroup.AxisGroup), item.Group.AxisGroup == AxisGroup.Secondary);
        }

        void Add(int? index, string name, bool isLost)
        {
            if (isLost)
            {
                dropped.Add(new DroppedChartProperty(index, name));
            }
        }
    }

    // What a series takes along: the cells stay, and what was read from them too.
    private sealed class SeriesData
    {
        private readonly DataSeries _source;
        private readonly ChartValueContent _numbers;

        private SeriesData(DataSeries source)
        {
            _source = source;
            IsFiltered = source.IsFiltered;
            ChartValueContent plotted = ChartDataLayout.GetPlotted(source).Content;
            _numbers = plotted.Source == ChartValueSource.None || plotted.LevelCount == 0 || plotted.Numbers is not null ? plotted : ChartValueContent.Empty;
        }

        public bool IsFiltered { get; set; }

        public static SeriesData Of(DataSeries source)
        {
            return new SeriesData(source);
        }

        public void AddTo(ChartGroup group)
        {
            var series = new DataSeries(_source.Index, _source.Order);
            group.SeriesList.AttachLast(series);
            series.SetUniqueId(_source.UniqueId);
            series.SetIsFiltered(IsFiltered);
            if (_source.Name.Kind == ChartTextKind.Reference)
            {
                series.Name.SetReference(_source.Name.Formula!, _source.Name.HasCache ? _source.Name.PlainText : null);
            }
            else if (_source.Name.Kind != ChartTextKind.None)
            {
                series.Name.SetLiteral(_source.Name.PlainText);
            }

            ChartValueContent categories = _source.Categories.Content;
            if (categories.Source != ChartValueSource.None)
            {
                series.Categories.SetContent(Plain(categories));
            }

            if (_numbers.Source != ChartValueSource.None)
            {
                ChartDataLayout.GetOrCreateMain(series).SetContent(Plain(_numbers));
            }

            // The causes of a Pareto chart are its bars; the values alone would be counted.
            if (series.Extended is ParetoSettings { Binning: { } bins } && categories is { LevelCount: > 0, Numbers: null })
            {
                bins.Mode = HistogramBinMode.ByCategory;
            }
        }

        // Without the element of the file that it was read from.
        private static ChartValueContent Plain(ChartValueContent content)
        {
            return content.Element == ChartSourceElement.None ? content : content.With(ChartSourceElement.None, content.NonNumericTexts);
        }
    }
}
