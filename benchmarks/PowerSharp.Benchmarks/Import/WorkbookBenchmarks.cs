// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;

namespace PowerSharp.Benchmarks.Import;

/// <summary>
/// T31.30.03: a workbook of 10 MB that is opened and described (at most 300 ms), a table of 1,000 cells (at most 20 ms) and a chart (at most 30 ms) that are imported, NFR-IMP-007, and compiled number
/// formats (at least 2,000,000 values per second, that is 0.5 ms for 1,000 values), NFR-IMP-008.
/// </summary>
internal static class WorkbookBenchmarks
{
    private const int LargeLength = 10 * 1024 * 1024;
    private const int Columns = 10;
    private const int TableRows = 100;
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ContentTypes = "application/vnd.openxmlformats-officedocument.";

    private static readonly string[] s_formats = ["General", "0.00", "#,##0.00;[Red]-#,##0.00", "0.0%", "yyyy-mm-dd hh:mm", "0.00E+00", "# ?/?", "\"$\"#,##0_);(\"$\"#,##0)"];

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("imp.xlsx.open.10mb", "import", static () => File(LargeLength), static file =>
        {
            using var workbook = Workbook.Open(new MemoryStream(file, writable: false));
            if (workbook.Describe().Sheets.Count != 1)
            {
                throw new InvalidOperationException("The sheet is missing.");
            }
        }, "NFR-IMP-007");
        yield return Micro.Of("imp.xlsx.table.1000cells", "import", static () => new Book(), static book =>
        {
            using var presentation = Presentation.Create();
            _ = WorkbookImporter.ImportTable(presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes, book.Workbook, FormattableString.Invariant($"Data!A1:J{TableRows}"));
        }, "NFR-IMP-007");
        yield return Micro.Of("imp.xlsx.chart", "import", static () => new Book(), static book =>
        {
            using var presentation = Presentation.Create();
            _ = WorkbookImporter.ImportChart(presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes, book.Workbook, new WorkbookChartSelector("Data", Index: 0));
        }, "NFR-IMP-007");
        yield return Micro.Of("imp.numfmt.x1000", "import", static () => s_formats.Select(NumberFormatCode.Parse).ToArray(), static codes =>
        {
            Span<char> text = stackalloc char[64];
            for (int i = 0; i < Micro.Batch; i++)
            {
                if (!NumberFormatter.TryFormat(41_000.123 + (i * 7.31), codes[i % codes.Length], NumberFormatContext.Default, text, out _))
                {
                    throw new InvalidOperationException("The text is too long.");
                }
            }
        }, "NFR-IMP-008");
    }

    // A worksheet with a header, numbers and texts, and a chart of the first rows. The numbers are random enough that the file has the length, not only its parts.
    private static byte[] File(int length)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"" + ContentTypes + "spreadsheetml.sheet.main+xml\"/>"
                + "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"" + ContentTypes + "spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"" + ContentTypes + "spreadsheetml.styles+xml\"/>"
                + "<Override PartName=\"/xl/drawings/drawing1.xml\" ContentType=\"" + ContentTypes + "drawing+xml\"/><Override PartName=\"/xl/charts/chart1.xml\" ContentType=\"" + ContentTypes + "drawingml.chart+xml\"/></Types>");
            Write(zip, "_rels/.rels", Relationships(("officeDocument", "xl/workbook.xml")));
            Write(zip, "xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Write(zip, "xl/_rels/workbook.xml.rels", Relationships(("worksheet", "worksheets/sheet1.xml"), ("styles", "styles.xml")));
            Write(zip, "xl/styles.xml", $"<styleSheet xmlns=\"{Main}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.00;[Red]-#,##0.00\"/></numFmts><fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Arial\"/></font></fonts>"
                + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>"
                + "<cellXfs count=\"2\"><xf/><xf numFmtId=\"164\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
            Write(zip, "xl/worksheets/_rels/sheet1.xml.rels", Relationships(("drawing", "../drawings/drawing1.xml")));
            Write(zip, "xl/drawings/_rels/drawing1.xml.rels", Relationships(("chart", "../charts/chart1.xml")));
            Write(zip, "xl/drawings/drawing1.xml", $"<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"{Drawing}\" xmlns:r=\"{Office}\"><xdr:twoCellAnchor>"
                + "<xdr:from><xdr:col>12</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>20</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>20</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
                + "<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"2\" name=\"Chart 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>"
                + $"<a:graphic><a:graphicData uri=\"{Chart}\"><c:chart xmlns:c=\"{Chart}\" r:id=\"rId1\"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>");
            Write(zip, "xl/charts/chart1.xml", ChartPart());
            using var sheet = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open());
            sheet.Write(Declaration + $"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheetData>");
            uint random = 1;
            for (int row = 1; row <= TableRows || output.Length < length; row++)
            {
                sheet.Write(string.Create(CultureInfo.InvariantCulture, $"<row r=\"{row}\">"));
                for (int column = 0; column < Columns; column++)
                {
                    random = (random * 1_103_515_245) + 12_345;
                    char letter = (char)('A' + column);
                    sheet.Write(row == 1 || column == 0
                        ? string.Create(CultureInfo.InvariantCulture, $"<c r=\"{letter}{row}\" t=\"inlineStr\"><is><t>{(row == 1 ? "Column" : "Item")} {row * (column + 1)}</t></is></c>")
                        : string.Create(CultureInfo.InvariantCulture, $"<c r=\"{letter}{row}\" s=\"1\"><v>{((random >> 4) / 1000.0) - 60_000}</v></c>"));
                }

                sheet.Write("</row>");
            }

            sheet.Write("</sheetData><drawing r:id=\"rId1\"/></worksheet>");
        }

        return output.ToArray();
    }

    // Three series of twelve columns.
    private static string ChartPart()
    {
        var text = new StringBuilder($"<c:chartSpace xmlns:c=\"{Chart}\" xmlns:a=\"{Drawing}\"><c:chart><c:autoTitleDeleted val=\"1\"/><c:plotArea><c:layout/><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>");
        for (int series = 0; series < 3; series++)
        {
            char column = (char)('B' + series);
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"<c:ser><c:idx val=\"{series}\"/><c:order val=\"{series}\"/><c:tx><c:strRef><c:f>Data!${column}$1</c:f></c:strRef></c:tx><c:cat><c:strRef><c:f>Data!$A$2:$A$13</c:f></c:strRef></c:cat><c:val><c:numRef><c:f>Data!${column}$2:${column}$13</c:f></c:numRef></c:val></c:ser>");
        }

        return text.Append("<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea><c:plotVisOnly val=\"1\"/></c:chart></c:chartSpace>").ToString();
    }

    private static string Relationships(params (string Type, string Target)[] targets)
    {
        return "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + string.Concat(targets.Select(static (target, i) => FormattableString.Invariant($"<Relationship Id=\"rId{i + 1}\" Type=\"{Office}/{target.Type}\" Target=\"{target.Target}\"/>"))) + "</Relationships>";
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(Declaration + content);
    }

    /// <summary>A workbook that stays open.</summary>
    private sealed class Book : IDisposable
    {
        public Workbook Workbook { get; } = Workbook.Open(new MemoryStream(File(0), writable: false));

        public void Dispose()
        {
            Workbook.Dispose();
        }
    }
}
