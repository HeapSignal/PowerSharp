// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Unicode;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet.Calculation;

namespace PowerSharp.Spreadsheet.Package;

/// <content>
/// The plain rows of a large worksheet, read from the bytes of the part. A large worksheet is nearly all rows of cells in one form, for which the XML reader makes four nodes and as many strings a cell. A row is taken here
/// only when every byte of it is understood and nothing in it has to be reported; any other row goes to the XML reader (<see cref="SheetRowFeed"/>), after which plain rows are taken again. So values, errors and
/// reports are the same either way.
/// </content>
internal static partial class WorksheetReader
{
    /// <summary>A shorter part is scanned at once by the reader of plain parts.</summary>
    internal const long PlainRowsFrom = (1 << 23) + 1;

    // The longest attribute, text and number that are read here.
    private const int MaxPlainAttribute = 64;
    private const int MaxPlainText = 32_767 * 3;

    // The numbers up to 2^53 and the powers of ten up to 10^22 are exact, so that one division gives the nearest number.
    private const int MaxExactDigits = 15;

    private static readonly SearchValues<byte> s_numberBytes = SearchValues.Create("0123456789+-.eE"u8);
    private static readonly SearchValues<byte> s_oddText = SearchValues.Create([.. "&>"u8, 0, 1, 2, 3, 4, 5, 6, 7, 8, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31]);

    private static ReadOnlySpan<double> PowersOfTen => [1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15];

    // A feed that reads at most as many bytes as an XML part may have, or null when the part is read as it was: a stream that can be read again is, for characters that XML forbids, and limits below the needs of a plain row are left to the XML reader.
    private static SheetRowFeed? CreateFeed(Stream stream, OperationScope scope, string partName)
    {
        ResourceLimits limits = scope.Limits;
        return stream.CanSeek || limits.MaxXmlDepth < 16 || limits.MaxXmlAttributesPerElement < 32 || limits.MaxXmlNameLength < 32 || limits.MaxXmlAttributeValueLength < MaxPlainAttribute
            ? null
            : new SheetRowFeed(new LimitedReadStream(stream, scope.Budget, LimitIds.MaxXmlPartBytes, new DiagnosticLocation(PartName: partName), leaveOpen: true));
    }

    private sealed partial class Session
    {
        private readonly SheetRowFeed? _feed;
        private readonly XmlReader? _fedReader;
        private long _rowEnds;
        private bool _hasDescent;
        private int _lastStyle = -1;
        private ResolvedNumberFormat _lastFormat;

        private ResolvedNumberFormat ResolveFormat(int style)
        {
            _lastFormat = _source.Styles.Resolve(style);
            _lastStyle = style;
            return _lastFormat;
        }

        // The reader is on x:sheetData: names without a prefix are those of the worksheet when its own has none.
        private void BeginRows(XmlReader reader)
        {
            if (_feed is null)
            {
                return;
            }

            if (reader.Name != "sheetData" || reader.XmlSpace == XmlSpace.Preserve)
            {
                _feed.StopTaking();
            }

            _hasDescent = !string.IsNullOrEmpty(reader.LookupNamespace("x14ac"));
        }

        // The reader is on the end tag of a row. When it has read all that it got, the rows that follow are taken from the bytes up to one that is not plain.
        private void TakePlainRows(XmlReader reader)
        {
            SheetRowFeed feed = _feed!;
            if (reader.NodeType != XmlNodeType.EndElement || reader.Name != "row")
            {
                feed.StopTaking();
                return;
            }

            _rowEnds++;
            if (!feed.IsOpen || !feed.IsBehindRow || feed.RowEnds != _rowEnds)
            {
                return;
            }

            int lines = 0;
            int lastColumns = 0;
            bool isAny = false;
            while (true)
            {
                int taken = TakeBufferedRows(feed.Buffered, out bool needsMore);
                if (taken > 0)
                {
                    isAny = true;
                    ReadOnlySpan<byte> bytes = feed.Buffered[..taken];
                    int ends = bytes.Count((byte)'\n');
                    lastColumns = (ends == 0 ? lastColumns : 0) + Encoding.UTF8.GetCharCount(ends == 0 ? bytes : bytes[(bytes.LastIndexOf((byte)'\n') + 1)..]);
                    lines += ends;
                    feed.Take(taken);
                    MakeRoom(feed);
                }

                if (!needsMore || !feed.Fill())
                {
                    break;
                }

                _scope.Cancellation.ThrowIfCancellationRequested();
            }

            if (feed.Buffered.StartsWith("</sheetData"u8))
            {
                feed.StopTaking();
            }

            if (isAny)
            {
                SafeXml.SkipInput(_fedReader!, lines, lastColumns);
            }
        }

        // The cells so far tell how many there will be. The length of the part is what the archive says, so the room is at most 16 times that of the cells that are there.
        private void MakeRoom(SheetRowFeed feed)
        {
            long count = _store.Count;
            if ((count * 9 / 8) + 1024 <= _store.Capacity)
            {
                return;
            }

            double estimate = count * 1.04 * Math.Max(1, (double)(_part.Length ?? 0) / feed.Consumed);
            long room = (long)Math.Min(Math.Min(estimate, count * 16.0), _source.CellBudget?.Limit ?? int.MaxValue);
            if (room > _store.Capacity && room < Array.MaxLength / 2)
            {
                _store.Reserve((int)room);
            }
        }

        // Reads rows from the front of the bytes; the result is the length of those that were read.
        private int TakeBufferedRows(ReadOnlySpan<byte> bytes, out bool needsMore)
        {
            needsMore = false;
            int taken = 0;
            int end = 0;
            while (true)
            {
                int at = SkipSpace(bytes, taken);
                if (bytes.Length - at < 16)
                {
                    needsMore = true;
                    return taken;
                }

                if (!bytes[at..].StartsWith("<row"u8))
                {
                    return taken;
                }

                if (end <= at)
                {
                    int length = bytes[at..].IndexOf("</row>"u8);
                    if (length < 0)
                    {
                        needsMore = true;
                        return taken;
                    }

                    end = at + length + "</row>".Length;
                }

                long charged = _source.CellBudget?.Count ?? 0;
                int nextRow = _nextRow;
                at += "<row".Length;
                if (!TryTakeRow(bytes[..end], ref at))
                {
                    // The XML reader reads the whole row again and stores the same cells.
                    _source.CellBudget?.Refund(_source.CellBudget.Count - charged);
                    _nextRow = nextRow;
                    return taken;
                }

                _source.PlainRowCount++;
                taken = at;
            }
        }

        private bool TryTakeRow(ReadOnlySpan<byte> xml, scoped ref int at)
        {
            int rowIndex = _nextRow;
            int style = 0;
            bool hidden = false;
            bool customFormat = false;
            double? height = null;
            int level = 0;
            bool collapsed = false;
            int seen = 0;
            bool isEmpty;
            while (TryReadAttribute(xml, ref at, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value, out isEmpty))
            {
                int bit;
                bool isValid = true;
                if (name.SequenceEqual("r"u8))
                {
                    bit = 1;
                    isValid = TryReadDigits(value, out int number) && number is >= 1 and <= SpreadsheetGrid.MaxRows;
                    rowIndex = number - 1;
                }
                else if (name.SequenceEqual("spans"u8))
                {
                    bit = 2;
                }
                else if (name.SequenceEqual("s"u8))
                {
                    bit = 4;
                    isValid = TryReadDigits(value, out style);
                }
                else if (name.SequenceEqual("customFormat"u8))
                {
                    bit = 8;
                    isValid = TryReadBoolean(value, out customFormat);
                }
                else if (name.SequenceEqual("ht"u8))
                {
                    bit = 16;
                    isValid = !value.ContainsAnyExcept(s_numberBytes) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && size >= 0 && size <= MaxSize && (height = size) is not null;
                }
                else if (name.SequenceEqual("hidden"u8))
                {
                    bit = 32;
                    isValid = TryReadBoolean(value, out hidden);
                }
                else if (name.SequenceEqual("outlineLevel"u8))
                {
                    bit = 64;
                    isValid = TryReadDigits(value, out level);
                }
                else if (name.SequenceEqual("collapsed"u8))
                {
                    bit = 128;
                    isValid = TryReadBoolean(value, out collapsed);
                }
                else if (name.SequenceEqual("customHeight"u8))
                {
                    bit = 256;
                }
                else if (name.SequenceEqual("x14ac:dyDescent"u8) && _hasDescent)
                {
                    bit = 512;
                }
                else if (name.SequenceEqual("thickBot"u8))
                {
                    bit = 1024;
                }
                else if (name.SequenceEqual("thickTop"u8))
                {
                    bit = 2048;
                }
                else
                {
                    return false;
                }

                if (!isValid || (seen & bit) != 0)
                {
                    return false;
                }

                seen |= bit;
            }

            if (at < 0 || rowIndex >= SpreadsheetGrid.MaxRows)
            {
                return false;
            }

            _nextRow = rowIndex + 1;
            _nextColumn = 0;
            if (hidden)
            {
                _worksheet.SetRowHidden(rowIndex, true);
            }

            if (_layout is { } layout)
            {
                KeepRowLayout(layout, rowIndex, height, level, collapsed);
            }

            _rowStyle = null;
            if (customFormat)
            {
                _worksheet.AddRowStyle(rowIndex, style);
                _rowStyle = style;
            }

            if (isEmpty)
            {
                return true;
            }

            while (true)
            {
                at = SkipSpace(xml, at);
                ReadOnlySpan<byte> rest = xml[at..];
                if (rest.StartsWith("<c"u8))
                {
                    at += 2;
                    if (!TryTakeCell(xml, ref at, rowIndex))
                    {
                        return false;
                    }
                }
                else if (rest.StartsWith("</row>"u8))
                {
                    at += "</row>".Length;
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }

        private bool TryTakeCell(ReadOnlySpan<byte> xml, scoped ref int at, int row)
        {
            int column = _nextColumn;
            int? style = null;
            int? metadata = null;
            ReadOnlySpan<byte> type = default;
            int seen = 0;
            bool isEmpty;
            while (TryReadAttribute(xml, ref at, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value, out isEmpty))
            {
                int bit;
                int number = 0;
                if (name.Length == 1 && name[0] == (byte)'r')
                {
                    bit = 1;
                    if (!TryReadCell(value, out row, out column))
                    {
                        return false;
                    }
                }
                else if (name.Length == 1 && name[0] == (byte)'s')
                {
                    bit = 2;
                    if (!TryReadDigits(value, out number))
                    {
                        return false;
                    }

                    style = number;
                }
                else if (name.Length == 1 && name[0] == (byte)'t')
                {
                    bit = 4;
                    type = value;
                }
                else if (name.SequenceEqual("cm"u8))
                {
                    bit = 8;
                    if (!TryReadDigits(value, out number))
                    {
                        return false;
                    }

                    metadata = number;
                }
                else if (name.SequenceEqual("vm"u8))
                {
                    bit = 16;
                }
                else
                {
                    return false;
                }

                if ((seen & bit) != 0)
                {
                    return false;
                }

                seen |= bit;
            }

            if (at < 0 || column >= SpreadsheetGrid.MaxColumns || ((seen & 4) != 0 && type.IsEmpty))
            {
                return false;
            }

            _nextColumn = column + 1;
            var record = new CellRecord { StyleIndex = style ?? 0 };
            bool hasValue = false;
            ReadOnlySpan<byte> valueText = default;
            string? inline = null;
            bool hasFormula = false;
            while (!isEmpty)
            {
                at = SkipSpace(xml, at);
                ReadOnlySpan<byte> rest = xml[at..];
                if (rest.StartsWith("<v>"u8) && !hasValue)
                {
                    hasValue = true;
                    at += 3;
                    if (!TryReadText(xml, ref at, "</v>"u8, out valueText))
                    {
                        return false;
                    }
                }
                else if (rest.StartsWith("</c>"u8))
                {
                    at += 4;
                    isEmpty = true;
                }
                else if (rest.StartsWith("<f"u8) && !hasFormula)
                {
                    hasFormula = true;
                    at += 2;
                    if (!TryTakeFormula(xml, ref at, metadata, ref record))
                    {
                        return false;
                    }
                }
                else if (rest.StartsWith("<is><t>"u8) && inline is null)
                {
                    at += 7;
                    if (!TryReadText(xml, ref at, "</t></is>"u8, out ReadOnlySpan<byte> text) || !TryDecode(text, out inline))
                    {
                        return false;
                    }

                    inline = SpreadsheetXml.DecodeEscapes(inline);
                }
                else
                {
                    return false;
                }
            }

            if (!TryTakeValue(type, hasValue, valueText, inline, ref record))
            {
                return false;
            }

            Store(row, column, ref record, style, null);
            return true;
        }

        // The value table, for the values that agree with their type; the others are reported by the way of the XML reader.
        private bool TryTakeValue(ReadOnlySpan<byte> type, bool hasValue, ReadOnlySpan<byte> text, string? inline, ref CellRecord record)
        {
            if (type.IsEmpty || type.SequenceEqual("n"u8))
            {
                return text.IsEmpty || TryReadNumber(text, out record.Value);
            }

            if (type.SequenceEqual("s"u8))
            {
                if (!hasValue)
                {
                    return true;
                }

                if (!TryReadDigits(text, out int index))
                {
                    return false;
                }

                SharedStringTable table = _source.SharedStrings;
                if (index >= table.Count)
                {
                    return false;
                }

                record.Value = CellValue.FromText(table.Entries[index].Text);
                record.SharedStringIndexPlusOne = index + 1;
                return true;
            }

            if (type.SequenceEqual("inlineStr"u8))
            {
                record.Value = inline is null ? default : CellValue.FromText(inline);
                return inline is not null;
            }

            if (type.SequenceEqual("str"u8))
            {
                if (!hasValue)
                {
                    return true;
                }

                if (!TryDecode(text, out string? content))
                {
                    return false;
                }

                record.Value = CellValue.FromText(SpreadsheetXml.DecodeEscapes(content));
                return true;
            }

            if (!hasValue || text.IsEmpty || text[0] <= (byte)' ' || text[^1] <= (byte)' ')
            {
                return false;
            }

            if (type.SequenceEqual("b"u8))
            {
                record.Value = CellValue.FromBoolean(text[0] == (byte)'1');
                return text.Length == 1 && text[0] is (byte)'0' or (byte)'1';
            }

            if (type.SequenceEqual("e"u8) && text.Length <= MaxPlainAttribute && Ascii.IsValid(text) && TryDecode(text, out string? literal))
            {
                record.Value = ErrorValue(literal);
                return true;
            }

            return false;
        }

        private bool TryTakeFormula(ReadOnlySpan<byte> xml, scoped ref int at, int? metadata, ref CellRecord record)
        {
            CellFormulaKind kind = CellFormulaKind.Normal;
            GridRange? range = null;
            int? group = null;
            bool always = false;
            int seen = 0;
            bool isEmpty;
            while (TryReadAttribute(xml, ref at, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value, out isEmpty))
            {
                int bit;
                bool isValid;
                if (name.SequenceEqual("t"u8))
                {
                    bit = 1;
                    isValid = value.SequenceEqual("shared"u8) || value.SequenceEqual("array"u8);
                    kind = value.SequenceEqual("array"u8) ? CellFormulaKind.Array : CellFormulaKind.Shared;
                }
                else if (name.SequenceEqual("ref"u8))
                {
                    bit = 2;
                    isValid = TryParseRange(Encoding.ASCII.GetString(value), out GridRange parsed);
                    range = parsed;
                }
                else if (name.SequenceEqual("si"u8))
                {
                    bit = 4;
                    isValid = TryReadDigits(value, out int number);
                    group = number;
                }
                else if (name.SequenceEqual("ca"u8))
                {
                    bit = 8;
                    isValid = TryReadBoolean(value, out always);
                }
                else
                {
                    return false;
                }

                if (!isValid || (seen & bit) != 0)
                {
                    return false;
                }

                seen |= bit;
            }

            // A group belongs to a shared formula and a range to an array.
            if (at < 0 || (kind == CellFormulaKind.Shared) != group.HasValue || (kind == CellFormulaKind.Array && range is null))
            {
                return false;
            }

            if (!isEmpty)
            {
                if (!TryReadText(xml, ref at, "</f>"u8, out ReadOnlySpan<byte> text) || !TryDecode(text, out string? content))
                {
                    return false;
                }

                record.Formula = content.Length == 0 ? null : content;
            }

            record.FormulaDetails = DescribeFormula(kind, always, group, range, metadata, null);
            return true;
        }

        private static int SkipSpace(ReadOnlySpan<byte> xml, int at)
        {
            while ((uint)at < (uint)xml.Length)
            {
                if (xml[at] is (byte)' ' or (byte)'\n' or (byte)'\t')
                {
                    at++;
                }
                else if (xml[at] == (byte)'\r' && at + 1 < xml.Length && xml[at + 1] == (byte)'\n')
                {
                    // A carriage return on its own is a line end too, which is left to the XML reader.
                    at += 2;
                }
                else
                {
                    break;
                }
            }

            return at;
        }

        // Reads the next attribute of a tag. At the end of the tag the result is false and the place is behind it; the place is negative when something else is there.
        private static bool TryReadAttribute(ReadOnlySpan<byte> xml, scoped ref int at, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value, out bool isEmpty)
        {
            name = value = default;
            isEmpty = false;
            int i = at;
            at = -1;
            bool isSpaced = false;
            while ((uint)i < (uint)xml.Length && xml[i] == (byte)' ')
            {
                i++;
                isSpaced = true;
            }

            if ((uint)i >= (uint)xml.Length)
            {
                return false;
            }

            if (xml[i] == (byte)'>')
            {
                at = i + 1;
                return false;
            }

            if (xml[i] == (byte)'/')
            {
                isEmpty = true;
                at = i + 1 < xml.Length && xml[i + 1] == (byte)'>' ? i + 2 : -1;
                return false;
            }

            int start = i;
            while ((uint)i < (uint)xml.Length && (char.IsAsciiLetterOrDigit((char)xml[i]) || xml[i] == (byte)':'))
            {
                i++;
            }

            if (!isSpaced || i == start || i + 2 >= xml.Length || xml[i] != (byte)'=' || xml[i + 1] != (byte)'"')
            {
                return false;
            }

            name = xml[start..i];
            start = i += 2;
            while ((uint)i < (uint)xml.Length && xml[i] != (byte)'"')
            {
                if (xml[i] is < (byte)' ' or > (byte)'~' or (byte)'<' or (byte)'&')
                {
                    return false;
                }

                i++;
            }

            if (i >= xml.Length || i - start > MaxPlainAttribute)
            {
                return false;
            }

            value = xml[start..i];
            at = i + 1;
            return true;
        }

        // Reads the text up to an end tag. Text of nothing but white space is none, as the XML reader has it.
        private static bool TryReadText(ReadOnlySpan<byte> xml, scoped ref int at, scoped ReadOnlySpan<byte> end, out ReadOnlySpan<byte> text)
        {
            int length = xml[at..].IndexOf((byte)'<');
            text = default;
            if (length is < 0 or > MaxPlainText || !xml[(at + length)..].StartsWith(end))
            {
                return false;
            }

            text = xml.Slice(at, length);
            at += length + end.Length;
            if (length > 0 && text[0] <= (byte)' ' && !text.ContainsAnyExcept(" \t\n"u8))
            {
                text = default;
            }

            return true;
        }

        // Makes the characters of a text, when XML allows all of them.
        private static bool TryDecode(ReadOnlySpan<byte> text, out string content)
        {
            content = string.Empty;
            int odd = text.IndexOfAny(s_oddText);
            if (odd < 0 && Ascii.IsValid(text))
            {
                content = Encoding.ASCII.GetString(text);
                return true;
            }

            // The characters U+FFFE and U+FFFF are valid UTF-8 and forbidden in XML.
            if (!Utf8.IsValid(text) || text.IndexOf((ReadOnlySpan<byte>)[0xEF, 0xBF, 0xBE]) >= 0 || text.IndexOf((ReadOnlySpan<byte>)[0xEF, 0xBF, 0xBF]) >= 0)
            {
                return false;
            }

            if (odd < 0)
            {
                content = Encoding.UTF8.GetString(text);
                return true;
            }

            byte[] decoded = ArrayPool<byte>.Shared.Rent(text.Length);
            try
            {
                int count = 0;
                while (odd >= 0)
                {
                    text[..odd].CopyTo(decoded.AsSpan(count));
                    count += odd;
                    text = text[odd..];
                    (int size, byte character) =
                        text.StartsWith("&amp;"u8) ? (5, (byte)'&')
                        : text.StartsWith("&lt;"u8) ? (4, (byte)'<')
                        : text.StartsWith("&gt;"u8) ? (4, (byte)'>')
                        : text.StartsWith("&quot;"u8) ? (6, (byte)'"')
                        : text.StartsWith("&apos;"u8) ? (6, (byte)'\'')
                        : (0, (byte)0);
                    if (size == 0)
                    {
                        return false;
                    }

                    decoded[count++] = character;
                    text = text[size..];
                    odd = text.IndexOfAny(s_oddText);
                }

                text.CopyTo(decoded.AsSpan(count));
                content = Encoding.UTF8.GetString(decoded, 0, count + text.Length);
                return true;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(decoded);
            }
        }

        private static bool TryReadDigits(ReadOnlySpan<byte> text, out int value)
        {
            value = 0;
            if (text.Length is 0 or > 9)
            {
                return false;
            }

            foreach (byte digit in text)
            {
                if (!char.IsAsciiDigit((char)digit))
                {
                    return false;
                }

                value = (value * 10) + (digit - '0');
            }

            return true;
        }

        private static bool TryReadBoolean(ReadOnlySpan<byte> text, out bool value)
        {
            value = text.SequenceEqual("1"u8) || text.SequenceEqual("true"u8);
            return value || text.SequenceEqual("0"u8) || text.SequenceEqual("false"u8);
        }

        // A1 notation of a cell in capital letters, inside the grid.
        private static bool TryReadCell(ReadOnlySpan<byte> text, out int row, out int column)
        {
            int i = 0;
            column = 0;
            while (i < text.Length && i < 3 && text[i] is >= (byte)'A' and <= (byte)'Z')
            {
                column = (column * 26) + (text[i++] - 'A' + 1);
            }

            bool isValid = TryReadDigits(text[i..], out row) && i > 0 && column <= SpreadsheetGrid.MaxColumns && row is >= 1 and <= SpreadsheetGrid.MaxRows;
            row--;
            column--;
            return isValid;
        }

        private static bool TryReadNumber(ReadOnlySpan<byte> text, out CellValue value)
        {
            value = default;
            int i = text[0] == (byte)'-' ? 1 : 0;
            bool isNegative = i == 1;
            int first = i;
            int point = -1;
            long digits = 0;
            for (; i < text.Length; i++)
            {
                if (char.IsAsciiDigit((char)text[i]) && i - first <= MaxExactDigits)
                {
                    digits = (digits * 10) + (text[i] - '0');
                }
                else if (text[i] == (byte)'.' && point < 0 && i > first)
                {
                    point = i;
                }
                else
                {
                    break;
                }
            }

            int count = i - first - (point < 0 ? 0 : 1);
            if (i == text.Length && count is > 0 and <= MaxExactDigits && point != i - 1)
            {
                double exact = digits / PowersOfTen[point < 0 ? 0 : i - point - 1];
                value = CellValue.FromNumber(isNegative ? -exact : exact);
                return true;
            }

            if (text.ContainsAnyExcept(s_numberBytes) || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                return false;
            }

            value = double.IsFinite(number) ? CellValue.FromNumber(number) : CellValue.FromError(CellError.Num);
            return true;
        }
    }
}
