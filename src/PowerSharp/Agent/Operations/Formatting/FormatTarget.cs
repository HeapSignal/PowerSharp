// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>What setFill, setLine and setEffects format: a shape, or a part of a chart (spec 16 section 12.3).</summary>
/// <param name="Shape">The shape, or <see langword="null"/> for a part of a chart.</param>
/// <param name="Part">The chart and the node of its part, or <see langword="null"/> for a shape.</param>
/// <param name="Pointer">The JSON Pointer of the ref.</param>
/// <param name="Ref">The ref as it was given.</param>
internal readonly record struct FormatTarget(Shape? Shape, ChartPath? Part, string Pointer, string Ref)
{
    private static readonly string[] s_parts = ["the chart", "plotArea", "title", "legend", "dataLabels", "dataTable", "series", "point"];

    /// <summary>Resolves the targets of an operation. A target that is neither a shape nor a part of a chart is reported.</summary>
    public static List<FormatTarget> Resolve(ValidationContext context, IReadOnlyList<string>? targets)
    {
        var found = new List<FormatTarget>();
        if (targets is not { Count: > 0 and <= FormattingOperationErrors.MaxTargets })
        {
            _ = FormattingOperationErrors.TryTargets(context, targets, []);
            return found;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (!context.TryResolveTarget(targets[i], pointer, out _, out object? node))
            {
                continue;
            }

            if (node is not PowerSharp.Shapes.Shape && ChartPath.Of(node) is { Chart.IsReadable: true } part)
            {
                found.Add(new FormatTarget(null, part, pointer, targets[i]));
            }
            else if (context.TryResolveTarget(targets[i], pointer, out Shape? shape))
            {
                found.Add(new FormatTarget(shape, null, pointer, targets[i]));
            }
        }

        return found;
    }

    /// <summary>Checks that a part of a chart has a kind of formatting; reports it otherwise.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="what">What is set, <c>fill</c>, <c>line</c> or <c>effects</c>.</param>
    public bool CheckPart(ValidationContext context, string what)
    {
        Chart chart = Part!.Chart;
        object node = Part.Node;
        if (chart.IsPivotChart)
        {
            ChartOperationChecks.Report(context, ChartErrorCodes.PivotChart, Pointer, "The chart shows a pivot table.", Ref);
            return false;
        }

        string? why = node switch
        {
            ChartAxis or Trendline or ErrorBars when what == "fill" => "This part of a chart is a line, which has no fill.",
            ChartSurface when !chart.Traits.Is3D => "Only a 3-D chart has a floor and walls.",
            SeriesPoint point when !ChartKindCapabilities.Supports(point.Series.Group, ChartSeriesFeatures.PointFormats) => "The points of a surface have no formats of their own.",
            _ when !HasFormat(node) => "This part of a chart has no " + what + " of its own.",
            _ => null,
        };
        if (why is null)
        {
            return true;
        }

        context.Report(
            "PSA1008", Pointer, PsaCodes.Format("PSA1008", why), Ref, s_parts, node.GetType().Name,
            node is ChartAxis or Trendline or ErrorBars ? "Use setLine, or give the ref of another part." : "Give a ref of parts in the view of the chart, such as slide:256/shape:4/chart/plotArea.");
        return false;
    }

    /// <summary>The declared format of a part of a chart, or <see langword="null"/> when it has none yet. Nothing is added to the chart.</summary>
    public static ChartElementFormat? Declared(ChartPath part)
    {
        return part.Node is SeriesPoint point ? point.Series.PointFormats.FirstOrDefault(format => format.Index == point.Index)?.Format : FormatOf(part.Node);
    }

    /// <summary>Changes the format of a part of a chart and reports the chart as changed.</summary>
    public static void Change(ApplyContext context, ChartPath part, Action<ChartElementFormat> change)
    {
        var reference = ElementRef.Of(part.Chart);
        context.ReportChanging(reference);
        change(part.Node is SeriesPoint point ? point.Series.GetOrCreatePointFormat(point.Index).Format : FormatOf(part.Node)!);
        context.ReportChanged(reference);
    }

    /// <summary>Finds the chart and the part of a target that was checked; <see langword="null"/> for a shape.</summary>
    public static ChartPath? PartOf(ApplyContext context, string target)
    {
        return context.ResolveTarget<object>(target) is var node and not PowerSharp.Shapes.Shape ? ChartPath.Of(node) : null;
    }

    private static bool HasFormat(object node)
    {
        return node is SeriesPoint || FormatOf(node) is not null;
    }

    private static ChartElementFormat? FormatOf(object node)
    {
        return node switch
        {
            Chart chart => chart.Format,
            PlotArea area => area.Format,
            ChartHeading title => title.Format,
            Legend legend => legend.Format,
            DataLabelProperties labels => labels.Format,
            ChartDataTable table => table.Format,
            DataSeries series => series.Format,
            ChartAxis axis => axis.Format,
            Trendline trendline => trendline.Format,
            ErrorBars bars => bars.Format,
            ChartSurface surface => surface.Format,

            // The up bars and the down bars are only a format.
            ChartElementFormat format => format,
            _ => null,
        };
    }
}
