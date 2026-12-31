// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests of sizes and hidden rows and columns (T31.26.04, FR-IMP-418, FR-IMP-419, spec 31 section 6.11). The expected pixels follow from the formula and the example of
/// ECMA-376-1:2016 section 18.3.1.13, and from what Excel 16 measured for five default fonts (<c>docs/research/windows/excel-widths.json</c>).
/// </summary>
/// <remarks>
/// Excel counts in the pixels of the screen, and the screen of the measurements had 192 dots an inch: 100 characters of Calibri at 11 points were 1,509 pixels of 15 a digit, and
/// not twice 705 of 7. So the tests compare in those pixels, with the width of a digit there. PowerSharp gives the sizes of a screen of 96 dots, whatever the computer has.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColumnWidthTests
{
    private const double PointsPerPixel = 0.75;
    private const double MeasuredPixelsPerPoint = 192d / 72;

    /// <summary>The default fonts that were measured, the name of the workbook in the corpus, and the pixels of the widest digit.</summary>
    public static IEnumerable<object[]> MeasuredFonts =>
    [
        ["Calibri", 11, 15],
        ["Arial", 10, 15],
        ["Aptos Narrow", 11, 15],
        ["Times New Roman", 12, 16],
        ["Calibri", 14, 19],
    ];

    [TestMethod]
    [Requirement("FR-IMP-419")]
    [DataRow(8.7109375, 7, 61)] // Eight characters of the example of the standard with the padding of 5 pixels.
    [DataRow(9.140625, 7, 64)]
    [DataRow(10.7109375, 7, 75)]
    [DataRow(1, 7, 7)]
    [DataRow(0, 7, 0)]
    [DataRow(255, 7, 1785)]
    [DataRow(8.88671875, 9, 80)]
    public void ColumnWidth_FollowsTheFormula(double characters, int digitWidth, int pixels)
    {
        Assert.AreEqual(pixels, ColumnWidths.ToPixels(characters, digitWidth));
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"2\" max=\"3\" width=\"" + characters.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "\" customWidth=\"1\"/></cols><sheetData/>",
            new WorkbookOpenOptions { MaximumDigitWidth = digitWidth });
        WorkbookSheet sheet = workbook.Worksheets[0];
        Assert.AreEqual(pixels * PointsPerPixel, sheet.GetColumnWidth(1).ToPoints(), 1e-9);
        Assert.AreEqual(sheet.GetColumnWidth(1), sheet.GetColumnWidth(2));
        Assert.AreEqual((digitWidth == 7 ? 64 : 80) * PointsPerPixel, sheet.GetColumnWidth(0).ToPoints(), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    public void Defaults_ComeFromTheSheetFormat()
    {
        using Workbook own = SheetPackages.Open("<sheetFormatPr baseColWidth=\"10\" defaultColWidth=\"10.7109375\" defaultRowHeight=\"20\"/><sheetData><row r=\"2\" ht=\"33.5\" customHeight=\"1\"/></sheetData>");
        using Workbook characters = SheetPackages.Open("<sheetFormatPr baseColWidth=\"10\" defaultRowHeight=\"12.75\"/><sheetData/>");
        using Workbook none = SheetPackages.Open("<sheetData/>");

        Assert.AreEqual(75 * PointsPerPixel, own.Worksheets[0].GetColumnWidth(5).ToPoints(), 1e-9);
        Assert.AreEqual(20, own.Worksheets[0].GetRowHeight(0).ToPoints(), 1e-9);
        Assert.AreEqual(33.5, own.Worksheets[0].GetRowHeight(1).ToPoints(), 1e-9);
        Assert.AreEqual(80 * PointsPerPixel, characters.Worksheets[0].GetColumnWidth(0).ToPoints(), 1e-9);
        Assert.AreEqual(12.75, characters.Worksheets[0].GetRowHeight(7).ToPoints(), 1e-9);
        Assert.AreEqual(15, none.Worksheets[0].GetRowHeight(0).ToPoints(), 1e-9);
        Assert.AreEqual(64 * PointsPerPixel, none.Worksheets[0].GetColumnWidth(0).ToPoints(), 1e-9);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => none.Worksheets[0].GetColumnWidth(16_384));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => none.Worksheets[0].GetRowHeight(-1));
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    [DynamicData(nameof(MeasuredFonts))]
    public void Widths_AreThoseOfExcel(string font, int size, int digitWidth)
    {
        JsonElement measured = Measured(font, size);
        int padding = ColumnWidths.PaddingOf(digitWidth);

        Assert.AreEqual(Pixels(measured.GetProperty("defaultPoints")), ColumnWidths.DefaultPixels(8, digitWidth), "default");
        foreach (JsonElement width in measured.GetProperty("widths").EnumerateArray())
        {
            // What a file says for a number of characters (section 18.3.1.13): the pixels of the characters and the padding, in digits, cut off at 1/256. Less than one
            // character is a part of the pixels of one.
            double characters = width.GetProperty("characters").GetDouble();
            double pixels = characters < 1 ? Math.Round(characters * (digitWidth + padding)) : Math.Round(characters * digitWidth) + padding;
            double inFile = Math.Truncate(pixels / digitWidth * 256) / 256;
            string name = characters.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.AreEqual(Pixels(width.GetProperty("points")), ColumnWidths.ToPixels(inFile, digitWidth), name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    [DynamicData(nameof(MeasuredFonts))]
    public void Workbooks_HaveTheSizesThatExcelMeasured(string font, int size, int digitWidth)
    {
#pragma warning disable CA1308 // The names of the corpus have small letters.
        string id = "team-authored/excel-widths-" + font.Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant() + "-" + size.ToString(System.Globalization.CultureInfo.InvariantCulture);
#pragma warning restore CA1308
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        JsonElement measured = Measured(font, size);
        using Workbook workbook = SheetPackages.Open(file.ReadAllBytes(), new WorkbookOpenOptions { MaximumDigitWidth = digitWidth });
        WorkbookSheet sheet = workbook.Worksheets[0];

        // The second column has the last width of the list, 255 characters, and the first row a text of 72 points. Excel gives heights with one decimal.
        Assert.AreEqual((font, (double?)size), (workbook.Styles.DefaultFont.Name, workbook.Styles.DefaultFont.Size));
        Assert.AreEqual(Pixels(measured.GetProperty("defaultPoints")), sheet.GetColumnWidth(0).ToPoints() / PointsPerPixel, 1e-9);
        Assert.AreEqual(Pixels(measured.GetProperty("widths").EnumerateArray().Last().GetProperty("points")), sheet.GetColumnWidth(1).ToPoints() / PointsPerPixel, 1e-9);
        Assert.AreEqual(measured.GetProperty("standardHeight").GetDouble(), sheet.GetRowHeight(1).ToPoints(), 0.0501);
        Assert.AreEqual(measured.GetProperty("heights").EnumerateArray().Last().GetProperty("points").GetDouble(), sheet.GetRowHeight(0).ToPoints(), 0.0501);
    }

    [TestMethod]
    [Requirement("FR-IMP-418")]
    public void HiddenRowsAndColumns_AreReportedWithTheReason()
    {
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"2\" max=\"2\" width=\"9\" hidden=\"1\"/><col min=\"3\" max=\"4\" width=\"9\" hidden=\"1\" outlineLevel=\"1\"/><col min=\"5\" max=\"5\" width=\"9\" collapsed=\"1\"/></cols>"
            + "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c><c r=\"E1\"><v>5</v></c></row><row r=\"2\" hidden=\"1\"><c r=\"A2\"><v>12</v></c></row>"
            + "<row r=\"3\" hidden=\"1\" outlineLevel=\"2\"/><row r=\"4\" collapsed=\"1\"><c r=\"A4\"><v>14</v></c></row><row r=\"6\" hidden=\"1\"/></sheetData><autoFilter ref=\"A1:E2\"/>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        Assert.AreEqual("01110", string.Concat(Enumerable.Range(0, 5).Select(i => sheet.IsColumnHidden(i) ? '1' : '0')));
        Assert.AreEqual("011001", string.Concat(Enumerable.Range(0, 6).Select(i => sheet.IsRowHidden(i) ? '1' : '0')));
        Assert.IsTrue(sheet.Rows[1].Filtered);
        Assert.IsFalse(sheet.Rows[5].Filtered);
        Assert.AreEqual((2, false), (sheet.Rows[2].OutlineLevel, sheet.Rows[2].Collapsed));
        Assert.IsTrue(sheet.Rows[3].Collapsed);
        Assert.IsTrue(sheet.Columns[4].Collapsed);
        Assert.AreEqual(1, sheet.Columns[2].OutlineLevel);

        WorkbookRange shown = workbook.GetRange("A1:E4", new RangeReadOptions { IncludeHidden = false });
        int[] expected = [0, 3];
        CollectionAssert.AreEqual(expected, shown.Rows.ToArray());
        int[] expected2 = [0, 4];
        CollectionAssert.AreEqual(expected2, shown.Columns.ToArray());
        Assert.AreEqual("1|5|14|", string.Join('|', shown.Cells.Select(static cell => cell.FormattedText)));
        Assert.AreEqual(20, workbook.GetRange("A1:E4").Cells.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-418")]
    public void HiddenByDefault_HidesTheRowsThatTheFileDoesNotList()
    {
        using Workbook workbook = SheetPackages.Open("<sheetFormatPr defaultRowHeight=\"15\" zeroHeight=\"1\"/><sheetData><row r=\"2\"><c r=\"A2\"><v>1</v></c></row></sheetData>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        Assert.IsTrue(sheet.IsRowHidden(0));
        Assert.IsFalse(sheet.IsRowHidden(1));
        Assert.IsTrue(sheet.IsRowHidden(1_048_575));
        Assert.AreEqual(15, sheet.Rows.OffsetOf(1_048_575).ToPoints(), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    public void Offsets_AreTheSumOfTheSizesThatAreShown()
    {
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"1\" max=\"1\" width=\"9.140625\"/><col min=\"3\" max=\"3\" width=\"20\" hidden=\"1\"/></cols><sheetData><row r=\"2\" ht=\"30\"/><row r=\"4\" hidden=\"1\"/></sheetData>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        int[] expected = [0, 64, 128, 128, 192];
        CollectionAssert.AreEqual(expected, Enumerable.Range(0, 5).Select(i => (int)Math.Round(sheet.Columns.OffsetOf(i).ToPoints() / PointsPerPixel)).ToArray());
        CollectionAssert.AreEqual(new[] { 0d, 15, 45, 60, 60, 75 }, Enumerable.Range(0, 6).Select(i => sheet.Rows.OffsetOf(i).ToPoints()).ToArray());
    }

    private static JsonElement Measured(string font, int size)
    {
        string path = Path.Combine(CorpusApi.Default.RepositoryRoot, "docs", "research", "windows", "excel-widths.json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        return json.RootElement.GetProperty("fonts").EnumerateArray().Single(entry => entry.GetProperty("font").GetString() == font && entry.GetProperty("size").GetInt32() == size).Clone();
    }

    private static int Pixels(JsonElement points)
    {
        double pixels = points.GetDouble() * MeasuredPixelsPerPoint;
        Assert.AreEqual(Math.Round(pixels), pixels, 1e-9, "Not a whole number of pixels of the screen of the measurement.");
        return (int)Math.Round(pixels);
    }
}
