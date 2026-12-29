// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The <c>General</c> number format (spec 16 section 6.13.7, FR-CHM-366). Text shows unchanged, booleans as <c>TRUE</c> and
/// <c>FALSE</c> and errors as their literals. Numbers are rounded to 15 significant digits (<see cref="DecimalDigits"/>) and then
/// shown in fixed notation when that fits the width of the mode with as many of their digits as the scientific form shows,
/// which has as many mantissa digits as fit and an exponent of at least two digits. Trailing zeros are removed. The width is 11
/// characters for <see cref="GeneralFormatMode.Cell"/>, a cell of standard width, and for <see cref="GeneralFormatMode.Chart"/>,
/// and 9 characters for <see cref="GeneralFormatMode.Axis"/>. It was measured with cells of Excel 16 and with the data labels and
/// axes of PowerPoint 16.118.1 for macOS (corpus/charts/numfmt/README.md).
/// </summary>
/// <remarks>
/// Where the chapter is silent: a number that is not finite (which no workbook can hold) shows as <c>#NUM!</c>. A minus sign counts
/// for the width of an axis, but not for that of a cell or of a data label.
/// </remarks>
internal static class GeneralFormatter
{
    /// <summary>The largest number of characters any <see cref="TryFormat(double, GeneralFormatMode, Span{char}, out int)"/> result has.</summary>
    internal const int MaxLength = 24;

    /// <summary>The text shown for a number that is not finite.</summary>
    internal const string NotFinite = "#NUM!";

    private const int CellWidth = 11;
    private const int AxisWidth = 9;

    // The characters of the scientific form that are not mantissa digits: the point, E, the sign and two digits of the exponent.
    private const int ScientificOverhead = 5;

    /// <summary>Formats a number.</summary>
    /// <param name="value">The number.</param>
    /// <param name="mode">The mode of the context.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public static string Format(double value, GeneralFormatMode mode)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        int length = Write(value, mode, buffer);
        return new string(buffer[..length]);
    }

    /// <summary>Formats a number into a buffer.</summary>
    /// <param name="value">The number.</param>
    /// <param name="mode">The mode of the context.</param>
    /// <param name="destination">The buffer. <see cref="MaxLength"/> characters always suffice.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <returns><see langword="true"/> when the text fits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public static bool TryFormat(double value, GeneralFormatMode mode, Span<char> destination, out int charsWritten)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        int length = Write(value, mode, buffer);
        if (length > destination.Length)
        {
            charsWritten = 0;
            return false;
        }

        buffer[..length].CopyTo(destination);
        charsWritten = length;
        return true;
    }

    /// <summary>Formats a text value: it shows unchanged.</summary>
    /// <param name="text">The text, or <see langword="null"/> for an empty value.</param>
    /// <returns>The text, or an empty string.</returns>
    public static string FormatText(string? text)
    {
        return text ?? string.Empty;
    }

    /// <summary>Formats a boolean.</summary>
    /// <param name="value">The boolean.</param>
    /// <returns><c>TRUE</c> or <c>FALSE</c>.</returns>
    public static string FormatBoolean(bool value)
    {
        return value ? "TRUE" : "FALSE";
    }

    /// <summary>Formats an error value: it shows as its literal, such as <c>#N/A</c>.</summary>
    /// <param name="literal">The error literal.</param>
    /// <returns>The literal.</returns>
    public static string FormatError(string literal)
    {
        ArgumentNullException.ThrowIfNull(literal);
        return literal;
    }

    private static int Write(double value, GeneralFormatMode mode, Span<char> buffer)
    {
        if (mode is not (GeneralFormatMode.Chart or GeneralFormatMode.Cell or GeneralFormatMode.Axis))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The General mode is not defined.");
        }

        if (!double.IsFinite(value))
        {
            NotFinite.AsSpan().CopyTo(buffer);
            return NotFinite.Length;
        }

        var digits = DecimalDigits.FromDouble(value);
        if (digits.IsZero)
        {
            buffer[0] = '0';
            return 1;
        }

        int length = 0;
        if (digits.IsNegative)
        {
            buffer[length++] = '-';
        }

        return length + WriteFitted(digits, mode == GeneralFormatMode.Axis ? AxisWidth - length : CellWidth, buffer[length..]);
    }

    private static int WriteFitted(DecimalDigits digits, int width, Span<char> buffer)
    {
        // The scientific form: the mantissa digits that the width leaves, one fewer with a three-digit exponent.
        int mantissa = width - ScientificOverhead;
        DecimalDigits scientific = digits.RoundToSignificant(mantissa);
        if (Math.Abs(scientific.Exponent) >= 100)
        {
            scientific = digits.RoundToSignificant(--mantissa);
        }

        // The fixed form: all the places that the width leaves, below the integer digits. A value below 1 needs room for as many of its digits as the mantissa would show.
        int integerDigits = digits.Exponent + 1;
        int decimals = integerDigits > 0 ? Math.Max(0, width - integerDigits - 1) : width - 2;
        bool fits = integerDigits <= width && (integerDigits > 0 || decimals + integerDigits >= Math.Min(mantissa, digits.TrimmedDigitCount));
        DecimalDigits fixedForm = default;
        if (fits)
        {
            fixedForm = digits.RoundToDecimals(decimals);
            fits = !fixedForm.IsZero && fixedForm.Exponent + 1 <= width;
        }

        return fits ? WriteFixed(fixedForm, buffer) : WriteScientific(scientific, buffer);
    }

    private static int WriteFixed(DecimalDigits digits, Span<char> buffer)
    {
        int length = 0;
        int lowest = Math.Min(digits.LowestPosition, 0);
        for (int position = Math.Max(digits.Exponent, 0); position >= lowest; position--)
        {
            if (position == -1)
            {
                buffer[length++] = '.';
            }

            buffer[length++] = (char)('0' + digits.DigitAt(position));
        }

        return length;
    }

    private static int WriteScientific(DecimalDigits digits, Span<char> buffer)
    {
        int length = 0;
        buffer[length++] = (char)('0' + digits.DigitAt(digits.Exponent));
        if (digits.TrimmedDigitCount > 1)
        {
            buffer[length++] = '.';
            for (int position = digits.Exponent - 1; position >= digits.LowestPosition; position--)
            {
                buffer[length++] = (char)('0' + digits.DigitAt(position));
            }
        }

        buffer[length++] = 'E';
        int exponent = digits.Exponent;
        buffer[length++] = exponent < 0 ? '-' : '+';
        exponent = Math.Abs(exponent);
        if (exponent >= 100)
        {
            buffer[length++] = (char)('0' + (exponent / 100));
        }

        buffer[length++] = (char)('0' + (exponent / 10 % 10));
        buffer[length++] = (char)('0' + (exponent % 10));
        return length;
    }
}
