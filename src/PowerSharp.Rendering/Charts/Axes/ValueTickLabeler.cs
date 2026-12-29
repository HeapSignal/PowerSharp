// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Writes the labels of the ticks of an axis with a scale (T17.08.01, FR-CHR-050, FR-CHR-056). Every major tick has one: when they do not fit, the scale has larger units.</summary>
internal sealed class ValueTickLabeler
{
    // The widths that decide about collisions are those of plain digits, also where the label has an exponent.
    private static readonly NumberFormatCode s_digits = NumberFormatCode.Parse("0.###############");

    private readonly NumberFormatCode _code;
    private readonly bool _isGeneral;
    private readonly NumberFormatContext _context;
    private readonly NumberFormatContext _cell;

    /// <summary>Initializes the labeler.</summary>
    /// <param name="formatCode">The number format of the axis, or that of its values when it is linked to them.</param>
    /// <param name="date1904">Whether dates count from 1904.</param>
    internal ValueTickLabeler(string formatCode, bool date1904)
    {
        _code = NumberFormatCode.Parse(formatCode);
        _isGeneral = string.Equals(formatCode, "General", StringComparison.OrdinalIgnoreCase);
        _context = new NumberFormatContext(NumberFormatCulture.Invariant, date1904 ? DateSystem.Excel1904 : DateSystem.Excel1900, GeneralFormatMode.Axis);
        _cell = _context with { GeneralMode = GeneralFormatMode.Cell };
    }

    /// <summary>Chooses the number format of an axis (FR-CHR-050).</summary>
    /// <param name="declared">The format of the axis, or <see langword="null"/>.</param>
    /// <param name="isLinked">Whether the axis takes the format of its values.</param>
    /// <param name="source">The format of the values of the first series on the axis, or <see langword="null"/>.</param>
    /// <param name="isPercent">Whether the axis shows shares of 100 percent.</param>
    internal static string GetFormatCode(string? declared, bool isLinked, string? source, bool isPercent)
    {
        bool isOwn = declared is not null && !isLinked;
        return isOwn ? declared! : isPercent ? "0%" : source ?? declared ?? "General";
    }

    /// <summary>Gets the label of a value in the display unit of the axis.</summary>
    internal string GetLabel(double value, double displayUnitDivisor = 1)
    {
        return NumberFormatter.Format(DisplayUnitDivisors.LabelValue(value, displayUnitDivisor), _code, _context).Text;
    }

    /// <summary>Gets the text whose width decides about collisions on a horizontal axis: in the general format all digits, also where the label has an exponent; else the label.</summary>
    internal string GetMeasuredText(double value, double displayUnitDivisor = 1)
    {
        return _isGeneral ? NumberFormatter.Format(DisplayUnitDivisors.LabelValue(value, displayUnitDivisor), s_digits, _context).Text.TrimEnd('.') : GetLabel(value, displayUnitDivisor);
    }

    /// <summary>
    /// Gets the texts that take room at the ends of a horizontal axis. PowerPoint measures the values without the display unit, the lowest one as a label and the highest one as a cell, which has
    /// two characters more: the label 1E+10 has the room of 10000000000.
    /// </summary>
    internal (string Lowest, string Highest) GetEndTexts(double lowest, double highest)
    {
        return (GetLabel(lowest), NumberFormatter.Format(highest, _code, _cell).Text);
    }

    /// <summary>Gets the labels of ticks.</summary>
    internal string[] GetLabels(double[] ticks, AxisScale scale)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentNullException.ThrowIfNull(scale);
        return Array.ConvertAll(ticks, tick => GetLabel(tick, scale.DisplayUnitDivisor));
    }
}
