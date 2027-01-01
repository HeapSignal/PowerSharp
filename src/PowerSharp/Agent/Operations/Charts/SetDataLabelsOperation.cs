// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>What data labels show.</summary>
public sealed record ChartLabelShowJson
{
    /// <summary>Gets a value indicating whether the value shows.</summary>
    public bool? Value { get; init; }

    /// <summary>Gets a value indicating whether the category shows.</summary>
    public bool? CategoryName { get; init; }

    /// <summary>Gets a value indicating whether the series name shows.</summary>
    public bool? SeriesName { get; init; }

    /// <summary>Gets a value indicating whether the percentage shows.</summary>
    public bool? Percentage { get; init; }

    /// <summary>Gets a value indicating whether the bubble size shows.</summary>
    public bool? BubbleSize { get; init; }

    /// <summary>Gets a value indicating whether the legend key shows.</summary>
    public bool? LegendKey { get; init; }

    /// <summary>Gets a value indicating whether the text of the cells of the label range shows.</summary>
    public bool? ValueFromCells { get; init; }
}

/// <summary>Changes the data labels of a chart, a series or a point (spec 16 section 12.3).</summary>
public sealed record SetDataLabelsOperation() : DeckOperation("setDataLabels")
{
    /// <summary>Gets the ref of the chart, the series or the point.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what the labels show.</summary>
    public ChartLabelShowJson? Show { get; init; }

    /// <summary>Gets where the labels are.</summary>
    [JsonConverter(typeof(ChartDataLabelPositionConverter))]
    public DataLabelPosition? Position { get; init; }

    /// <summary>Gets the number format.</summary>
    public ChartNumberFormatJson? NumberFormat { get; init; }

    /// <summary>Gets the text between the parts of a label.</summary>
    public string? Separator { get; init; }

    /// <summary>Gets a value indicating whether leader lines show.</summary>
    public bool? LeaderLines { get; init; }

    /// <summary>Gets the font size in points.</summary>
    public double? FontSize { get; init; }

    /// <summary>Gets the color of the text.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the text of the label of a point: a string or a list of runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Text { get; init; }

    /// <summary>Gets the cells whose texts the labels of a series show, such as <c>Sheet1!$D$2:$D$5</c>.</summary>
    public string? ValueFromCellsRange { get; init; }

    /// <summary>Gets the shape of the labels when they are callouts: a preset such as <c>wedgeRectCallout</c>.</summary>
    public string? CalloutShape { get; init; }

    /// <summary>Gets a value indicating whether the labels are removed.</summary>
    public bool Delete { get; init; }
}

internal static class SetDataLabelsOperations
{
    public static void Validate(SetDataLabelsOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            if (path.Node is not (Chart or DataSeries or SeriesPoint or PointLabel))
            {
                _ = Is<Chart>(context, path, operation.Target, "a chart, a series or a point");
                return;
            }

            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetDataLabelsOperation operation, ApplyContext context)
    {
        ChartPath path = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        if (operation.Text.ValueKind == JsonValueKind.Array && ChartTextSupport.TryRead(operation.Text, out _, out IReadOnlyList<TextRunJson>? runs)
            && SeriesOf(path.Chart, path).DataLabels?.Labels.FirstOrDefault(label => label.Index == path.Point) is { Text.Rich: { } body })
        {
            ChartTextSupport.WriteRuns(body, runs!);
        }
    }

    private static void Edit(SetDataLabelsOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        if (operation.Text.ValueKind != JsonValueKind.Undefined && path.Point < 0)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/text", "Only the label of a point has a text of its own.", "a point");
            return;
        }

        if (operation.ValueFromCellsRange is not null && (path.Series < 0 || path.Point >= 0 || operation.Delete))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/valueFromCellsRange", "A range of label texts belongs to the labels of one series.", "a series");
            return;
        }

        if (!ChartKindCapabilities.Supports(path.Series >= 0 ? SeriesOf(chart, path).Group : chart.PlotArea.Groups[0], ChartSeriesFeatures.DataLabels))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "A surface has no data labels.", "a chart of another type");
            return;
        }

        // The labels of an extended chart show the value and the two names, and have no text of their own (spec 16 table 5.11.6).
        string? classicOnly = chart.Kind != ChartKind.Extended ? null : operation switch
        {
            { Text.ValueKind: not JsonValueKind.Undefined } => "/text",
            { ValueFromCellsRange: not null } => "/valueFromCellsRange",
            { LeaderLines: true } => "/leaderLines",
            { CalloutShape: not null } => "/calloutShape",
            { Show.Percentage: true } => "/show/percentage",
            { Show.BubbleSize: true } => "/show/bubbleSize",
            { Show.LegendKey: true } => "/show/legendKey",
            { Show.ValueFromCells: true } => "/show/valueFromCells",
            _ => null,
        };
        if (classicOnly is not null)
        {
            fault(ChartErrorCodes.ExtendedNotSupported, classicOnly, "The labels of an extended chart do not have this property.", "show with value, categoryName and seriesName, numberFormat, separator, fontSize or color");
            return;
        }

        if (path.Point >= 0)
        {
            DataSeries series = SeriesOf(chart, path);
            DataLabelSettings settings = series.GetOrCreateDataLabels();
            PointLabel label = settings.GetOrCreateLabel(path.Point);
            if (!operation.Delete)
            {
                label.IsDeleted = false;
            }

            if (Set(operation, label, series.Group, fault) && operation.Text.ValueKind != JsonValueKind.Undefined)
            {
                if (!ChartTextSupport.TryRead(operation.Text, out string text, out _))
                {
                    fault(ChartErrorCodes.DataShapeInvalid, "/text", "The text is a string or a list of runs with a text each.", "a string or runs", operation.Text.ValueKind.ToString());
                    return;
                }

                label.EnsureText().SetRichText(text);
            }
        }
        else if (path.Series >= 0)
        {
            DataSeries series = SeriesOf(chart, path);
            if (Set(operation, series.GetOrCreateDataLabels(), series.Group, fault) && Lines(operation, series.GetOrCreateDataLabels())
                && operation.ValueFromCellsRange is { } range)
            {
                series.GetOrCreateDataLabels().SetValueFromCellsRange(range);
                series.GetOrCreateDataLabels().ShowValueFromCells = operation.Show?.ValueFromCells ?? true;
            }
        }
        else
        {
            foreach (ChartGroup group in chart.PlotArea.Groups)
            {
                DataLabelSettings settings = group.GetOrCreateDataLabels();
                if (!Set(operation, settings, group, fault))
                {
                    return;
                }

                _ = Lines(operation, settings);
            }

            // Labels of single series would hide what the chart now says.
            foreach (DataSeries series in chart.Series)
            {
                if (series.DataLabels is { } own && !Set(operation, own, series.Group, fault))
                {
                    return;
                }
            }
        }
    }

    private static bool Lines(SetDataLabelsOperation operation, DataLabelSettings settings)
    {
        if (operation.LeaderLines is { } lines)
        {
            settings.ShowLeaderLines = lines;
        }

        return true;
    }

    private static bool Set(SetDataLabelsOperation operation, DataLabelProperties labels, ChartGroup group, ChartFault fault)
    {
        if (operation.Delete)
        {
            labels.IsDeleted = true;
            return true;
        }

        if (operation.Position is { } position)
        {
            IReadOnlyList<DataLabelPosition> allowed = ChartKindCapabilities.GetLabelPositions(group);
            if (!allowed.Contains(position))
            {
                string names = string.Join(", ", allowed);
                fault(ChartErrorCodes.LabelPositionNotAllowed, "/position", "The position is not allowed for this chart kind.", names, position.ToString(), "Allowed: " + names + ".");
                return false;
            }

            labels.Position = position;
        }

        if (operation.NumberFormat is { } format)
        {
            if (SetAxisOperations.Format(format, "/numberFormat", fault) is not { } code)
            {
                return false;
            }

            labels.NumberFormat = code;
        }

        if (operation.CalloutShape is { } token)
        {
            if (!PresetShapeTokens.TryParse(token, out PresetShape shape))
            {
                fault(ChartErrorCodes.DataShapeInvalid, "/calloutShape", "The name of the shape is not known.", "a preset shape such as wedgeRectCallout", MessageText.Sanitize(token));
                return false;
            }

            labels.CalloutShape = shape;
        }

        if (operation.Show is { } show)
        {
            labels.ShowValue = show.Value ?? labels.ShowValue;
            labels.ShowCategoryName = show.CategoryName ?? labels.ShowCategoryName;
            labels.ShowSeriesName = show.SeriesName ?? labels.ShowSeriesName;
            labels.ShowPercentage = show.Percentage ?? labels.ShowPercentage;
            labels.ShowBubbleSize = show.BubbleSize ?? labels.ShowBubbleSize;
            labels.ShowLegendKey = show.LegendKey ?? labels.ShowLegendKey;
            labels.ShowValueFromCells = show.ValueFromCells ?? labels.ShowValueFromCells;
        }

        labels.Separator = operation.Separator ?? labels.Separator;
        _ = ChartTextSupport.Format(labels, new RunFormatJson { Size = operation.FontSize, Color = operation.Color });
        return true;
    }
}
