// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PowerSharp.Conformance.Charts;

/// <summary>A row of a mapping table of spec 16 section 5.</summary>
/// <param name="Table">The number of the table, such as <c>5.3.1</c>.</param>
/// <param name="Cells">The cells as the chapter has them.</param>
internal sealed record ChartMappingRow(string Table, IReadOnlyList<string> Cells)
{
    /// <summary>Gets the first cell without marks.</summary>
    public string Name => Cells[0].Replace("`", string.Empty, StringComparison.Ordinal);

    public override string ToString()
    {
        return Table + " " + (Name.Length > 90 ? Name[..90] : Name);
    }
}

/// <summary>Reads the mapping tables of the chapter (T16.02.04).</summary>
internal static partial class ChartMappingTable
{
    /// <summary>Gets the rows of all tables 5.x, but not of section 5.13, whose tests are those of the workbooks.</summary>
    /// <param name="chapter">The text of the chapter.</param>
    public static IReadOnlyList<ChartMappingRow> Parse(string chapter)
    {
        List<ChartMappingRow> rows = [];
        string? table = null;
        bool isHead = false;
        foreach (string line in chapter.ReplaceLineEndings("\n").Split('\n'))
        {
            if (TitlePattern().Match(line) is { Success: true } title)
            {
                (table, isHead) = (title.Groups[1].Value, true);
            }
            else if (line.StartsWith('#') || (table is not null && !isHead && line.Length == 0))
            {
                table = null;
            }
            else if (table is not null && line.StartsWith('|'))
            {
                if (!isHead && !line.StartsWith("|-", StringComparison.Ordinal))
                {
                    rows.Add(new ChartMappingRow(table, [.. CellPattern().Split(line)[1..^1].Select(static cell => cell.Trim())]));
                }

                isHead = false;
            }
        }

        return rows;
    }

    /// <summary>Reads the chapter of the repository.</summary>
    /// <param name="root">The root of the repository.</param>
    public static IReadOnlyList<ChartMappingRow> Read(string root)
    {
        return Parse(File.ReadAllText(Path.Combine(root, "docs", "spec", "16-charts-model-data.md")));
    }

    [GeneratedRegex(@"^\*\*Table (5\.(?!13)\d+(?:\.\d+)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"(?<!\\)\|", RegexOptions.CultureInvariant)]
    private static partial Regex CellPattern();
}
