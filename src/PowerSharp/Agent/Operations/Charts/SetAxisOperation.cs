// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Rotations are degrees, as the agent writes them (spec 16 section 12.3).

using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Spreadsheet;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>A number format of an axis or of data labels.</summary>
public sealed record ChartNumberFormatJson
{
    /// <summary>Gets the format code, such as <c>#,##0</c>.</summary>
    public required string Code { get; init; }

    /// <summary>Gets a value indicating whether the format follows the cells.</summary>
    public bool SourceLinked { get; init; }
}

/// <summary>Changes an axis (spec 16 section 12.3).</summary>
public sealed record SetAxisOperation() : DeckOperation("setAxis")
{
    /// <summary>Gets the ref of the axis.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the axis shows.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the title, or <see langword="null"/> to remove it.</summary>
    [JsonConverter(typeof(ChartElementOrNullConverter))]
    public JsonElement? Title { get; init; }

    /// <summary>Gets the minimum, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Min { get; init; }

    /// <summary>Gets the maximum, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Max { get; init; }

    /// <summary>Gets the major unit, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement MajorUnit { get; init; }

    /// <summary>Gets the minor unit, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement MinorUnit { get; init; }

    /// <summary>Gets the base of a logarithmic scale from 2 to 1000, or <see langword="null"/> for a linear one.</summary>
    [JsonConverter(typeof(ChartElementOrNullConverter))]
    public JsonElement? LogBase { get; init; }

    /// <summary>Gets a value indicating whether the axis runs from the largest value down.</summary>
    public bool? Reversed { get; init; }

    /// <summary>Gets the number format of the labels.</summary>
    public ChartNumberFormatJson? NumberFormat { get; init; }

    /// <summary>Gets where the tick labels are.</summary>
    [JsonConverter(typeof(ChartTickLabelPositionConverter))]
    public TickLabelPosition? TickLabelPosition { get; init; }

    /// <summary>Gets the major tick marks.</summary>
    [JsonConverter(typeof(ChartTickMarkConverter))]
    public TickMark? MajorTickMark { get; init; }

    /// <summary>Gets the minor tick marks.</summary>
    [JsonConverter(typeof(ChartTickMarkConverter))]
    public TickMark? MinorTickMark { get; init; }

    /// <summary>Gets the line of the axis, which its tick marks have too: what <c>setLine</c> takes. Its members change the declared line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the major gridlines: a boolean, or a line, which also shows them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [AcceptsNull]
    public JsonElement MajorGridlines { get; init; }

    /// <summary>Gets the minor gridlines: a boolean, or a line, which also shows them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [AcceptsNull]
    public JsonElement MinorGridlines { get; init; }

    /// <summary>Gets where the other axis crosses: <c>autoZero</c>, <c>max</c>, <c>min</c> or a number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Crosses { get; init; }

    /// <summary>Gets the display units: <c>none</c>, a built-in name such as <c>thousands</c>, or a number above 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement DisplayUnits { get; init; }

    /// <summary>Gets a value indicating whether the axis names its display unit; <see langword="true"/> for a unit that <see cref="DisplayUnits"/> sets when left out.</summary>
    public bool? ShowDisplayUnitsLabel { get; init; }

    /// <summary>Gets the rotation of the tick labels in degrees from -90 to 90.</summary>
    public double? LabelRotation { get; init; }

    /// <summary>Gets every how many categories a label shows, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement TickLabelSkip { get; init; }

    /// <summary>Gets every how many categories a tick mark shows, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement TickMarkSkip { get; init; }

    /// <summary>Gets the kind of a category axis: <c>text</c>, <c>date</c> or <c>auto</c>.</summary>
    public string? CategoryType { get; init; }

    /// <summary>Gets the base unit of a date axis.</summary>
    [JsonConverter(typeof(ChartTimeUnitConverter))]
    public TimeUnit? BaseTimeUnit { get; init; }

    /// <summary>Gets what the major unit of a date axis counts. An axis whose major unit is automatic gets one of 1.</summary>
    [JsonConverter(typeof(ChartTimeUnitConverter))]
    public TimeUnit? MajorTimeUnit { get; init; }

    /// <summary>Gets what the minor unit of a date axis counts. An axis whose minor unit is automatic gets one of 1.</summary>
    [JsonConverter(typeof(ChartTimeUnitConverter))]
    public TimeUnit? MinorTimeUnit { get; init; }

    /// <summary>Gets where a value axis crosses the categories: between two of them, or in the middle of one.</summary>
    [JsonConverter(typeof(ChartCrossBetweenConverter))]
    public CrossBetween? CrossBetween { get; init; }

    /// <summary>Gets a value indicating whether the levels of the categories are drawn as one label.</summary>
    public bool? NoMultiLevelLabels { get; init; }

    /// <summary>Gets the alignment of the labels of a category axis that have several lines.</summary>
    [JsonConverter(typeof(ChartLabelAlignmentConverter))]
    public LabelAlignment? LabelAlignment { get; init; }

    /// <summary>Gets the distance of the labels of a category axis from it, from 0 to 1000 percent of the usual one.</summary>
    public int? LabelOffset { get; init; }

    /// <summary>Gets the side of the plot area the axis is on.</summary>
    [JsonConverter(typeof(ChartAxisPositionConverter))]
    public AxisPosition? Position { get; init; }

    /// <summary>Gets the font size of the labels in points.</summary>
    public double? FontSize { get; init; }
}

internal static class SetAxisOperations
{
    private sealed record Lines(LineRequest? Axis, LineRequest? Major, LineRequest? Minor);

    private static readonly ConditionalWeakTable<SetAxisOperation, Lines> s_lines = [];

    public static void Validate(SetAxisOperation operation, ValidationContext context)
    {
        int errors = context.Errors.Count;
        var reader = new SpecReader(context);
        var lines = new Lines(
            operation.Line is { } own ? LineRequest.Parse(reader, own.Value, "/line") : null,
            Read(reader, operation.MajorGridlines, "/majorGridlines"),
            Read(reader, operation.MinorGridlines, "/minorGridlines"));
        if (context.Errors.Count != errors)
        {
            return;
        }

        s_lines.AddOrUpdate(operation, lines);
        if (TryPath(context, operation.Target) is not { } path)
        {
            return;
        }

        if (path.Node is not ChartAxis)
        {
            Report(
                context, ChartErrorCodes.AxisNotFound, "/target", "The target is not an axis.", operation.Target, path.Node.GetType().Name, "an axis",
                "Use a ref such as .../chart/axis:value; a secondary axis is made with setSeriesType and the axis group secondary.");
            return;
        }

        _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, lines, chart, at, fault));
    }

    public static void Apply(SetAxisOperation operation, ApplyContext context)
    {
        Lines lines = s_lines.TryGetValue(operation, out Lines? found) ? found : throw new InvalidOperationException("The lines were not parsed.");
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, lines, chart, at, fault));
    }

    // A boolean and nothing at all have no line.
    private static LineRequest? Read(SpecReader reader, JsonElement value, string pointer)
    {
        return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False ? null : LineRequest.Parse(reader, value, pointer);
    }

    private static bool Shows(JsonElement value, ChartLines? present)
    {
        return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? present is not null : value.ValueKind != JsonValueKind.False;
    }

    /// <summary>Checks a format code and gives it to the model.</summary>
    public static AxisNumberFormat? Format(ChartNumberFormatJson format, string pointer, ChartFault fault)
    {
        var code = NumberFormatCode.Parse(format.Code);
        if (code.Errors.Count > 0)
        {
            fault(ChartErrorCodes.InvalidNumberFormat, pointer + "/code", "The number format code is not valid.", "a number format code", format.Code, code.Errors[0].ToString());
            return null;
        }

        return new AxisNumberFormat(format.Code, format.SourceLinked);
    }

    // A number, or null for auto; false after a fault.
    private static bool TryAuto(JsonElement value, string pointer, ChartFault fault, out double? number)
    {
        number = null;
        if (value.ValueKind == JsonValueKind.Number)
        {
            number = value.GetDouble();
            if (double.IsFinite(number.Value))
            {
                return true;
            }
        }
        else if (value.ValueKind == JsonValueKind.String && value.GetString() == "auto")
        {
            return true;
        }

        fault(ChartErrorCodes.OutOfRange, pointer, "Give a number or auto.", "a number or auto", value.ToString());
        return false;
    }

    private static void Edit(SetAxisOperation operation, Lines lines, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartAxis axis = chart.PlotArea.GetAxis(path.Axis!.Value)!;
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault) || !CheckExtended(operation, chart, fault) || !EditScale(operation, axis, fault))
        {
            return;
        }

        if (operation.Visible is { } visible)
        {
            // The file of an extended chart has hidden axes in place of deleted ones.
            if (chart.Kind == ChartKind.Extended)
            {
                axis.IsHidden = !visible;
            }
            else
            {
                axis.IsDeleted = !visible;
            }
        }

        if (operation.Title is { ValueKind: JsonValueKind.Null })
        {
            axis.RemoveTitle();
        }
        else if (operation.Title is { } title)
        {
            if (title.ValueKind != JsonValueKind.String)
            {
                fault(ChartErrorCodes.DataShapeInvalid, "/title", "The title is a string or null.", "a string", title.ValueKind.ToString());
                return;
            }

            _ = axis.SetTitle(title.GetString()!);
        }

        if (operation.NumberFormat is { } format)
        {
            if (Format(format, "/numberFormat", fault) is not { } code)
            {
                return;
            }

            axis.NumberFormat = code;
        }

        axis.TickLabelPosition = operation.TickLabelPosition ?? axis.TickLabelPosition;
        axis.MajorTickMark = operation.MajorTickMark ?? axis.MajorTickMark;
        axis.MinorTickMark = operation.MinorTickMark ?? axis.MinorTickMark;
        axis.SetGridlines(Shows(operation.MajorGridlines, axis.MajorGridlines), Shows(operation.MinorGridlines, axis.MinorGridlines));
        foreach ((LineRequest? line, ChartElementFormat? target) in new[] { (lines.Axis, axis.Format), (lines.Major, axis.MajorGridlines?.Format), (lines.Minor, axis.MinorGridlines?.Format) })
        {
            if (line is not null && target is not null)
            {
                target.Line = line.Change(target.Line);
            }
        }

        if (operation.LabelRotation is { } degrees)
        {
            if (!(degrees >= -90 && degrees <= 90))
            {
                fault(ChartErrorCodes.OutOfRange, "/labelRotation", "The rotation of labels is from -90 to 90 degrees.", "-90 to 90", Say($"{degrees}"));
                return;
            }

            axis.TickLabelRotation = Angle.FromDegrees(degrees);
        }

        if (operation.Position is { } position)
        {
            axis.Position = position;
        }

        _ = ChartTextSupport.Format(axis, new RunFormatJson { Size = operation.FontSize });
    }

    // An axis of an extended chart has bounds, units and tick marks, but nothing in the file for the rest (spec 16 table 5.11.5).
    private static bool CheckExtended(SetAxisOperation operation, Chart chart, ChartFault fault)
    {
        if (chart.Kind != ChartKind.Extended)
        {
            return true;
        }

        string? pointer = operation switch
        {
            { LogBase: { ValueKind: not JsonValueKind.Null } } => "/logBase",
            { Reversed: true } => "/reversed",
            { Crosses.ValueKind: not JsonValueKind.Undefined } => "/crosses",
            { Position: not null } => "/position",
            { TickLabelSkip.ValueKind: JsonValueKind.Number } => "/tickLabelSkip",
            { TickMarkSkip.ValueKind: JsonValueKind.Number } => "/tickMarkSkip",
            { BaseTimeUnit: not null } => "/baseTimeUnit",
            { MajorTimeUnit: not null } => "/majorTimeUnit",
            { MinorTimeUnit: not null } => "/minorTimeUnit",
            { CrossBetween: not null } => "/crossBetween",
            { NoMultiLevelLabels: not null } => "/noMultiLevelLabels",
            { LabelAlignment: not null } => "/labelAlignment",
            { LabelOffset: not null } => "/labelOffset",
            { CategoryType: "date" } => "/categoryType",
            { DisplayUnits.ValueKind: JsonValueKind.Number } => "/displayUnits",
            _ => null,
        };
        if (pointer is not null)
        {
            fault(ChartErrorCodes.ExtendedNotSupported, pointer, "An axis of an extended chart does not have this property.", "min, max, majorUnit, minorUnit, a named display unit, tick marks, gridlines, title or format");
        }

        return pointer is null;
    }

    // What the element of the axis in the file has no place for would be lost with the save (spec 16 table 5.7.2).
    private static bool CheckKind(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        bool isCategory = axis.Kind == AxisKind.Category;
        bool isDate = axis.Kind == AxisKind.Date;
        foreach ((bool isGiven, string pointer, bool fits, string expected) in new[]
        {
            (operation.BaseTimeUnit is not null, "/baseTimeUnit", isDate, "a date axis, which categoryType makes"),
            (operation.MajorTimeUnit is not null, "/majorTimeUnit", isDate, "a date axis, which categoryType makes"),
            (operation.MinorTimeUnit is not null, "/minorTimeUnit", isDate, "a date axis, which categoryType makes"),
            (operation.CrossBetween is not null, "/crossBetween", axis.Kind == AxisKind.Value, "a value axis"),
            (operation.NoMultiLevelLabels is not null, "/noMultiLevelLabels", isCategory, "a category axis with texts"),
            (operation.LabelAlignment is not null, "/labelAlignment", isCategory, "a category axis with texts"),
            (operation.LabelOffset is not null, "/labelOffset", isCategory || isDate, "a category or date axis"),
        })
        {
            if (isGiven && !fits)
            {
                fault(ChartErrorCodes.NotSupportedByKind, pointer, "The property does not apply to this kind of axis.", expected, axis.Kind.ToString());
                return false;
            }
        }

        return true;
    }

    private static bool EditScale(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        if (!EditCategoryType(operation, axis, fault) || !CheckKind(operation, axis, fault))
        {
            return false;
        }

        bool isValue = axis.Kind is AxisKind.Value or AxisKind.Date;
        foreach ((JsonElement given, string pointer, bool wantsValue) in new[]
        {
            (operation.Min, "/min", true), (operation.Max, "/max", true), (operation.MajorUnit, "/majorUnit", true), (operation.MinorUnit, "/minorUnit", true),
            (operation.LogBase ?? default, "/logBase", true), (operation.DisplayUnits, "/displayUnits", true),
            (operation.TickLabelSkip, "/tickLabelSkip", false), (operation.TickMarkSkip, "/tickMarkSkip", false),
        })
        {
            if (given.ValueKind != JsonValueKind.Undefined && wantsValue != (wantsValue ? isValue : axis.Kind == AxisKind.Value))
            {
                fault(
                    ChartErrorCodes.NotSupportedByKind, pointer, "The property does not apply to this kind of axis.",
                    wantsValue ? "a value or date axis" : "a category or series axis", axis.Kind.ToString());
                return false;
            }
        }

        AxisScaling scaling = axis.Scaling;
        if (operation.Min.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.Min, "/min", fault, out double? minimum))
            {
                return false;
            }

            scaling = scaling with { Minimum = minimum };
        }

        if (operation.Max.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.Max, "/max", fault, out double? maximum))
            {
                return false;
            }

            scaling = scaling with { Maximum = maximum };
        }

        if (operation.LogBase is { } logText)
        {
            double? logBase = logText.ValueKind == JsonValueKind.Number ? logText.GetDouble() : null;
            if (logText.ValueKind != JsonValueKind.Null && !(logBase >= 2 && logBase <= 1000))
            {
                fault(ChartErrorCodes.OutOfRange, "/logBase", "The base of a logarithmic scale is from 2 to 1000, or null.", "2 to 1000 or null", logText.ToString());
                return false;
            }

            scaling = scaling with { LogBase = logBase };
        }

        if (operation.Reversed is { } reversed)
        {
            scaling = scaling with { Orientation = reversed ? AxisOrientation.MaxMin : AxisOrientation.MinMax };
        }

        if (scaling.Minimum >= scaling.Maximum)
        {
            fault(ChartErrorCodes.OutOfRange, operation.Min.ValueKind == JsonValueKind.Undefined ? "/max" : "/min", "The minimum of an axis is less than its maximum.", "min less than max");
            return false;
        }

        if (scaling != axis.Scaling)
        {
            axis.Scaling = scaling;
        }

        if (operation.MajorUnit.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.MajorUnit, "/majorUnit", fault, out double? major))
            {
                return false;
            }

            axis.MajorUnit = major;
        }

        if (operation.MinorUnit.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.MinorUnit, "/minorUnit", fault, out double? minor))
            {
                return false;
            }

            axis.MinorUnit = minor;
        }

        return EditTimeUnits(operation, axis, fault) && EditSkips(operation, axis, fault) && EditLabels(operation, axis, fault) && EditCrossing(operation, axis, fault) && EditUnits(operation, axis, fault);
    }

    private static bool EditSkips(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        foreach ((JsonElement given, string pointer, bool labels) in new[] { (operation.TickLabelSkip, "/tickLabelSkip", true), (operation.TickMarkSkip, "/tickMarkSkip", false) })
        {
            if (given.ValueKind == JsonValueKind.Undefined)
            {
                continue;
            }

            if (!TryAuto(given, pointer, fault, out double? number))
            {
                return false;
            }

            if (number is { } skip && !(skip >= 1 && skip <= int.MaxValue && skip == Math.Floor(skip)))
            {
                fault(ChartErrorCodes.OutOfRange, pointer, "A skip is a whole number of 1 or more, or auto.", "1 or more", given.ToString());
                return false;
            }

            if (labels)
            {
                axis.TickLabelSkip = (int?)number;
            }
            else
            {
                axis.TickMarkSkip = (int?)number;
            }
        }

        return true;
    }

    private static bool EditLabels(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        if (operation.LabelOffset is { } offset)
        {
            if (offset is < 0 or > 1000)
            {
                fault(ChartErrorCodes.OutOfRange, "/labelOffset", "The distance of the labels is from 0 to 1000 percent.", "0 to 1000", Say($"{offset}"));
                return false;
            }

            axis.LabelOffset = offset;
        }

        axis.LabelAlignment = operation.LabelAlignment ?? axis.LabelAlignment;
        axis.NoMultiLevelLabels = operation.NoMultiLevelLabels ?? axis.NoMultiLevelLabels;
        return true;
    }

    // A time unit says what a unit counts, so an automatic unit has none (FR-CHM-104).
    private static bool EditTimeUnits(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        foreach ((JsonElement unit, TimeUnit? given, string pointer) in new[] { (operation.MajorUnit, operation.MajorTimeUnit, "/majorTimeUnit"), (operation.MinorUnit, operation.MinorTimeUnit, "/minorTimeUnit") })
        {
            if (unit.ValueKind == JsonValueKind.String && given is not null)
            {
                fault(ChartErrorCodes.OutOfRange, pointer, "An automatic unit has no time unit.", "a number as the unit, or no time unit", given.ToString());
                return false;
            }
        }

        axis.BaseTimeUnit = operation.BaseTimeUnit ?? axis.BaseTimeUnit;
        if (operation.MajorTimeUnit is { } major)
        {
            axis.MajorUnit ??= 1;
            axis.MajorTimeUnit = major;
        }
        else if (axis.Kind == AxisKind.Date && axis.MajorUnit is null)
        {
            axis.MajorTimeUnit = null;
        }

        if (operation.MinorTimeUnit is { } minor)
        {
            axis.MinorUnit ??= 1;
            axis.MinorTimeUnit = minor;
        }
        else if (axis.Kind == AxisKind.Date && axis.MinorUnit is null)
        {
            axis.MinorTimeUnit = null;
        }

        return true;
    }

    // Comes first, because units are for a date axis and skips for one with texts.
    private static bool EditCategoryType(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        switch (operation.CategoryType)
        {
            case null:
                return true;
            case "text":
                axis.SetCategoryKind(AxisKind.Category);
                return true;
            case "date":
                axis.SetCategoryKind(AxisKind.Date);
                return true;
            case "auto":
                axis.SetCategoryKindAutomatically();
                return true;
            default:
                fault(ChartErrorCodes.OutOfRange, "/categoryType", "The category type is text, date or auto.", "text, date or auto", operation.CategoryType);
                return false;
        }
    }

    /// <summary>The name of a crossing, as the operation takes it and views show it.</summary>
    internal static string CrossesName(AxisCrosses crosses)
    {
        return crosses switch
        {
            AxisCrosses.Maximum => "max",
            AxisCrosses.Minimum => "min",
            _ => "autoZero",
        };
    }

    private static bool EditCrossing(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        axis.CrossBetween = operation.CrossBetween ?? axis.CrossBetween;
        JsonElement given = operation.Crosses;
        if (given.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        if (given.ValueKind == JsonValueKind.Number)
        {
            axis.Crosses = AxisCrosses.Value;
            axis.CrossesAt = given.GetDouble();
            return true;
        }

        AxisCrosses? crosses = given.ValueKind == JsonValueKind.String
            ? given.GetString() switch { "autoZero" => AxisCrosses.AutoZero, "max" => AxisCrosses.Maximum, "min" => AxisCrosses.Minimum, _ => null }
            : null;
        if (crosses is not { } value)
        {
            fault(ChartErrorCodes.OutOfRange, "/crosses", "The crossing is autoZero, max, min or a number.", "autoZero, max, min or a number", given.ToString());
            return false;
        }

        axis.CrossesAt = null;
        axis.Crosses = value;
        return true;
    }

    private static bool EditUnits(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        JsonElement given = operation.DisplayUnits;
        if (given.ValueKind == JsonValueKind.Undefined)
        {
            if (operation.ShowDisplayUnitsLabel is not { } shows)
            {
                return true;
            }

            if (axis.DisplayUnits is not { } units)
            {
                fault(ChartErrorCodes.NotSupportedByKind, "/showDisplayUnitsLabel", "The axis has no display unit to name.", "displayUnits in the same operation", null);
                return false;
            }

            units.ShowLabel = shows;
            return true;
        }

        bool names = operation.ShowDisplayUnitsLabel ?? true;

        if (given.ValueKind == JsonValueKind.Number && given.GetDouble() > 0 && double.IsFinite(given.GetDouble()))
        {
            axis.DisplayUnits = new DisplayUnits(given.GetDouble(), names);
            return true;
        }

        if (given.ValueKind == JsonValueKind.String)
        {
            string name = given.GetString()!;
            if (name == "none")
            {
                axis.DisplayUnits = null;
                return true;
            }

            if (name.Length > 0 && char.IsAsciiLetter(name[0]) && !name.Contains(',', StringComparison.Ordinal) && Enum.TryParse(name, ignoreCase: true, out BuiltInDisplayUnit unit))
            {
                axis.DisplayUnits = new DisplayUnits(unit, names);
                return true;
            }
        }

        fault(ChartErrorCodes.OutOfRange, "/displayUnits", "The display units are none, a built-in name or a number above 0.", "none, thousands, millions, ... or a number", given.ToString());
        return false;
    }
}
