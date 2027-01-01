// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>Tests of the plain rows that a large worksheet has read from its bytes (NFR-IMP-007, FR-CHM-272): the cells, the layout, the reports and their places are those of the XML reader.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMP-007")]
[Requirement("FR-CHM-272")]
public sealed class WorksheetPlainRowsTests
{
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:x14ac=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac\">"
        + "<sheetFormatPr defaultRowHeight=\"15\" zeroHeight=\"1\"/><cols><col min=\"2\" max=\"3\" style=\"1\"/></cols><sheetData>";

    private static readonly string[] s_plain =
    [
        "<row r=\"{0}\"><c r=\"A{0}\"><v>{0}.25</v></c><c r=\"B{0}\" s=\"1\"><v>-12345.678</v></c></row>",
        "<row r=\"{0}\" spans=\"1:3\" x14ac:dyDescent=\"0.25\"><c r=\"A{0}\" t=\"s\"><v>1</v></c><c r=\"C{0}\" t=\"b\"><v>1</v></c></row>",
        "<row r=\"{0}\" s=\"2\" customFormat=\"1\" ht=\"20.5\" customHeight=\"1\" hidden=\"1\"><c r=\"A{0}\" t=\"e\"><v>#DIV/0!</v></c><c r=\"D{0}\"/><c r=\"E{0}\" s=\"1\"/></row>",
        "<row><c><v>1E-7</v></c><c><v>123456789012345678</v></c><c t=\"n\"><v>1e400</v></c><c><v>0.1</v></c><c><v>-0</v></c><c><v> </v></c></row>",
        "<row r=\"{0}\" outlineLevel=\"2\" collapsed=\"true\"><c r=\"A{0}\" t=\"inlineStr\"><is><t>Gr\u00FC\u00DFe &amp; _x000D_ \uD83D\uDE00</t></is></c></row>",
        "<row r=\"{0}\"><c r=\"A{0}\" t=\"str\"><f>B1&amp;\"&lt;\"</f><v>a b</v></c><c r=\"B{0}\"><f ca=\"1\">NOW()</f><v>4</v></c><c r=\"C{0}\"><f t=\"shared\" ref=\"C{0}:C9999\" si=\"{0}\">A1</f></c><c r=\"D{0}\"><f t=\"shared\" si=\"{0}\"/><v>2</v></c></row>",
        "<row r=\"{0}\"/>",
        "<row r=\"{0}\">\n  <c r=\"A{0}\">\n    <f t=\"array\" ref=\"A{0}:B{0}\">TRANSPOSE(A1:A2)</f>\r\n    <v>3</v>\n  </c>\n</row>\n",
    ];

    /// <summary>Gets rows that the XML reader has to read, among them each report and each kind of damage.</summary>
    public static IEnumerable<object[]> OddRows { get; } =
    [
        ["<row r=\"{0}\"><c r=\"A{0}\"><v>7</v></c><c r=\"??\"><v>1</v></c><c r=\"C{0}\"><v>8</v></c></row>"],
        ["<row r=\"0\"><c r=\"A{0}\"><v>7</v></c></row>"],
        ["<row><c r=\"A{0}\"><v>7</v></c><c><v>text</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" t=\"s\"><v>99</v></c></row>"],
        ["<row r=\"{0}\" hidden=\"maybe\"><c r=\"A{0}\" s=\"x\"><v>7</v></c></row>"],
        ["<row r=\"{0}\" ht=\"-4\"/><row><c><v>5</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\"><f t=\"shared\">A1</f><v>1</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\"><f t=\"dataTable\" ref=\"A1:B2\" dt2D=\"1\" r1=\"A1\"/><v>1</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" t=\"inlineStr\"><is><r><rPr><b/></rPr><t>bold</t></r><r><t xml:space=\"preserve\"> </t></r></is></c></row>"],
        ["<row r=\"{0}\"><!-- </row> --><c r=\"A{0}\"><v>7</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" t=\"str\"><v><![CDATA[</row>]]>x</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\"><v>7</v></c></row >"],
        ["<x:row xmlns:x=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" r=\"{0}\"><x:c r=\"A{0}\"><x:v>7</x:v></x:c></x:row>"],
        ["<row xmlns=\"urn:other\" r=\"{0}\"><c r=\"A{0}\"><v>7</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"a{0}\"><v>&#55;</v></c><c r=\"B{0}\" t=\"d\"><v>2024-02-29</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\"><v>7</v></c><extLst><ext><row/></ext></extLst></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\"><v>7</v></c><c r=\"B{0}\"><v>8</c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" r=\"B{0}\"><v>7</v></c></row>"],
        ["<row r=\"{0}\" y:z=\"1\"><c r=\"A{0}\"><v>7</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" t=\"str\"><v>a\u0001</v></c></row>"],
        ["<row r=\"{0}\"><c r=\"A{0}\" t=\"str\"><v>]]></v></c></row>"],
        ["</sheetData><sheetData>"],
    ];

    [TestMethod]
    public void PlainRows_AreTakenFromTheBytesWithTheSameCells()
    {
        string sheet = Head + Rows(1, 4000) + "</sheetData><mergeCells><mergeCell ref=\"A1:B1\"/></mergeCells></worksheet>";

        long plain = AssertSame(Encoding.UTF8.GetBytes(sheet));

        Assert.IsGreaterThan(3900, plain);
    }

    [TestMethod]
    [DynamicData(nameof(OddRows))]
    public void OddRow_BetweenPlainOnes_IsReadAndReportedAsByTheXmlReader(string row)
    {
        string odd = string.Format(CultureInfo.InvariantCulture, row, 2000);
        string rows = Head + Rows(1, 1999) + odd + Rows(2001, 1000) + "\n " + odd.Replace("2000", "3001", StringComparison.Ordinal) + Rows(3002, 300) + "</sheetData></worksheet>";

        long plain = AssertSame(Encoding.UTF8.GetBytes(rows));

        Assert.IsGreaterThan(1900, plain);
    }

    [TestMethod]
    public void Part_ThatEndsInTheMiddle_KeepsTheSameCells()
    {
        byte[] sheet = Encoding.UTF8.GetBytes(Head + Rows(1, 3000));
        foreach (int length in new[] { sheet.Length, sheet.Length - 1, sheet.Length - 4, sheet.Length - 20, sheet.Length / 2 })
        {
            _ = AssertSame(sheet[..length]);
        }
    }

    [TestMethod]
    public void OtherEncoding_IsLeftToTheXmlReader()
    {
        string sheet = Head + Rows(1, 500) + "</sheetData></worksheet>";

        Assert.AreEqual(0, AssertSame(Encoding.Latin1.GetBytes(sheet.Replace("UTF-8", "iso-8859-1", StringComparison.Ordinal))));
        Assert.AreEqual(0, AssertSame(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(sheet.Replace("UTF-8", "UTF-16", StringComparison.Ordinal))).ToArray()));
        Assert.IsGreaterThan(300, AssertSame(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sheet)).ToArray()));
    }

    [TestMethod]
    public void RowLongerThanTheBuffer_IsRead()
    {
        string cells = string.Concat(Enumerable.Range(0, 16_384).Select(static i => "<c s=\"1\"><v>" + (i * 1.5).ToString(CultureInfo.InvariantCulture) + "</v><f>" + new string('A', 30) + "</f></c>"));
        string sheet = Head + Rows(1, 100) + "<row r=\"101\">" + cells + "</row>" + Rows(102, 100) + "</sheetData></worksheet>";

        Assert.IsGreaterThan(150, AssertSame(Encoding.UTF8.GetBytes(sheet)));
    }

    [TestMethod]
    public void Limits_OfCellsAndOfThePart_Hold()
    {
        byte[] sheet = Encoding.UTF8.GetBytes(Head + Rows(1, 4000) + "</sheetData></worksheet>");

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(sheet, 0, new ChartWorkbookOptions { MaxCells = 3000 }));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(sheet, 0, limits: ResourceLimits.Server with { MaxXmlPartBytes = 100_000 }));
    }

    // Plain rows of every kind, without those that the pattern would give twice.
    private static string Rows(int first, int count)
    {
        var text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture, CompositeFormat.Parse(s_plain[(i * 7 / 3) % s_plain.Length]), first + i);
        }

        return text.ToString();
    }

    private static long AssertSame(byte[] sheet)
    {
        (string expected, _) = Read(sheet, long.MaxValue);
        (string actual, long plain) = Read(sheet, 0);

        foreach ((string one, string other) in expected.Split('\n').Zip(actual.Split('\n')))
        {
            Assert.AreEqual(one, other);
        }

        Assert.AreEqual(expected.Length, actual.Length);
        return plain;
    }

    private static (string Content, long PlainRows) Read(byte[] sheet, long plainRowsFrom, ChartWorkbookOptions? options = null, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var strings = new TestWorkbookPart("sharedStrings.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml", "sharedStrings", WorkbookTestPackages.Utf8("<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>zero</t></si><si><t>one</t></si></sst>"));
        using var file = new MemoryStream(WorkbookTestPackages.Package(worksheetParts: [sheet], extraParts: [strings]));
        ChartWorkbook workbook = WorkbookPackageReader.Read(file, options ?? ChartWorkbookOptions.Default, scope).Workbook!;
        WorkbookPackageSource source = workbook.Source!;
        source.PlainRowsFrom = plainRowsFrom;
        source.KeepLayout = true;
        Worksheet worksheet = workbook.Worksheets[0];
        var text = new StringBuilder();
        foreach (StoredCell cell in worksheet.Store.GetOrdered())
        {
            CellRecord r = cell.Record;
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"{cell.Row},{cell.Column}: {r.Value} {BitConverter.DoubleToInt64Bits(r.Value.Number)} {r.Formula}|{r.NumberFormat}|{r.BuiltInNumberFormatId}|{r.StyleIndex}|{r.SharedStringIndexPlusOne}|{r.FormulaDetails?.Kind}{r.FormulaDetails?.Range}{r.FormulaDetails?.SharedIndex}{r.FormulaDetails?.CalculateAlways}{r.FormulaDetails?.OtherAttributes.Count}");
        }

        SheetLayout layout = worksheet.Layout!;
        _ = text.AppendJoin(' ', worksheet.RowStyles.OrderBy(static style => style.Key)).AppendLine()
            .AppendJoin(' ', layout.ListedRows.Order()).AppendLine()
            .AppendJoin(' ', layout.Rows.OrderBy(static row => row.Key).Select(static row => (row.Key, row.Value.Height, row.Value.OutlineLevel, row.Value.Collapsed))).AppendLine()
            .AppendJoin(' ', Enumerable.Range(0, 4100).Where(worksheet.IsRowHidden)).AppendLine()
            .AppendJoin(' ', worksheet.MergedRanges).AppendLine()
            .Append(source.CellBudget!.Count).AppendLine()
            .AppendJoin('\n', sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Location));
        return (text.ToString(), source.PlainRowCount);
    }
}
