// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the detail level Full adds: labels, decorations, the workbook and what was kept from the file (FR-CHM-424).</summary>
internal sealed partial class ChartViewBuilder
{
    private static void AddFull(Members members, Chart chart)
    {
        List<DeckViewValue> labels = [];
        List<DeckViewValue> trendlines = [];
        List<DeckViewValue> errorBars = [];
        bool stale = ChartReferences.GetAll(chart).OfType<ChartValues>().Any(static values => values.IsCacheStale);
        foreach (DataSeries series in chart.Series)
        {
            if ((series.DataLabels ?? series.Group.DataLabels) is { } settings)
            {
                labels.Add(Labels(series, settings));
            }

            foreach (Trendline trendline in series.Trendlines)
            {
                Members item = [new("ref", DeckViewValue.FromRef(trendline.Ref)), new("type", Token(trendline.Type))];
                if (trendline.Type == TrendlineKind.Polynomial)
                {
                    Add(item, "order", trendline.Order);
                }

                if (trendline.Type == TrendlineKind.MovingAverage)
                {
                    Add(item, "period", trendline.Period);
                }

                if (trendline.Forward != 0)
                {
                    Add(item, "forward", trendline.Forward);
                }

                if (trendline.Backward != 0)
                {
                    Add(item, "backward", trendline.Backward);
                }

                Add(item, "intercept", trendline.Intercept);
                Add(item, "displayEquation", trendline.DisplayEquation);
                Add(item, "displayRSquared", trendline.DisplayRSquared);
                item.Add(new("name", DeckViewValue.FromText(trendline.GetEffectiveName())));
                trendlines.Add(Object(item));
            }

            foreach (ErrorBars bars in series.ErrorBars)
            {
                Members item = [new("ref", DeckViewValue.FromRef(bars.Ref)), new("type", Token(bars.Type)), new("valueType", Token(bars.ValueType))];
                Add(item, "value", bars.Value);
                Flag(item, "noEndCap", bars.NoEndCap);
                errorBars.Add(Object(item));
            }
        }

        AddOptions(members, chart);
        AddList(members, "dataLabels", labels);
        AddList(members, "trendlines", trendlines);
        AddList(members, "errorBars", errorBars);
        if (chart.Data.HasWorkbook || chart.Data.ExternalWorkbook is not null || chart.Data.IsWorkbookRecovered)
        {
            members.Add(new("workbook", Workbook(chart.Data)));
        }

        Add(members, "staleCaches", stale);
        List<DeckViewValue> notes = [.. Violations(chart).Select(static note => DeckViewValue.FromToken(note))];
        AddList(members, "notes", notes);
        List<DeckViewValue> extended = [.. chart.Series.Where(static series => series.Extended is not null).Select(Extended)];
        AddList(members, "extended", extended);
        if (chart.Protection is not null)
        {
            Add(members, "protected", true);
        }

        if (chart.IsPivotChart)
        {
            Add(members, "pivotChart", true);
        }

        AddList(members, "preserved", [.. chart.KeptChildren.Keys.Order(System.StringComparer.Ordinal).Select(static name => DeckViewValue.FromText(name))]);
    }

    private static void AddList(Members members, string name, List<DeckViewValue> items)
    {
        if (items.Count > 0)
        {
            members.Add(new(name, DeckViewValue.FromArray(items)));
        }
    }

    private static DeckViewValue Labels(DataSeries series, DataLabelSettings settings)
    {
        Members item = [new("series", DeckViewValue.FromRef(series.Ref))];
        List<DeckViewValue> show = [];
        foreach ((string name, bool? flag) in new[]
        {
            ("value", settings.ShowValue), ("categoryName", settings.ShowCategoryName), ("seriesName", settings.ShowSeriesName),
            ("percentage", settings.ShowPercentage), ("bubbleSize", settings.ShowBubbleSize), ("legendKey", settings.ShowLegendKey),
            ("valueFromCells", settings.ShowValueFromCells),
        })
        {
            if (flag == true)
            {
                show.Add(DeckViewValue.FromToken(name));
            }
        }

        item.Add(new("show", DeckViewValue.FromArray(show)));
        if (settings.Position is { } position)
        {
            item.Add(new("position", Token(position)));
        }

        if (settings.NumberFormat is { } format)
        {
            item.Add(new("numberFormat", DeckViewValue.FromText(format.FormatCode)));
        }

        if (settings.Separator is { } separator)
        {
            item.Add(new("separator", DeckViewValue.FromText(separator)));
        }

        if (settings.ShowLeaderLines == true)
        {
            item.Add(new("leaderLines", DeckViewValue.FromBoolean(true)));
        }

        return Object(item);
    }

    private static DeckViewValue Workbook(ChartData data)
    {
        Members members = [];
        if (data.HasWorkbook)
        {
            var summary = ChartWorkbookSummary.Of(data);
            if (data.WorkbookFormat is { } format)
            {
                members.Add(new("format", Token(format)));
            }

            members.Add(new("sheets", DeckViewValue.FromArray(summary.Sheets.Select(static name => DeckViewValue.FromText(name)))));
            members.Add(new("dataRange", DeckViewValue.FromText(data.GetDataRange())));
            members.Add(new("formulaCount", DeckViewValue.FromInteger(summary.FormulaCount)));
            AddList(members, "unsupportedFunctions", [.. summary.UnsupportedFunctions.Select(static name => DeckViewValue.FromText(name))]);
        }

        if (data.IsWorkbookRecovered)
        {
            Add(members, "recovered", true);
        }

        if (data.ExternalWorkbook is { } link)
        {
            members.Add(new("externalLink", DeckViewValue.FromText(link.OriginalString)));
            if (data.AutoUpdate)
            {
                members.Add(new("autoUpdate", DeckViewValue.FromBoolean(true)));
            }
        }

        return Object(members);
    }

    private static IEnumerable<string> Violations(Chart chart)
    {
        IReadOnlyList<ChartGroup> groups = chart.PlotArea.Groups;
        for (int i = 1; i < groups.Count; i++)
        {
            if (ChartCombinationRules.Find([.. groups.Take(i)], groups[i], groups[i].AxisGroup) is { } violation)
            {
                yield return "combinationRule:" + violation.Rule;
            }
        }
    }

    private static DeckViewValue Extended(DataSeries series)
    {
        Members members = [new("series", DeckViewValue.FromRef(series.Ref)), new("layout", Token(series.Extended!.Layout))];
        switch (series.Extended)
        {
            case HistogramBinning binning:
                AddBins(members, binning);
                break;
            case ParetoSettings { Binning: { } bins }:
                AddBins(members, bins);
                break;
            case BoxWhiskerSettings box:
                members.Add(new("quartileMethod", Token(box.QuartileMethod)));
                members.Add(new("showMeanLine", DeckViewValue.FromBoolean(box.ShowMeanLine)));
                members.Add(new("showMeanMarkers", DeckViewValue.FromBoolean(box.ShowMeanMarkers)));
                members.Add(new("showInnerPoints", DeckViewValue.FromBoolean(box.ShowInnerPoints)));
                members.Add(new("showOutliers", DeckViewValue.FromBoolean(box.ShowOutliers)));
                break;
            case TreemapSettings treemap:
                members.Add(new("parentLabelLayout", Token(treemap.ParentLabelLayout)));
                break;
            case WaterfallSettings waterfall:
                members.Add(new("showConnectorLines", DeckViewValue.FromBoolean(waterfall.ShowConnectorLines)));
                members.Add(new("subtotals", DeckViewValue.FromArray(waterfall.Subtotals.Select(static index => DeckViewValue.FromInteger(index)))));
                break;
            case RegionMapSettings map:
                members.Add(new("projection", Token(map.Projection)));
                members.Add(new("regionLabels", Token(map.RegionLabels)));
                members.Add(new("area", Token(map.Area)));
                break;
            default:
                break;
        }

        return Object(members);
    }

    // The names and values of setChartExOptions.
    private static void AddBins(Members members, HistogramBinning bins)
    {
        members.Add(new("binning", Token(bins.Mode)));
        Add(members, "binWidth", bins.BinWidth);
        Add(members, "binCount", bins.BinCount);
        if (bins.Closure != BinIntervalClosure.Right)
        {
            members.Add(new("intervalClosed", Token(bins.Closure)));
        }

        foreach ((string name, BinLimit limit) in new[] { ("underflow", bins.Underflow), ("overflow", bins.Overflow) })
        {
            if (limit.Kind == BinLimitKind.Value)
            {
                Add(members, name, limit.Value);
            }
            else if (limit.Kind == BinLimitKind.Automatic)
            {
                members.Add(new(name, DeckViewValue.FromToken("auto")));
            }
        }
    }
}
