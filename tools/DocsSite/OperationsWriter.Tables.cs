// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.DocsSite;

// Tables: first what the cells say, and then their format for ranges that are as large as they can be.
internal static partial class OperationsWriter
{
    // So many ranges are better to read than a list of cells.
    private const int FewRanges = 2;

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z\d])|(?<=\d)(?=[A-Z])")]
    private static partial Regex WordStart();

    private sealed partial class Batch
    {
        private JsonObject MakerOf(Table table)
        {
            int rows = table.Rows.Count, columns = table.Columns.Count;
            JsonNode?[][] cells = [.. table.Rows.Select(static row => row.Cells.Select(static c => (JsonNode?)(c.IsHorizontalContinuation || c.IsVerticalContinuation || c.TextBody is not { } text ? "" : PlainOf(text) ?? "")).ToArray())];
            bool isEmpty = cells.All(static row => row.All(static c => (string?)c == ""));
            bool hasHeaders = !isEmpty && table.Options.FirstRow && rows > 1;
            JsonObject op = Common(table, ("op", "addTable"), ("parent", ""), ("as", ""));
            Length sum = table.Rows.Aggregate(Length.Zero, static (all, row) => all + row.Height);
            if (IsEven(table.Rows.Select(static r => r.Height)))
            {
                op["bounds"]!["height"] = Size(sum, deck.DeckSize.Height);
            }

            TableOptions shown = new AddTableOptions().Options with { FirstRow = isEmpty || hasHeaders };
            TableOptions own = table.Options;
            JsonObject options = Obj(
                ("firstRow", Other(own.FirstRow, shown.FirstRow)), ("firstColumn", Other(own.FirstColumn, shown.FirstColumn)), ("lastRow", Other(own.LastRow, shown.LastRow)), ("lastColumn", Other(own.LastColumn, shown.LastColumn)),
                ("bandedRows", Other(own.BandedRows, shown.BandedRows)), ("bandedColumns", Other(own.BandedColumns, shown.BandedColumns)), ("rightToLeft", Other(own.RightToLeft, shown.RightToLeft)));
            Append(
                op, ("rows", isEmpty ? rows : null), ("columns", isEmpty ? columns : null), ("headers", hasHeaders ? new JsonArray(cells[0]) : null),
                ("data", isEmpty ? null : new JsonArray([.. cells.Skip(hasHeaders ? 1 : 0).Select(static row => (JsonNode?)new JsonArray(row))])), ("style", StyleNameOf(table.Style)), ("options", options.Count == 0 ? null : options),
                ("columnWidths", IsEven(table.Columns.Select(static c => c.Width)) ? null : table.Columns.Select(static c => (JsonNode?)Size(c.Width))));
            return op;

            static JsonNode? Other(bool value, bool usual)
            {
                return value == usual ? null : value;
            }
        }

        private static bool IsEven(IEnumerable<Length> sizes)
        {
            long[] all = [.. sizes.Select(static s => s.Emu)];
            return all.Max() - all.Min() <= 2;
        }

        private static string? StyleNameOf(TableStyleReference style)
        {
            return style switch
            {
                BuiltInTableStyleReference { Style: BuiltInTableStyle.MediumStyle2Accent1 } => null,
                BuiltInTableStyleReference known => WordStart().Replace(known.Style.ToString(), " ").Replace(" Accent", " - Accent", StringComparison.Ordinal),
                TableStyleIdReference id => id.StyleId.ToString("B").ToUpperInvariant(),
                _ => "none",
            };
        }

        private void AddTableLook(Table table, Table own, string target, Entry entry)
        {
            foreach (TableRange area in table.Rows.SelectMany(static r => r.Cells).Where(static c => c.IsMergeOrigin).Select(c => table.GetMergeArea(c.RowIndex, c.ColumnIndex)).OfType<TableRange>().Distinct())
            {
                JsonObject op = Obj(("op", "mergeCells"), ("target", target), ("range", RangeOf(area)));
                _ = Run(op);
                entry.Own.Add(op);
            }

            if (!IsEven(table.Rows.Select(static r => r.Height)))
            {
                // Rows of one height that follow each other share an operation.
                for (int i = 0; i < table.Rows.Count;)
                {
                    int next = i + 1;
                    while (next < table.Rows.Count && table.Rows[next].Height == table.Rows[i].Height)
                    {
                        next++;
                    }

                    if (table.Rows[i].Height != own.Rows[i].Height)
                    {
                        entry.Own.Add(Obj(("op", "setRowHeight"), ("target", target), ("rows", next == i + 1 ? i : Obj(("from", i), ("to", next - 1))), ("height", Size(table.Rows[i].Height))));
                    }

                    i = next;
                }
            }

            if (table.Background is { } background)
            {
                entry.Own.Add(Obj(("op", "setTableBackground"), ("target", target), ("fill", FillOf(background))));
            }

            AddCellFormats(table, target, entry);
            AddCellTexts(table, own, target, entry);
        }

        private static JsonObject RangeOf(TableRange range)
        {
            return Obj(("row", range.Row), ("column", range.Column), ("rowSpan", range.RowSpan == 1 ? null : range.RowSpan), ("columnSpan", range.ColumnSpan == 1 ? null : range.ColumnSpan));
        }

        // Each member of the format of the cells is looked at for itself. What many cells have goes to the whole table, and the others get theirs after it.
        private void AddCellFormats(Table table, string target, Entry entry)
        {
            int rows = table.Rows.Count, columns = table.Columns.Count;
            var cells = new JsonObject[rows, columns];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    cells[r, c] = MembersOf(table, r, c);
                }
            }

            string[] members = [.. cells.Cast<JsonObject>().SelectMany(static c => c.Select(static m => m.Key)).Distinct()];
            var ranges = new List<(TableRange Range, JsonObject Format)>();
            var lists = new List<(List<(int Row, int Column)> Cells, JsonObject Format)>();
            var whole = new TableRange(0, 0, rows, columns);
            foreach (string member in members)
            {
                string?[,] values = new string?[rows, columns];
                var counts = new Dictionary<string, (int Count, JsonNode Value)>(StringComparer.Ordinal);
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        if (cells[r, c][member] is { } value)
                        {
                            values[r, c] = value.ToJsonString();
                            counts[values[r, c]!] = (counts.GetValueOrDefault(values[r, c]!).Count + 1, value);
                        }
                    }
                }

                // The lower and the right side of a cell are those of the next ones too, so only the first cells have the others.
                bool isFull = member switch { "borders.top" => counts.Sum(static v => v.Value.Count) == columns, "borders.left" => counts.Sum(static v => v.Value.Count) == rows, _ => counts.Sum(static v => v.Value.Count) == rows * columns };
                string? most = isFull ? counts.MaxBy(static v => v.Value.Count).Key : null;
                if (most is not null && counts.Count == 1 || (most is not null && !member.StartsWith("borders", StringComparison.Ordinal) && counts[most].Count > rows * columns * 0.4))
                {
                    Add(whole, member, counts[most!].Value);
                }
                else
                {
                    most = null;
                }

                foreach ((string text, (int _, JsonNode value)) in counts.Where(v => v.Key != most))
                {
                    List<TableRange> cover = Cover(values, text);
                    if (cover.Count <= FewRanges || cover.Count * 2 <= cover.Sum(static r => r.CellCount) || member.StartsWith("borders", StringComparison.Ordinal))
                    {
                        cover.ForEach(range => Add(range, member, value));
                    }
                    else
                    {
                        List<(int Row, int Column)> found = [.. Cells(values, text)];
                        JsonObject? there = lists.FirstOrDefault(l => l.Cells.SequenceEqual(found)).Format;
                        if (there is null)
                        {
                            lists.Add((found, there = []));
                        }

                        there[member] = value.DeepClone();
                    }
                }
            }

            foreach ((TableRange range, JsonObject format) in ranges.OrderBy(r => r.Range == whole ? 0 : 1))
            {
                entry.Formats.Add(new Format(1, "setCellFormat", target, Obj(("range", RangeOf(range)), ("format", Nested(format, range))), CanShare: false));
            }

            foreach ((List<(int Row, int Column)> found, JsonObject format) in lists)
            {
                entry.Formats.AddRange(found.Select(cell => new Format(2, "setCellFormat", Say($"{target}/cell:r{cell.Row}c{cell.Column}"), Obj(("format", Nested(format, new TableRange(0, 0, 1, 1)))))));
            }

            void Add(TableRange range, string member, JsonNode value)
            {
                JsonObject? format = ranges.FirstOrDefault(r => r.Range == range).Format;
                if (format is null)
                {
                    ranges.Add((range, format = []));
                }

                format[member] = value.DeepClone();
            }
        }

        private static IEnumerable<(int Row, int Column)> Cells(string?[,] values, string text)
        {
            for (int r = 0; r < values.GetLength(0); r++)
            {
                for (int c = 0; c < values.GetLength(1); c++)
                {
                    if (values[r, c] == text)
                    {
                        yield return (r, c);
                    }
                }
            }
        }

        // The cells with a value as rectangles, the largest first.
        private static List<TableRange> Cover(string?[,] values, string text)
        {
            var left = Cells(values, text).ToHashSet();
            var ranges = new List<TableRange>();
            while (left.Count > 0)
            {
                TableRange best = default;
                foreach ((int row, int column) in left)
                {
                    int width = int.MaxValue;
                    for (int r = row; left.Contains((r, column)); r++)
                    {
                        int wide = 0;
                        while (wide < width && left.Contains((r, column + wide)))
                        {
                            wide++;
                        }

                        width = wide;
                        best = (long)width * (r - row + 1) > best.CellCount ? new TableRange(row, column, r - row + 1, width) : best;
                    }
                }

                ranges.Add(best);
                _ = left.RemoveWhere(cell => best.Contains(cell.Row, cell.Column));
            }

            return ranges;
        }

        private JsonObject MembersOf(Table table, int row, int column)
        {
            TableCell cell = table[row, column];
            if (cell.IsHorizontalContinuation || cell.IsVerticalContinuation)
            {
                cell = cell.MergeOrigin;
            }

            CellAppearance format = cell.Format;
            if (format.Cell3D is not null)
            {
                Miss("the bevel of a cell (setCellFormat.format has no cell3D)");
            }

            return Obj(
                ("fill", format.Fill is { } fill ? FillOf(fill) : null),
                ("borders.left", column == 0 ? Border(format.BorderLeft) : null), ("borders.top", row == 0 ? Border(format.BorderTop) : null),
                ("borders.right", Border(format.BorderRight ?? (column + 1 < table.Columns.Count ? table[row, column + 1].Format.BorderLeft : null))),
                ("borders.bottom", Border(format.BorderBottom ?? (row + 1 < table.Rows.Count ? table[row + 1, column].Format.BorderTop : null))),
                ("borders.diagonalDown", Border(format.BorderDiagonalDown)), ("borders.diagonalUp", Border(format.BorderDiagonalUp)),
                ("margins.left", Margin(format.MarginLeft)), ("margins.top", Margin(format.MarginTop)), ("margins.right", Margin(format.MarginRight)), ("margins.bottom", Margin(format.MarginBottom)),
                ("anchor", format.Anchor is not { } anchor ? null : anchor == TextAnchor.Center ? "middle" : Camel(anchor)), ("anchorCenter", format.AnchorCenter), ("vertical", format.Vertical is { } vertical ? Camel(vertical) : null),
                ("horizontalOverflow", format.HorizontalOverflow is { } overflow ? Camel(overflow) : null));

            JsonNode? Border(LineProperties? line)
            {
                return line is null ? null : LineOf(line, null);
            }

            static JsonNode? Margin(Length? length)
            {
                return length is { } own ? Size(own) : null;
            }
        }

        // The flat members as the operation has them, with the short names for borders.
        private static JsonObject Nested(JsonObject format, TableRange range)
        {
            var result = new JsonObject();
            foreach ((string name, JsonNode? value) in format)
            {
                string[] parts = name.Split('.');
                if (parts.Length == 1)
                {
                    result[name] = value?.DeepClone();
                    continue;
                }

                if (result[parts[0]] is not JsonObject inner)
                {
                    result[parts[0]] = inner = [];
                }

                inner[parts[1]] = value?.DeepClone();
            }

            if (result["borders"] is JsonObject borders)
            {
                if (borders["right"] is { } right && range.ColumnSpan > 1)
                {
                    borders["insideVertical"] = right.DeepClone();
                }

                if (borders["bottom"] is { } bottom && range.RowSpan > 1)
                {
                    borders["insideHorizontal"] = bottom.DeepClone();
                }

                bool isOuter = Same("left", "top", "right", "bottom");
                bool isAll = isOuter && (range.ColumnSpan == 1 || Same("left", "insideVertical")) && (range.RowSpan == 1 || Same("left", "insideHorizontal"));
                if (isOuter)
                {
                    JsonNode line = borders["left"]!.DeepClone();
                    foreach (string side in (string[])["left", "top", "right", "bottom", .. isAll ? (string[])["insideVertical", "insideHorizontal"] : []])
                    {
                        _ = borders.Remove(side);
                    }

                    borders.Insert(0, isAll ? "all" : "outer", line);
                }

                bool Same(params string[] sides)
                {
                    return sides.All(side => borders[side] is { } line && JsonNode.DeepEquals(line, borders[sides[0]]));
                }
            }

            return result;
        }

        private void AddCellTexts(Table table, Table own, string target, Entry entry)
        {
            AddTexts(
                [.. table.Rows.SelectMany(static r => r.Cells).Where(static c => !c.IsHorizontalContinuation && !c.IsVerticalContinuation && c.TextBody is not null)
                    .Select(c => (c.TextBody!, own[c.RowIndex, c.ColumnIndex].EnsureTextBody(), Say($"{target}/cell:r{c.RowIndex}c{c.ColumnIndex}")))],
                entry);
        }

        // The formats of texts that belong together: those of the cells of a table, or of the nodes of a diagram.
        private void AddTexts(List<(TextBody Text, TextBody Own, string Owner)> all, Entry entry)
        {
            var texts = new List<(string Target, JsonObject Format)>();
            var others = new List<Format>();
            foreach ((TextBody text, TextBody own, string owner) in all.Where(static t => t.Text.Paragraphs.Any(static p => p.Items.Count > 0)))
            {
                var part = new Entry();
                AddText(text, own, owner + "/text", owner, part);
                entry.Own.AddRange(part.Own);
                texts.Add((owner + "/text", part.Formats.FirstOrDefault(static f => f is { Op: "formatText", IsLate: false })?.Members["format"]!.DeepClone().AsObject() ?? []));
                others.AddRange(part.Formats.Where(static f => f is not { Op: "formatText", IsLate: false }));
            }

            // What all texts have is written once, unless each of them needs an operation anyway.
            JsonObject common = CommonOf([.. texts.Select(static t => t.Format)]);
            if (texts.Count == 0 || texts.All(t => t.Format.Count > common.Count))
            {
                common = [];
            }

            if (common.Count > 0)
            {
                entry.Formats.AddRange(texts.Select(t => new Format(4, "formatText", t.Target, Obj(("format", common)))));
            }

            entry.Formats.AddRange(texts.Select(t => (t.Target, Format: Without(t.Format, common))).Where(static t => t.Format.Count > 0).Select(static t => new Format(5, "formatText", t.Target, Obj(("format", t.Format)))));
            entry.Formats.AddRange(others);
        }
    }
}
