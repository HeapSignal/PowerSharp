// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests with workbooks that Excel 16 made and the texts that it showed for them (T31.29.06, TR-IMP-013): number formats, cell styles, hidden rows and columns, and charts.
/// <c>eng/windows/office/New-ExcelFixtures.ps1</c> made the workbooks, which are in the corpus, and the texts, which are in <c>corpus/fixtures/import/excel</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExcelFixtureSuiteTests
{
    private const double PointsPerPixel = 0.75;

    private static readonly Rgb24 s_automatic = new(1, 2, 3);

    /// <summary>The charts of the fixture: the title that the script gave each, its type and the name that the workbook gives its kind.</summary>
    private static readonly (string Title, ChartVariant Type, string Kind)[] s_charts =
    [
        ("Type 51", ChartVariant.ClusteredColumn, "bar"),
        ("Type 57", ChartVariant.ClusteredBar, "bar"),
        ("Type 4", ChartVariant.Line, "line"),
        ("Type 5", ChartVariant.Pie, "pie"),
        ("Type -4169", ChartVariant.ScatterWithMarkers, "scatter"),
        ("Type 1", ChartVariant.Area, "area"),
        ("Type -4120", ChartVariant.Doughnut, "doughnut"),
    ];

    public static IEnumerable<object[]> Charts => Enumerable.Range(0, s_charts.Length).Select(static index => new object[] { index });

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-430")]
    [DataRow("excel-formats", 68)]
    [DataRow("excel-styles", 21)]
    [DataRow("excel-hidden", 78)]
    [DataRow("excel-charts", 11)]
    public void Cells_ShowTheTextsOfExcel(string name, int count)
    {
        using Workbook workbook = Open(name, out CollectingDiagnosticsSink sink);
        ShownCell[] cells = Shown(name);
        Assert.HasCount(count, cells);

        var failures = new List<string>();
        foreach (ShownCell cell in cells)
        {
            string text = Sheet(workbook, cell.Sheet).GetCell(cell.Address).FormattedText;
            if (Comparable(cell.Text, Sheet(workbook, cell.Sheet).GetCell(cell.Address)) != text)
            {
                failures.Add(cell.Sheet + "!" + cell.Address + ": expected '" + cell.Text + "' but was '" + text + "'");
            }
        }

        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-418")]
    public void HiddenRowsAndColumns_AreThoseOfExcel()
    {
        using Workbook workbook = Open("excel-hidden", out _);
        foreach (ShownCell cell in Shown("excel-hidden"))
        {
            WorkbookCell read = Sheet(workbook, cell.Sheet).GetCell(cell.Address);
            Assert.AreEqual(cell.Hidden, Sheet(workbook, cell.Sheet).IsRowHidden(read.Address.Row) || Sheet(workbook, cell.Sheet).IsColumnHidden(read.Address.Column), cell.Sheet + "!" + cell.Address);
        }

        // Row 3 and column B were hidden by hand, the rows 5 to 7 are a group that is closed at row 8, and a filter hides the even rows of the second sheet.
        WorkbookSheet sheet = Sheet(workbook, "Sheet1");
        Assert.AreEqual("001011100000", Flags(12, sheet.IsRowHidden));
        Assert.AreEqual("010000", Flags(6, sheet.IsColumnHidden));
        Assert.AreEqual("000011100000", Flags(12, row => sheet.Rows[row].OutlineLevel == 1));
        Assert.AreEqual("000000010000", Flags(12, row => sheet.Rows[row].Collapsed));
        Assert.AreEqual("000000000000", Flags(12, row => sheet.Rows[row].Filtered));
        Assert.AreEqual("0101010100", Flags(10, Sheet(workbook, "Filtered").IsRowHidden));
        Assert.AreEqual("0101010100", Flags(10, row => Sheet(workbook, "Filtered").Rows[row].Filtered));

        // The script asked for 20 characters and for 40 points; Excel makes whole pixels of its screen of 192 dots of them, and the file has both.
        Assert.AreEqual(40.05, sheet.GetRowHeight(1).ToPoints(), 1e-9);
        Assert.AreEqual(Math.Truncate((20.59765625 * 7) + 0.5) * PointsPerPixel, sheet.GetColumnWidth(4).ToPoints(), 1e-9);
        Assert.AreEqual(64 * PointsPerPixel, sheet.GetColumnWidth(0).ToPoints(), 1e-9);

        using var host = new ImportHost();
        Table table = host.Table(workbook, "Sheet1!A1:F12");
        Assert.AreEqual((8, 5), (table.Rows.Count, table.Columns.Count));
        Assert.AreEqual("11 13 14 15 16/21 23 24 25 26/41 43 44 45 46/81 83 84 85 86", string.Join('/', Texts(table).Take(4)));
        Assert.AreEqual("Kind Number/odd 3/odd 5/odd 7/odd 9", string.Join('/', Texts(host.Table(workbook, "Filtered!A1:B9"))));
    }

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-421")]
    [Requirement("FR-IMP-422")]
    [DataRow("A1", "11", false, "000000", null, "")]
    [DataRow("A2", "11", false, "006100", "C6EFCE", "")]
    [DataRow("A3", "11", false, "9C0006", "FFC7CE", "")]
    [DataRow("A4", "11", false, "9C5700", "FFEB9C", "")]
    [DataRow("A5", "11", true, "FA7D00", "F2F2F2", "left thin 7F7F7F, right thin 7F7F7F, top thin 7F7F7F, bottom thin 7F7F7F")]
    [DataRow("A6", "15", true, "44546A", null, "bottom thick 4472C4")]
    [DataRow("A7", "13", true, "44546A", null, "bottom thick A1B8E1")]
    [DataRow("A8", "11", true, "000000", null, "top thin 4472C4, bottom double 4472C4")]
    [DataRow("A9", "11", false, "FFFFFF", "4472C4", "")]
    [DataRow("A10", "11", false, "000000", "DBDBDB", "")]
    [DataRow("A11", "11", false, "000000", "FFFFCC", "left thin B2B2B2, right thin B2B2B2, top thin B2B2B2, bottom thin B2B2B2")]
    [DataRow("C1", "11", true, "000000", null, "")]
    [DataRow("C3", "11", false, "FF0000", null, "")]
    [DataRow("C4", "11", false, "000000", "8FAADC", "")]
    [DataRow("C6", "11", false, "000000", null, "left thick 000000, right thick 000000, top thick 000000, bottom thick 000000")]
    public void CellStyles_HaveTheLookThatExcelWrote(string address, string size, bool bold, string color, string? fill, string borders)
    {
        // The rows A2 to A11 are the built-in cell styles Good, Bad, Neutral, Calculation, Heading 1, Heading 2, Total, Accent1, 40% - Accent3 and Note. The colors
        // with a tint in the file follow the rule of ECMA-376-1:2016 section 18.8.19; the RGB of Excel was not measured.
        using Workbook workbook = Open("excel-styles", out _);
        CellStyle style = workbook.Styles[workbook.GetCell(address).StyleIndex];
        var black = new Rgb24(0, 0, 0);

        Assert.AreEqual("Calibri", style.Font.Name);
        Assert.AreEqual(size, style.Font.Size!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(bold, style.Font.Bold);
        Assert.AreEqual(color, Hex(workbook.Palette.Resolve(style.Font.Color!.Value, s_automatic)));
        Assert.AreEqual(fill, style.Fill.Pattern == "solid" ? Hex(workbook.Palette.Resolve(style.Fill.Foreground!.Value, s_automatic)) : null);
        (string Side, CellBorderLine? Line)[] lines = [("left", style.Border.Left), ("right", style.Border.Right), ("top", style.Border.Top), ("bottom", style.Border.Bottom)];
        Assert.AreEqual(borders, string.Join(", ", lines.Where(static line => line.Line is not null).Select(line => line.Side + " " + line.Line!.Value.Style + " " + Hex(workbook.Palette.Resolve(line.Line.Value.Color, black)))));
    }

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-440")]
    public void Styles_GoWithTheTable()
    {
        using Workbook workbook = Open("excel-styles", out CollectingDiagnosticsSink sink);
        WorkbookSheet sheet = workbook.Worksheets[0];
        CellRange merged = sheet.MergedRanges.Single();
        Assert.AreEqual((0, 4, 1, 5), (merged.Start.Row, merged.Start.Column, merged.End.Row, merged.End.Column));
        CellAlignment wrapped = workbook.Styles[workbook.GetCell("C1").StyleIndex].Alignment;
        Assert.AreEqual(("center", true), (wrapped.Horizontal, wrapped.WrapText));
        Assert.AreEqual(45, workbook.Styles[workbook.GetCell("C2").StyleIndex].Alignment.TextRotation);

        using var host = new ImportHost();
        Table table = host.Table(workbook, "A1:F11");
        Assert.AreEqual((11, 6), (table.Rows.Count, table.Columns.Count));
        Assert.AreEqual((2, 2), (table[0, 4].RowSpan, table[0, 4].ColumnSpan));
        Assert.AreEqual("Rich text", table[2, 2].TextBody!.GetPlainText());
        Assert.AreEqual(15, table[5, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Size!.Value.ToPoints(), 1e-9);

        // A table cell can be turned by quarters only; the text at 45 degrees stays level and is reported.
        Assert.AreEqual("PS3155", SheetPackages.Codes(sink));
        using var loaded = Presentation.Load(host.Save());
        Assert.HasCount(1, loaded.Slides[0].Shapes.Shapes.OfType<Table>().ToArray());
    }

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-450")]
    [Requirement("FR-IMP-453")]
    public void Charts_AreListedWithTheirPlaces()
    {
        using Workbook workbook = Open("excel-charts", out _);
        IReadOnlyList<WorkbookChartInfo> charts = workbook.Worksheets[0].Charts;

        CollectionAssert.AreEqual(s_charts.Select(static chart => chart.Kind).ToArray(), charts.Select(static chart => chart.ChartKind).ToArray());
        for (int i = 0; i < charts.Count; i++)
        {
            // The script put them at 260 points from the left, each 210 points under the one before, with 320 by 200 points. A file ties a chart to its cells, and the columns
            // are 64 pixels of 96 dots an inch here, 48 points, but 51 points on the screen where Excel wrote it (excel-widths.json). So the places across differ by that.
            Assert.AreEqual(260d / 51 * 48, charts[i].AnchorBounds.X.ToPoints(), 1, charts[i].Name);
            Assert.AreEqual(320d / 51 * 48, charts[i].AnchorBounds.Width.ToPoints(), 1, charts[i].Name);
            Assert.AreEqual(80 + (i * 210), charts[i].AnchorBounds.Y.ToPoints(), 0.5, charts[i].Name);
            Assert.AreEqual(200, charts[i].AnchorBounds.Height.ToPoints(), 0.5, charts[i].Name);
        }
    }

    [TestMethod]
    [Requirement("TR-IMP-013")]
    [Requirement("FR-IMP-452")]
    [DynamicData(nameof(Charts))]
    public void Charts_ComeWithTypeTitleAndValues(int index)
    {
        using Workbook workbook = Open("excel-charts", out CollectingDiagnosticsSink sink);
        using var host = new ImportHost();
        _ = WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector("Sheet1", Index: index));
        byte[] saved = host.Save();
        using var loaded = Presentation.Load(saved);
        Chart chart = loaded.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single().Chart;

        Assert.AreEqual((s_charts[index].Type, s_charts[index].Title), (chart.Type, chart.GetEffectiveTitle()));
        Assert.AreEqual("North 1,3,2 / South 4,2,5", DataCharts.Values(chart));
        Assert.HasCount(1, ImportHost.Names(saved, "ppt/embeddings/"));
        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    /// <summary>
    /// The text of Excel without what depends on the width of its column: the blanks that <c>*</c> fills a column with, which spec 16 section 6.13 leaves out, and the number signs
    /// that Excel shows for a date before its calendar, for which section 6.13.7 gives the number as General.
    /// </summary>
    private static string Comparable(string text, WorkbookCell cell)
    {
        if (text.Length > 0 && text.All(static c => c == '#'))
        {
            Assert.IsLessThan(0, cell.Value.Number, cell.Name);
            return cell.Value.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        return text.StartsWith("  ", StringComparison.Ordinal) ? " " + text.TrimStart(' ') : text;
    }

    private static string Flags(int count, Func<int, bool> flag)
    {
        return string.Concat(Enumerable.Range(0, count).Select(i => flag(i) ? '1' : '0'));
    }

    private static IEnumerable<string> Texts(Table table)
    {
        return Enumerable.Range(0, table.Rows.Count).Select(row => string.Join(' ', Enumerable.Range(0, table.Columns.Count).Select(column => table[row, column].TextBody!.GetPlainText())));
    }

    private static WorkbookSheet Sheet(Workbook workbook, string name)
    {
        return workbook.Worksheets.Single(sheet => sheet.Name == name);
    }

    private static string Hex(Rgb24 color)
    {
        return Convert.ToHexString([color.R, color.G, color.B]);
    }

    private static Workbook Open(string name, out CollectingDiagnosticsSink sink)
    {
        CorpusFile file = CorpusApi.Default.Get("team-authored/" + name);
        if (!file.IsCached)
        {
            Assert.Inconclusive(file.Id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return SheetPackages.Open(file.ReadAllBytes(), SheetPackages.Collect(out sink));
    }

    private static ShownCell[] Shown(string name)
    {
        string path = Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "fixtures", "import", "excel", name + ".json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        return [.. json.RootElement.GetProperty("cells").EnumerateArray().Select(static cell => new ShownCell(
            cell.GetProperty("sheet").GetString()!, cell.GetProperty("cell").GetString()!, cell.GetProperty("text").GetString()!, cell.GetProperty("hidden").GetBoolean()))];
    }

    private sealed record ShownCell(string Sheet, string Address, string Text, bool Hidden);
}
