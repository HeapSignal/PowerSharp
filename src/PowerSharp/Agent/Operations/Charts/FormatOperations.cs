// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The marker of a series or of a point.</summary>
public sealed record ChartMarkerJson
{
    /// <summary>Gets the symbol, such as <c>circle</c> or <c>none</c>.</summary>
    [JsonConverter(typeof(ChartMarkerSymbolConverter))]
    public MarkerSymbol? Symbol { get; init; }

    /// <summary>Gets the size in points from 2 to 72.</summary>
    public int? Size { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the outline.</summary>
    public LineSpecJson? Line { get; init; }
}

/// <summary>How a picture fill is applied to the shapes of a chart. Members that are left out stay.</summary>
public sealed record ChartPictureOptionsJson
{
    /// <summary>Gets how the picture fills the shape: once, stacked, or stacked with one picture for <see cref="StackUnit"/> units.</summary>
    [JsonConverter(typeof(ChartPictureFormatConverter))]
    public PictureFormat? Format { get; init; }

    /// <summary>Gets how many units of the value axis a picture stands for, with the format <c>stackScale</c>.</summary>
    public double? StackUnit { get; init; }

    /// <summary>Gets a value indicating whether the front of a 3-D shape has the picture.</summary>
    public bool? ApplyToFront { get; init; }

    /// <summary>Gets a value indicating whether the sides of a 3-D shape have the picture.</summary>
    public bool? ApplyToSides { get; init; }

    /// <summary>Gets a value indicating whether the ends of a 3-D shape have the picture.</summary>
    public bool? ApplyToEnd { get; init; }

    internal bool TryChange(PictureOptions? own, string pointer, ChartFault fault, out PictureOptions? changed)
    {
        changed = own;
        if (StackUnit is { } unit && !(unit > 0 && double.IsFinite(unit)))
        {
            fault(ChartErrorCodes.OutOfRange, pointer + "/stackUnit", "A picture stands for more than 0 units.", "greater than 0", Say($"{unit}"));
            return false;
        }

        own ??= new PictureOptions();
        changed = own with
        {
            Format = Format ?? own.Format,
            StackUnit = StackUnit ?? own.StackUnit,
            ApplyToFront = ApplyToFront ?? own.ApplyToFront,
            ApplyToSides = ApplyToSides ?? own.ApplyToSides,
            ApplyToEnd = ApplyToEnd ?? own.ApplyToEnd,
        };
        return true;
    }
}

/// <summary>Formats a series (spec 16 section 12.3).</summary>
public sealed record SetSeriesFormatOperation() : DeckOperation("setSeriesFormat")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the effects: what <c>setEffects</c> takes. Effects that are not named stay.</summary>
    public EffectsSpecJson? Effects { get; init; }

    /// <summary>Gets the marker.</summary>
    public ChartMarkerJson? Marker { get; init; }

    /// <summary>Gets a value indicating whether the line is smooth.</summary>
    public bool? Smooth { get; init; }

    /// <summary>Gets a value indicating whether negative values show the inverted fill.</summary>
    public bool? InvertIfNegative { get; init; }

    /// <summary>Gets the color of negative values.</summary>
    public ColorValueJson? InvertedFill { get; init; }

    /// <summary>Gets how far slices are pulled out, from 0 to 400 percent.</summary>
    public int? Explosion { get; init; }

    /// <summary>Gets the shape of 3-D bars.</summary>
    [JsonConverter(typeof(ChartBarShapeConverter))]
    public BarShape? Shape { get; init; }

    /// <summary>Gets how a picture fill is applied, for bars, areas and bubbles.</summary>
    public ChartPictureOptionsJson? PictureOptions { get; init; }

    /// <summary>Gets a value indicating whether bubbles are drawn as spheres.</summary>
    public bool? Bubble3D { get; init; }
}

/// <summary>Formats one point (spec 16 section 12.3).</summary>
public sealed record SetPointFormatOperation() : DeckOperation("setPointFormat")
{
    /// <summary>Gets the ref of the point.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the effects: what <c>setEffects</c> takes. Effects that are not named stay.</summary>
    public EffectsSpecJson? Effects { get; init; }

    /// <summary>Gets the marker.</summary>
    public ChartMarkerJson? Marker { get; init; }

    /// <summary>Gets a value indicating whether a negative value shows the inverted fill.</summary>
    public bool? InvertIfNegative { get; init; }

    /// <summary>Gets how far the slice is pulled out, from 0 to 400 percent.</summary>
    public int? Explosion { get; init; }

    /// <summary>Gets a value indicating whether the bar of a waterfall chart is a total, which starts at zero.</summary>
    public bool? IsSubtotal { get; init; }

    /// <summary>Gets how a picture fill is applied, for bars, areas and bubbles.</summary>
    public ChartPictureOptionsJson? PictureOptions { get; init; }

    /// <summary>Gets a value indicating whether bubbles are drawn as spheres.</summary>
    public bool? Bubble3D { get; init; }

    /// <summary>Gets a value indicating whether the format of the point is removed first.</summary>
    public bool Clear { get; init; }

    /// <summary>Gets the value that the point is expected to hold (FR-CHM-430).</summary>
    public GuardValue? ExpectValue { get; init; }
}

internal sealed record ChartFormatRequest(FillRequest? Fill, LineRequest? Line, EffectsRequest? Effects, FillRequest? MarkerFill, LineRequest? MarkerLine)
{
    /// <summary>Reads the fills, lines and effects of an operation; errors are reported.</summary>
    public static ChartFormatRequest? Parse(ValidationContext context, FillSpecJson? fill, LineSpecJson? line, EffectsSpecJson? effects, ChartMarkerJson? marker, string pointer = "")
    {
        int errors = context.Errors.Count;
        var reader = new SpecReader(context);
        var request = new ChartFormatRequest(
            fill is null ? null : FillRequest.Parse(reader, fill.Value, pointer + "/fill", FillUse.Chart),
            line is null ? null : LineRequest.Parse(reader, line.Value, pointer + "/line"),
            effects is null ? null : EffectsRequest.Parse(reader, effects.Value, "/effects"),
            marker?.Fill is { } markerFill ? FillRequest.Parse(reader, markerFill.Value, "/marker/fill", FillUse.Line) : null,
            marker?.Line is { } outline ? LineRequest.Parse(reader, outline.Value, "/marker/line") : null);
        return context.Errors.Count == errors ? request : null;
    }

    /// <summary>Gets the request with its picture in the presentation. Only for applying: a validation must not add an image.</summary>
    public ChartFormatRequest Resolved(ApplyContext context)
    {
        return this with { Fill = Fill?.Resolved(context) };
    }

    public bool ApplyTo(ChartElementFormat format, ChartFault fault)
    {
        if (Effects is { Inherit: false, None: false } && format.Effects is EffectDag)
        {
            fault(
                "PSA1009", "/effects", "The element has an effect graph, which cannot be edited effect by effect.", "effects none or inherit", "effectDag",
                "Remove the graph with \"none\" or \"inherit\" first.");
            return false;
        }

        if (Fill is not null)
        {
            format.Fill = Fill.Fill;
        }

        if (Line is not null)
        {
            format.Line = Line.Change(format.Line);
        }

        if (Effects is not null)
        {
            format.Effects = Effects.Apply(format.Effects, () => format.GetEffective().Effects.Value as EffectList ?? EffectList.Empty, merge: true);
        }

        return true;
    }

    public bool Marker(Marker marker, ChartMarkerJson given, ChartFault fault)
    {
        if (given.Size is { } size && size is < 2 or > 72)
        {
            fault(ChartErrorCodes.OutOfRange, "/marker/size", "The size of a marker is from 2 to 72 points.", "2 to 72", Say($"{size}"));
            return false;
        }

        marker.Symbol = given.Symbol ?? marker.Symbol;
        marker.Size = given.Size ?? marker.Size;
        if (MarkerFill is not null)
        {
            marker.Format.Fill = MarkerFill.Fill;
        }

        if (MarkerLine is not null)
        {
            marker.Format.Line = MarkerLine.Change(marker.Format.Line);
        }

        return true;
    }
}

internal static class FormatOperations
{
    private static readonly ConditionalWeakTable<DeckOperation, ChartFormatRequest> s_parsed = [];

    public static void Validate(SetSeriesFormatOperation operation, ValidationContext context)
    {
        if (ChartFormatRequest.Parse(context, operation.Fill, operation.Line, operation.Effects, operation.Marker) is not { } request)
        {
            return;
        }

        s_parsed.AddOrUpdate(operation, request);
        if (TryPath(context, operation.Target) is { } path && Is<DataSeries>(context, path, operation.Target, "a series"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
        }
    }

    public static void Apply(SetSeriesFormatOperation operation, ApplyContext context)
    {
        ChartFormatRequest request = Parsed(operation);
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, request.Resolved(context), chart, at, fault));
    }

    public static void Validate(SetPointFormatOperation operation, ValidationContext context)
    {
        if (ChartFormatRequest.Parse(context, operation.Fill, operation.Line, operation.Effects, operation.Marker) is not { } request)
        {
            return;
        }

        s_parsed.AddOrUpdate(operation, request);
        if (TryPath(context, operation.Target) is not { } path || !Is<SeriesPoint>(context, path, operation.Target, "a point"))
        {
            return;
        }

        ChartValue current = ValueOf(path);
        if (context.CheckExpectValue(
            operation.ExpectValue,
            current.Kind == ChartValueKind.Number ? GuardValue.FromNumber(current.Number) : current.Kind == ChartValueKind.Blank ? GuardValue.Null : GuardValue.FromText(current.Text),
            "/expectValue",
            operation.Target))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
        }
    }

    public static void Apply(SetPointFormatOperation operation, ApplyContext context)
    {
        ChartFormatRequest request = Parsed(operation);
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, request.Resolved(context), chart, at, fault));
    }

    private static ChartFormatRequest Parsed(DeckOperation operation)
    {
        return s_parsed.TryGetValue(operation, out ChartFormatRequest? request) ? request : throw new System.InvalidOperationException("The format was not parsed.");
    }

    private static bool Explosion(int? percent, DataSeries series, ChartFault fault)
    {
        if (percent is null)
        {
            return true;
        }

        if (percent is < 0 or > 400)
        {
            fault(ChartErrorCodes.OutOfRange, "/explosion", "The explosion is from 0 to 400 percent.", "0 to 400", Say($"{percent}"));
            return false;
        }

        if (!ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Explosion))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/explosion", "Only pie and doughnut slices are pulled out.", "a pie or doughnut series");
            return false;
        }

        return true;
    }

    // The picture options and the spheres, which only some kinds have.
    private static bool Supports(DataSeries series, ChartPictureOptionsJson? pictures, bool? bubble3D, ChartFault fault)
    {
        if (pictures is not null && !ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.PictureOptions))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/pictureOptions", "Only bars and areas apply a picture in different ways.", "a bar, column or area series");
            return false;
        }

        if (bubble3D is not null && !ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Bubble3D))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/bubble3D", "Only bubbles are drawn as spheres.", "a bubble series");
            return false;
        }

        return true;
    }

    private static bool Markers(DataSeries series, ChartMarkerJson? marker, ChartFault fault)
    {
        if (marker is null || series.Group.Kind is ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Radar or ChartGroupKind.Stock)
        {
            return true;
        }

        fault(ChartErrorCodes.NotSupportedByKind, "/marker", "Only line, scatter, radar and stock series have markers.", "a series with markers");
        return false;
    }

    private static void Edit(SetSeriesFormatOperation operation, ChartFormatRequest request, Chart chart, ChartPath path, ChartFault fault)
    {
        DataSeries series = SeriesOf(chart, path);
        if (!Explosion(operation.Explosion, series, fault) || !Markers(series, operation.Marker, fault))
        {
            return;
        }

        if (!Supports(series, operation.PictureOptions, operation.Bubble3D, fault))
        {
            return;
        }

        if (operation.Shape is not null && series.Group is not BarChartGroup { Is3D: true })
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/shape", "Only 3-D bars have a shape.", "a 3-D bar series");
            return;
        }

        if (operation.Smooth is not null && !ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Smooth))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/smooth", "Only line, scatter and stock series can be smooth.", "a line, scatter or stock series");
            return;
        }

        if (!request.ApplyTo(series.Format, fault))
        {
            return;
        }

        if (operation.Marker is { } marker && !request.Marker(series.GetOrCreateMarker(), marker, fault))
        {
            return;
        }

        if (operation.Smooth is { } smoothGiven)
        {
            series.Smooth = smoothGiven;
        }

        if (operation.InvertIfNegative is { } invertIfNegativeGiven)
        {
            series.InvertIfNegative = invertIfNegativeGiven;
        }

        if (operation.InvertedFill?.Color is { } inverted)
        {
            series.InvertedFillColor = inverted;
        }

        if (operation.Explosion is { } explosionGiven)
        {
            series.Explosion = explosionGiven;
        }

        if (operation.Shape is { } shapeGiven)
        {
            series.Shape = shapeGiven;
        }

        if (operation.PictureOptions is { } pictures && pictures.TryChange(series.PictureOptions, "/pictureOptions", fault, out PictureOptions? changed))
        {
            series.PictureOptions = changed;
        }

        if (operation.Bubble3D is { } bubble3DGiven)
        {
            series.Bubble3D = bubble3DGiven;
        }
    }

    private static void Edit(SetPointFormatOperation operation, ChartFormatRequest request, Chart chart, ChartPath path, ChartFault fault)
    {
        DataSeries series = SeriesOf(chart, path);
        if (!Explosion(operation.Explosion, series, fault) || !Markers(series, operation.Marker, fault))
        {
            return;
        }

        if (!ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.PointFormats))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "The points of a surface have no formats of their own.", "a series of another type");
            return;
        }

        if (!Supports(series, operation.PictureOptions, operation.Bubble3D, fault))
        {
            return;
        }

        if (operation.Clear)
        {
            series.ClearPointFormat(path.Point);
        }

        if (operation.IsSubtotal is { } isSubtotal)
        {
            if (series.Group is not ExtendedChartGroup { Layout: ExtendedChartLayout.Waterfall })
            {
                fault(ChartErrorCodes.NotSupportedByKind, "/isSubtotal", "Only the points of a waterfall chart can be totals.", "a point of a waterfall chart");
                return;
            }

            series.Points[path.Point].IsSubtotal = isSubtotal;
        }

        if (operation is { Fill: null, Line: null, Effects: null, Marker: null, InvertIfNegative: null, Explosion: null, PictureOptions: null, Bubble3D: null })
        {
            return;
        }

        DataPointFormat point = series.GetOrCreatePointFormat(path.Point);
        if (!request.ApplyTo(point.Format, fault))
        {
            return;
        }

        if (operation.Marker is { } marker && !request.Marker(point.GetOrCreateMarker(), marker, fault))
        {
            return;
        }

        if (operation.InvertIfNegative is { } invertIfNegativeGiven)
        {
            point.InvertIfNegative = invertIfNegativeGiven;
        }

        if (operation.Explosion is { } explosionGiven)
        {
            point.Explosion = explosionGiven;
        }

        if (operation.PictureOptions is { } pictures && pictures.TryChange(point.PictureOptions, "/pictureOptions", fault, out PictureOptions? changed))
        {
            point.PictureOptions = changed;
        }

        if (operation.Bubble3D is { } bubble3DGiven)
        {
            point.Bubble3D = bubble3DGiven;
        }
    }
}
