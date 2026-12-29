// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The codecs of attribute values (spec 04 sections 4.11 to 4.13 and 6.12; T04.13.01, TR-CORE-008, FR-CORE-340): one target for each codec of <see cref="OoxmlValues"/>,
/// <see cref="HexBinaryText"/>, <see cref="Base64Text"/>, <see cref="LanguageTag"/> and <see cref="OdfLength"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> The bytes are read twice: as UTF-8, which gives text as an XML reader gives it, and as UTF-16 code units, which gives every code unit, also halves of
/// surrogate pairs. Codecs that read UTF-8 get the bytes themselves too. A codec of several attributes takes the parts between semicolons.
/// </para>
/// <para>
/// <b>What is judged.</b> No codec throws. The status is a defined one, and the diagnostic code is there exactly when the status asks for one. A value that was read is
/// written the same in UTF-16 and in UTF-8 and without a further limit, and what was written is read as the same value with the status <see cref="ValueParseStatus.Ok"/>.
/// Time is judged by the engine.
/// </para>
/// </remarks>
internal sealed class ValueCodecTarget : IFuzzTarget
{
    private const char Separator = ';';

    // The longest text that is read as a number (FR-CORE-239).
    private const int LongestNumber = 256;

    private static readonly string[] s_numbers =
    [
        "0", "-0", "+5", "12700000", "-5400000", "007", "12.0", "12.5", ".5", "12.", "255", "2147483647", "2147483648", "-2147483649", "4294967295", "9223372036854775807", "9223372036854775808", "-9223372036854775809",
        " 914400\r\n", "9 1", "\u0661\u0662", "1e3", "", " ", "-", "0x10", "1,000",
    ];

    private readonly Judge _judge;

    private ValueCodecTarget(string name, Judge judge, string[] seeds, params string[] dictionary)
    {
        Name = "value-" + name;
        _judge = judge;
        Dictionary = dictionary;

        // Each seed in both encodings: mutations of the second one stay text for the reader of UTF-16.
        Seeds = [.. seeds.SelectMany(static seed => (byte[][])[Encoding.UTF8.GetBytes(seed), Encoding.Unicode.GetBytes(seed)]).Where(static seed => seed.Length > 0).Select(static seed => new ReadOnlyMemory<byte>(seed))];
    }

    private delegate void Judge(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record);

    private delegate ValueParseResult<T> Parser<T>(ReadOnlySpan<char> text);

    private delegate bool CharFormatter<T>(T value, Span<char> destination, out int written);

    private delegate bool ByteFormatter<T>(T value, Span<byte> destination, out int written);

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; }

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <summary>Creates one target for each codec.</summary>
    /// <returns>The targets, whose names begin with <c>value-</c>.</returns>
    public static IEnumerable<ValueCodecTarget> CreateAll()
    {
        string[] signs = ["-", "+", ".", "0", "9", " ", "\t"];
        string[] units = ["cm", "mm", "in", "pt", "pc", "pi", "px", "CM", "em", "-", "+", ".", "0", "9223372036854775807"];

        yield return new ValueCodecTarget("boolean", JudgeBoolean, ["true", "false", "1", "0", " true ", "TRUE", "True", "yes", "tr ue", "", "2"], "true", "false", "1", "0", " ");
        yield return new ValueCodecTarget("onoff", JudgeOnOff, ["on", "off", "true", "false", "1", "0", "On", "\ton\n", "yes", ""], "on", "off", "true", "false", " ");
        yield return new ValueCodecTarget("vml-boolean", JudgeVmlBoolean, ["t", "f", "true", "false", "True", "False", "T", "1", "", " "], "t", "f", "True", "False", " ");
        yield return new ValueCodecTarget("integer", JudgeInteger, s_numbers, signs);
        yield return new ValueCodecTarget("decimal", JudgeDecimal, [.. s_numbers, "79228162514264337593543950335", "79228162514264337593543950336", "0.0000000000000000000000000001", "0.00000000000000000000000000005", "1.23456789012345678901234567890"], signs);
        yield return new ValueCodecTarget("double", JudgeDouble, [.. s_numbers, "INF", "-INF", "+INF", "NaN", "Infinity", "1.7976931348623157E308", "1E309", "4.9E-324", "1e-400", "0.1", "1E21", "-1.5e-7", "1E", "E5"], [.. signs, "E", "e", "INF", "NaN", "E308", "E-324"]);
        yield return new ValueCodecTarget("coordinate", JudgeCoordinate, [.. s_numbers, "2.54cm", "-1in", "72pt", "27273042316900", "27273042316901", "-27273042329601", "20116801", "12.7mm", "1pi", "1px"], units);
        yield return new ValueCodecTarget("measure", JudgeMeasure, ["2.54cm", "-1in", "72pt", "6pc", "6pi", "25.4mm", "0in", "1.cm", ".5cm", "+1cm", "1CM", "1 cm", "99999999999999999999in", "914400", "", "1em"], units);
        yield return new ValueCodecTarget("angle", JudgeAngle, [.. s_numbers, "21600000", "21599999", "-1", "5400000", "-5400000", "10800000", "10800001"], signs);
        yield return new ValueCodecTarget("percentage", JudgePercentage, [.. s_numbers, "50%", "-12.5%", "33.333%", "33.3335%", "100000", "100001", "+5%", ".5%", "5.%", "5 %", "%", "2147483.648%"], [.. signs, "%", "%%"]);
        yield return new ValueCodecTarget("hex-color", JudgeHexColor, ["4472C4", "4472c4", " FFFFFF ", "#4472C4", "FFF", "4472C4FF", "4472CG", ""], "00", "FF", "#", " ");
        yield return new ValueCodecTarget("hex-binary", JudgeHexBinary, ["00FF10", "0a 0B\r\n0c", "0", "xx", "", "0 1", "\uFF10\uFF11"], "00", "FF", " ", "\n");
        yield return new ValueCodecTarget("base64", JudgeBase64, ["AQID", "AQI=", "AQ==", "A Q\r\nID", "AQ", "AQ=", "AQ==AQ==", "+/+/", "-_", "", "===="], "=", "==", "+/", " ", "\n", "AAAA");
        yield return new ValueCodecTarget("guid", JudgeGuid, ["{5940675A-B579-460E-94D1-54222C63F5DA}", "5940675a-b579-460e-94d1-54222c63f5da", "(5940675A-B579-460E-94D1-54222C63F5DA)", "{5940675AB579460E94D154222C63F5DA}", "{5940675A-B579-460E-94D1-54222C63F5DA", ""], "{", "}", "-", "0000", "(", ")");
        yield return new ValueCodecTarget("language", JudgeLanguage, ["en-US", "zh-Hant-TW", "sl-rozaj-biske", "de-DE-u-co-phonebk", "x-private", "i-klingon", "0409", "en_US", " en", "en--US", ""], "-", "x-", "u-", "Hant", "1996", "i-");
        yield return new ValueCodecTarget("xstring", JudgeXstring, ["plain", "a_x000D_b", "_x005F_x0041_", "_xD83D__xDE00_", "_xD800_", "_x00G1_", "_x41_", "\u0001", "_x0041\u0001", "a_", "\uD83D\uDE00", ""], "_x", "_x005F_", "_xD83D_", "_xDE00_", "_x0000_", "_", "\u0001");
        yield return new ValueCodecTarget("w3c-datetime", JudgeDateTime, ["2026-12-28T18:50:00Z", "2026-12-28T18:50:00.1234567+01:00", "2026-12-28T18:50", "2026-12-28", "2026-12", "2026", "0001-01-01T00:00:00+14:00", "9999-12-31T23:59:59.99999999Z", "2024-02-29", "2026-02-29", "2026-12-28t18:50:00z", "2026-12-28T24:00:00Z", ""], "T", "Z", "-", ":", "+14:00", "-14:00", ".9999999999", "0001", "9999", "02-29");
        yield return new ValueCodecTarget("odf-length", JudgeOdfLength, ["1.27cm", "96px", ".5in", "5.mm", "1.5CM", "+2pt", "-3pc", "1em", "50%", "99999999999999999999cm", "", "5"], units);
        yield return new ValueCodecTarget("composite", JudgeComposite, ["0;0", "914400;-914400", "1in;2.54cm", "12.5;x", ";", "1;2;3;4", "25000;-25000;50%;", "2147483648;1", "1;0", "3;4"], ";", "%", "in", "-", "100000", "2147483647");
    }

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var record = new Record();
        string text = TextInput.Decode(input);
        _judge(text, input, record);
        record.EndReading(text.Length);
        ReadOnlySpan<char> units = MemoryMarshal.Cast<byte, char>(input);
        _judge(units, Encoding.UTF8.GetBytes(units.ToArray()), record);
        record.EndReading(units.Length);
        return new FuzzRunResult(record.Accepted, record.Outcome, ZipFuzz.HashOf(record.Digest));
    }

    private static void JudgeBoolean(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);
        if (record.Add(result, "boolean"))
        {
            Again(result.Value, Write(result.Value, OoxmlValues.TryFormatBoolean, OoxmlValues.TryFormatBoolean, record), OoxmlValues.ParseBoolean);
            Again(result.Value, Write(result.Value, OoxmlValues.TryFormatBooleanWords, OoxmlValues.TryFormatBooleanWords, record), OoxmlValues.ParseBoolean);
        }
    }

    private static void JudgeOnOff(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (OoxmlValueSyntax syntax in Enum.GetValues<OoxmlValueSyntax>())
        {
            ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, syntax);
            if (record.Add(result, "on/off"))
            {
                Again(result.Value, Write(result.Value, OoxmlValues.TryFormatBoolean, OoxmlValues.TryFormatBoolean, record), again => OoxmlValues.ParseOnOff(again, syntax));
            }
        }
    }

    private static void JudgeVmlBoolean(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (bool allowBlank in (bool[])[false, true])
        {
            ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank);
            if (record.Add(result, "VML boolean"))
            {
                string written = result.Value is { } value ? Write(value, OoxmlValues.TryFormatBooleanWords, OoxmlValues.TryFormatBooleanWords, record) : string.Empty;
                Again(result.Value, written, again => OoxmlValues.ParseVmlTrueFalse(again, allowBlank));
            }
        }
    }

    private static void JudgeInteger(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (ParseStrictness strictness in Enum.GetValues<ParseStrictness>())
        {
            foreach ((long min, long max) in ((long, long)[])[(long.MinValue, long.MaxValue), (int.MinValue, int.MaxValue), (0, uint.MaxValue), (1, 255)])
            {
                ValueParseResult<long> result = OoxmlValues.ParseInteger(text, min, max, strictness);
                if (!record.Add(result, "integer"))
                {
                    continue;
                }

                if (result.Value < min || result.Value > max)
                {
                    throw Invariant($"The integer {result.Value} is not in the range from {min} to {max} (FR-CORE-236).");
                }

                Again(result.Value, Write(result.Value, InvariantFormat.TryFormat, InvariantFormat.TryFormat, record), again => OoxmlValues.ParseInteger(again, min, max, strictness));
            }
        }
    }

    private static void JudgeDecimal(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);
        if (record.Add(result, "decimal"))
        {
            Again(result.Value, Write(result.Value, InvariantFormat.TryFormat, InvariantFormat.TryFormat, record), OoxmlValues.ParseDecimal);
        }
    }

    private static void JudgeDouble(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);
        if (!record.Add(result, "double"))
        {
            return;
        }

        foreach (DoubleField field in Enum.GetValues<DoubleField>())
        {
            string written = Write(result.Value, (double value, Span<char> to, out int length) => InvariantFormat.TryFormat(value, field, to, out length), (double value, Span<byte> to, out int length) => InvariantFormat.TryFormat(value, field, to, out length), record);
            if (field == DoubleField.XsdDouble)
            {
                // Equals tells neither the two zeros nor two NaN apart; the text does the first.
                Again(result.Value, written, OoxmlValues.ParseDouble);
            }
            else if (OoxmlValues.ParseDouble(written).Status != (written.Length <= LongestNumber ? ValueParseStatus.Ok : ValueParseStatus.Invalid))
            {
                // An xsd:decimal has no exponent, so that the largest and the smallest doubles are longer than a number may be (FR-CORE-239).
                throw Invariant($"The double '{written}' written for {field} is not read again.");
            }
        }
    }

    private static void JudgeCoordinate(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (CoordinateType type in Enum.GetValues<CoordinateType>())
        {
            foreach (ParseStrictness strictness in Enum.GetValues<ParseStrictness>())
            {
                ValueParseResult<Length> result = OoxmlValues.ParseCoordinate(text, type, strictness);
                if (record.Add(result, "coordinate"))
                {
                    string written = Write(result.Value, (Length value, Span<char> to, out int length) => Unclamped(OoxmlValues.TryFormatCoordinate(value, type, to, out length, out bool clamped), clamped), (Length value, Span<byte> to, out int length) => Unclamped(OoxmlValues.TryFormatCoordinate(value, type, to, out length, out bool clamped), clamped), record);
                    Again(result.Value, written, again => OoxmlValues.ParseCoordinate(again, type, strictness));
                }
            }
        }
    }

    private static void JudgeMeasure(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (bool positiveOnly in (bool[])[false, true])
        {
            ValueParseResult<Length> result = OoxmlValues.ParseUniversalMeasure(text, positiveOnly);
            if (!record.Add(result, "measure"))
            {
                continue;
            }

            if (positiveOnly && result.Value.Emu < 0)
            {
                throw Invariant($"A positive measure is {result.Value.Emu} EMU.");
            }

            // Decimals of a unit do not reach every EMU; what is written is a measure all the same.
            string written = WriteLength(result.Value, record);
            if (OoxmlValues.ParseUniversalMeasure(written, positiveOnly) is { HasValue: false })
            {
                throw Invariant($"The measure '{written}' is not read again.");
            }
        }
    }

    private static void JudgeOdfLength(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<Length> result = OdfLength.Parse(text);
        if (record.Add(result, "length") && OdfLength.Parse(WriteLength(result.Value, record)) is { HasValue: false })
        {
            throw Invariant($"The length of {result.Value.Emu} EMU is not read again.");
        }
    }

    private static void JudgeAngle(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (AngleType type in Enum.GetValues<AngleType>())
        {
            ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);
            if (record.Add(result, "angle"))
            {
                string written = Write(result.Value, (Angle value, Span<char> to, out int length) => Unclamped(OoxmlValues.TryFormatAngle(value, type, to, out length, out bool clamped), clamped), (Angle value, Span<byte> to, out int length) => Unclamped(OoxmlValues.TryFormatAngle(value, type, to, out length, out bool clamped), clamped), record);
                Again(result.Value, written, again => OoxmlValues.ParseAngle(again, type));
            }
        }
    }

    private static void JudgePercentage(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        foreach (PercentageType type in Enum.GetValues<PercentageType>())
        {
            foreach (OoxmlValueSyntax syntax in Enum.GetValues<OoxmlValueSyntax>())
            {
                ValueParseResult<Ratio> result = OoxmlValues.ParsePercentage(text, type, syntax);
                if (record.Add(result, "percentage"))
                {
                    string written = Write(result.Value, (Ratio value, Span<char> to, out int length) => Unclamped(OoxmlValues.TryFormatPercentage(value, type, syntax, to, out length, out bool clamped), clamped), (Ratio value, Span<byte> to, out int length) => Unclamped(OoxmlValues.TryFormatPercentage(value, type, syntax, to, out length, out bool clamped), clamped), record);
                    Ratio value = result.Value;
                    if (syntax == OoxmlValueSyntax.Strict && type is (PercentageType.FixedPercentage or PercentageType.PositiveFixedPercentage))
                    {
                        // These types have two decimals in Strict files (FR-CORE-274), so that a value loses its third one.
                        value = OoxmlValues.ParsePercentage(written, type, syntax).Value;
                        if (Math.Abs(value.Units - result.Value.Units) > 5)
                        {
                            throw Invariant($"'{written}' is not the nearest percentage of {result.Value.Units} units.");
                        }
                    }

                    Again(value, written, again => OoxmlValues.ParsePercentage(again, type, syntax));
                }
            }
        }
    }

    private static void JudgeHexColor(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);
        if (record.Add(result, "color"))
        {
            Again(result.Value, Write(result.Value, OoxmlValues.TryFormatHexColorRgb, OoxmlValues.TryFormatHexColorRgb, record), OoxmlValues.ParseHexColorRgb);
        }
    }

    private static void JudgeHexBinary(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        byte[] bytes = new byte[HexBinaryText.GetMaxDecodedLength(text.Length)];
        OperationStatus status = HexBinaryText.Decode(text, bytes, out int count);
        byte[] fromUtf8 = new byte[HexBinaryText.GetMaxDecodedLength(utf8.Length)];
        OperationStatus utf8Status = HexBinaryText.Decode(utf8, fromUtf8, out int utf8Count);

        // The same text in two pieces.
        var decoder = new HexBinaryDecoder();
        byte[] pieces = new byte[bytes.Length + 1];
        OperationStatus first = decoder.Decode(text[..(text.Length / 3)], pieces, false, out _, out int firstCount);
        int restCount = 0;
        OperationStatus rest = first == OperationStatus.InvalidData ? first : decoder.Decode(text[(text.Length / 3)..], pieces.AsSpan(firstCount), true, out _, out restCount);
        JudgeBinary("hexadecimal", bytes.AsSpan(0, count), status, fromUtf8.AsSpan(0, utf8Count), utf8Status, pieces.AsSpan(0, firstCount + restCount), rest, record);
        if (status == OperationStatus.Done && (HexBinaryText.Decode(Convert.ToHexString(bytes, 0, count), pieces, out int again) != OperationStatus.Done || !pieces.AsSpan(0, again).SequenceEqual(bytes.AsSpan(0, count))))
        {
            throw Invariant($"The {count} bytes of a hexadecimal text are not read again.");
        }
    }

    private static void JudgeBase64(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        byte[] bytes = new byte[Base64Text.GetMaxDecodedLength(text.Length)];
        OperationStatus status = Base64Text.Decode(text, bytes, out int count);
        byte[] fromUtf8 = new byte[Base64Text.GetMaxDecodedLength(utf8.Length)];
        OperationStatus utf8Status = Base64Text.Decode(utf8, fromUtf8, out int utf8Count);
        var decoder = new Base64Decoder();
        byte[] pieces = new byte[bytes.Length + 3];
        OperationStatus first = decoder.Decode(text[..(text.Length / 3)], pieces, false, out _, out int firstCount);
        int restCount = 0;
        OperationStatus rest = first == OperationStatus.InvalidData ? first : decoder.Decode(text[(text.Length / 3)..], pieces.AsSpan(firstCount), true, out _, out restCount);
        JudgeBinary("Base64", bytes.AsSpan(0, count), status, fromUtf8.AsSpan(0, utf8Count), utf8Status, pieces.AsSpan(0, firstCount + restCount), rest, record);
        if (status == OperationStatus.Done && (Base64Text.Decode(Convert.ToBase64String(bytes, 0, count), pieces, out int again) != OperationStatus.Done || !pieces.AsSpan(0, again).SequenceEqual(bytes.AsSpan(0, count))))
        {
            throw Invariant($"The {count} bytes of a Base64 text are not read again.");
        }
    }

    private static void JudgeBinary(string name, ReadOnlySpan<byte> bytes, OperationStatus status, ReadOnlySpan<byte> fromUtf8, OperationStatus utf8Status, ReadOnlySpan<byte> pieces, OperationStatus piecesStatus, Record record)
    {
        if (status is not (OperationStatus.Done or OperationStatus.InvalidData))
        {
            throw Invariant($"A {name} text ends with the status {status} in a buffer of the size that always suffices.");
        }

        if (utf8Status != status || !fromUtf8.SequenceEqual(bytes))
        {
            throw Invariant($"A {name} text gives {bytes.Length} bytes and {status} in UTF-16 and {fromUtf8.Length} bytes and {utf8Status} in UTF-8.");
        }

        if (piecesStatus != status || !pieces.SequenceEqual(bytes))
        {
            throw Invariant($"A {name} text gives {bytes.Length} bytes and {status} at once and {pieces.Length} bytes and {piecesStatus} in two pieces.");
        }

        record.Add(status == OperationStatus.Done ? ValueParseStatus.Ok : ValueParseStatus.Invalid, Convert.ToHexString(bytes));
    }

    private static void JudgeGuid(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<Guid> result = OoxmlValues.ParseGuid(text);
        if (record.Add(result, "GUID"))
        {
            Again(result.Value, Write(result.Value, OoxmlValues.TryFormatGuid, OoxmlValues.TryFormatGuid, record), OoxmlValues.ParseGuid);
        }
    }

    private static void JudgeLanguage(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<string> result = OoxmlValues.ParseLanguage(text);
        if (!record.Add(result, "language"))
        {
            return;
        }

        // A tag is kept as it is, well-formed or not (FR-CORE-286).
        if (!text.SequenceEqual(result.Value) || (result.Status == ValueParseStatus.Ok) != LanguageTag.IsWellFormed(text))
        {
            throw Invariant($"A language tag of {text.Length} characters is not kept, or its status {result.Status} is wrong.");
        }
    }

    private static void JudgeXstring(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<string> result = OoxmlValues.DecodeXstring(text);
        if (!record.Add(result, "string") || result.Status != ValueParseStatus.Ok)
        {
            throw Invariant($"A string has the status {result.Status}; each one is a value (FR-CORE-285).");
        }

        // Both the decoded text and the text itself survive a way through the file.
        foreach (string plain in (string[])[result.Value, text.ToString()])
        {
            string written = OoxmlValues.EncodeXstring(plain);
            if (!string.Equals(OoxmlValues.DecodeXstring(written).Value, plain, StringComparison.Ordinal))
            {
                throw Invariant($"A string of {plain.Length} characters is not read as it was written (FR-CORE-285).");
            }

            record.Write(written);
        }
    }

    private static void JudgeDateTime(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);
        if (!record.Add(result, "date"))
        {
            return;
        }

        string written = Write(result.Value, static (W3cDateTime value, Span<char> to, out int length) => value.TryFormat(to, out length), static (W3cDateTime value, Span<byte> to, out int length) => value.TryFormat(to, out length), record);
        Again(result.Value, written, OoxmlValues.ParseW3cDateTime);
        if (result.Status == ValueParseStatus.Ok && !text.Trim(" \t\r\n").SequenceEqual(written))
        {
            throw Invariant($"The date '{written}' was written in another way (FR-CORE-282).");
        }
    }

    private static void JudgeComposite(ReadOnlySpan<char> text, ReadOnlySpan<byte> utf8, Record record)
    {
        string first = Part(text, 0);
        string second = Part(text, 1);
        string third = Part(text, 2);
        string fourth = Part(text, 3);
        foreach (ParseStrictness strictness in Enum.GetValues<ParseStrictness>())
        {
            ValueParseResult<Point2D> point = OoxmlValues.ParsePoint2D(first, second, strictness);
            if (record.Add(point, "point"))
            {
                (string x, string y) = WritePair(point.Value, static (Point2D value, Span<char> a, out int aLength, Span<char> b, out int bLength) => Unclamped(OoxmlValues.TryFormatPoint2D(value, a, out aLength, b, out bLength, out bool clamped), clamped), record);
                Same(point.Value, OoxmlValues.ParsePoint2D(x, y, strictness));
            }

            ValueParseResult<Size2D> size = OoxmlValues.ParsePositiveSize2D(first, second, strictness);
            if (record.Add(size, "size"))
            {
                (string x, string y) = WritePair(size.Value, static (Size2D value, Span<char> a, out int aLength, Span<char> b, out int bLength) => Unclamped(OoxmlValues.TryFormatPositiveSize2D(value, a, out aLength, b, out bLength, out bool clamped), clamped), record);
                Same(size.Value, OoxmlValues.ParsePositiveSize2D(x, y, strictness));
            }

            ValueParseResult<Rational> rational = OoxmlValues.ParseRational(first, second, strictness);
            if (record.Add(rational, "rational"))
            {
                (string x, string y) = WritePair(rational.Value, OoxmlValues.TryFormatRational, record);
                Same(rational.Value, OoxmlValues.ParseRational(x, y, strictness));
            }
        }

        Span<char> buffer = stackalloc char[256];
        foreach (OoxmlValueSyntax syntax in Enum.GetValues<OoxmlValueSyntax>())
        {
            ValueParseResult<RelativeRect> rect = OoxmlValues.ParseRelativeRect(first, second, third, fourth, syntax);
            if (record.Add(rect, "rectangle"))
            {
                if (!OoxmlValues.TryFormatRelativeRect(rect.Value, syntax, buffer[..64], out int l, buffer[64..128], out int t, buffer[128..192], out int r, buffer[192..], out int b))
                {
                    throw Invariant($"A rectangle does not fit in four times 64 characters.");
                }

                Same(rect.Value, OoxmlValues.ParseRelativeRect(buffer[..l], buffer.Slice(64, t), buffer.Slice(128, r), buffer.Slice(192, b), syntax));
            }
        }
    }

    private delegate bool PairFormatter<T>(T value, Span<char> first, out int firstLength, Span<char> second, out int secondLength);

    private static (string First, string Second) WritePair<T>(T value, PairFormatter<T> format, Record record)
    {
        Span<char> first = stackalloc char[64];
        Span<char> second = stackalloc char[64];
        if (!format(value, first, out int firstLength, second, out int secondLength))
        {
            throw Invariant($"A {typeof(T).Name} does not fit in twice 64 characters.");
        }

        (string x, string y) = (first[..firstLength].ToString(), second[..secondLength].ToString());
        record.Write(x);
        record.Write(y);
        return (x, y);
    }

    private static string Part(ReadOnlySpan<char> text, int index)
    {
        foreach (Range range in text.Split(Separator))
        {
            if (index-- == 0)
            {
                return text[range].ToString();
            }
        }

        return string.Empty;
    }

    private static string WriteLength(Length value, Record record)
    {
        return Write(value, static (Length value, Span<char> to, out int length) => InvariantFormat.TryFormatLength(value, LengthUnit.Centimeter, 6, to, out length), static (Length value, Span<byte> to, out int length) => InvariantFormat.TryFormatLength(value, LengthUnit.Centimeter, 6, to, out length), record);
    }

    /// <summary>Writes a value in both encodings, which have to agree.</summary>
    private static string Write<T>(T value, CharFormatter<T> format, ByteFormatter<T> formatUtf8, Record record)
    {
        // Longer than any number, date and GUID; a date has up to 255 digits after its point.
        Span<char> text = stackalloc char[512];
        Span<byte> bytes = stackalloc byte[512];
        if (!format(value, text, out int length) || !formatUtf8(value, bytes, out int count))
        {
            throw Invariant($"A {typeof(T).Name} that was read cannot be written.");
        }

        string written = text[..length].ToString();
        if (!string.Equals(written, Encoding.UTF8.GetString(bytes[..count]), StringComparison.Ordinal))
        {
            throw Invariant($"'{written}' is another text in UTF-8.");
        }

        if (length > 0 && (format(value, text[..(length - 1)], out int none) || none != 0))
        {
            throw Invariant($"'{written}' is written into a buffer that is too small.");
        }

        record.Write(written);
        return written;
    }

    private static bool Unclamped(bool written, bool clamped)
    {
        return clamped ? throw Invariant($"A value that was read is outside the range of its type.") : written;
    }

    private static void Again<T>(T value, string written, Parser<T> parse)
    {
        ValueParseResult<T> again = parse(written);
        if (again.Status != ValueParseStatus.Ok || !EqualityComparer<T>.Default.Equals(again.Value, value))
        {
            throw Invariant($"'{written}' is read with the status {again.Status} as another value than the one it was written for.");
        }
    }

    private static void Same<T>(T value, ValueParseResult<T> again)
    {
        if (again.Status != ValueParseStatus.Ok || !EqualityComparer<T>.Default.Equals(again.Value, value))
        {
            throw Invariant($"A {typeof(T).Name} is read with the status {again.Status} as another value than the one it was written for.");
        }
    }

    private static CodecInvariantException Invariant(FormattableString message)
    {
        return new CodecInvariantException(message.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>What the codecs answered.</summary>
    private sealed class Record
    {
        private readonly StringBuilder _digest = new();
        private readonly StringBuilder _outcome = new("status");
        private int _seen;
        private int _longest;

        /// <summary>Gets how many values were read.</summary>
        public int Accepted { get; private set; }

        /// <summary>Gets every status and every written value.</summary>
        public string Digest => _digest.ToString();

        /// <summary>Gets what the campaign tells the inputs apart by: for each reading the kinds of status and the magnitudes of the text and of the longest value written.</summary>
        public string Outcome => _outcome.ToString();

        /// <summary>Ends the reading of the input in one encoding.</summary>
        /// <param name="length">The length of the text.</param>
        public void EndReading(int length)
        {
            _ = _outcome.Append(CultureInfo.InvariantCulture, $"-{_seen}.{BitOperations.Log2((uint)length + 1)}.{BitOperations.Log2((uint)_longest + 1)}");
            _seen = 0;
            _longest = 0;
        }

        /// <summary>Judges the status of a result and its diagnostic code (FR-CORE-231).</summary>
        /// <returns>Whether there is a value.</returns>
        public bool Add<T>(ValueParseResult<T> result, string name)
        {
            if (!Enum.IsDefined(result.Status))
            {
                throw Invariant($"A {name} has the status {(int)result.Status}.");
            }

            if ((result.DiagnosticCode is null) != (result.Status is ValueParseStatus.Ok or ValueParseStatus.Empty))
            {
                throw Invariant($"A {name} with the status {result.Status} has the diagnostic code '{result.DiagnosticCode}'.");
            }

            Add(result.Status, result.DiagnosticCode ?? string.Empty);
            return result.HasValue;
        }

        public void Add(ValueParseStatus status, string details)
        {
            _seen |= 1 << (int)status;
            Accepted += status is ValueParseStatus.Invalid or ValueParseStatus.Empty ? 0 : 1;
            _ = _digest.Append((int)status).Append(details).Append(' ');
        }

        public void Write(string written)
        {
            _longest = Math.Max(_longest, written.Length);
            _ = _digest.Append(written).Append('\n');
        }
    }

    private sealed class CodecInvariantException(string message) : InvalidOperationException(message);
}
