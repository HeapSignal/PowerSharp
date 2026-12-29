// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Imaging;
using PowerSharp.Import.Html;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Import;

/// <summary>
/// The import of the same source gives the same presentation in every process and on every system (T31.29.07): the files of the PDF corpus, an HTML document and a workbook. The hashes of the
/// presentations are among those that the job of the determinism compares between the systems (<see cref="DeterminismHashes"/>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-IMP-015")]
[Requirement("FR-IMP-005")]
public sealed class ImportDeterminismTests
{
    private const string Html = """
        <!DOCTYPE html><html><head><style>p.lead { color: #204060; font-size: 14pt } td { padding: 2px 4px; border: 1px solid #888 } li::marker { color: red }</style></head><body>
        <h1>Results of the first region</h1><p class="lead">Revenue grew in <b>every</b> town, as the <a href="https://example.org/1">report</a> shows &amp; explains.</p>
        <ol type="a"><li>Sales are up<li>Costs are <em style="color:hsl(12 80% 40%)">down</em><ul><li>mostly travel</ul></ol>
        <h1>Numbers</h1><table><tr><th>Quarter<th>Value<tr><td>Q1<td>12.5<tr><td colspan=2>No others</table><pre>a  b
        c</pre></body></html>
        """;

    /// <summary>Gets the subject: a source of any kind that becomes a presentation.</summary>
    internal static DeterminismSubject Subject { get; } = new("import", Import);

    /// <summary>Gets the sources. The files of the corpus are among them where the cache has them; a PDF file that the library makes always is.</summary>
    internal static (string Name, byte[] Data)[] Sources()
    {
        return
        [
            .. PdfImportCorpus.Archive.IsCached ? PdfImportCorpus.Files.Select(static file => ("pdf/import/" + file.Name, file.Read())) : [],
            ("pdf", CreatePdf()),
            ("html", Encoding.UTF8.GetBytes(Html)),
            ("workbook", CreateWorkbook()),
        ];
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Sources_GiveTheSamePresentation_InEveryRun()
    {
        Assert.IsNull(DeterminismHarness.Run(Subject, Sources()));
    }

    private static byte[] Import(byte[] source)
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        if (source.AsSpan().StartsWith("%PDF"u8))
        {
            // The pages twice: as shapes with the fonts of the file, and as pictures.
            var options = new PdfReadOptions
            {
                Mode = PdfImportMode.Editable,
                RebuildFonts = true,
                MaxDegreeOfParallelism = EnvironmentVariation.CurrentMaxDegreeOfParallelism,
                Fonts = DeterminismFonts.Options,
                Password = SecretValue.FromChars(PdfImportCorpus.Files.Single(static file => file.Password is not null).Password),
                Rasterizer = static blobs => new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) }),
            };
            _ = PdfImporter.ImportPages(presentation, source, options);
            _ = PdfImporter.ImportPages(presentation, source, options with { Mode = PdfImportMode.Picture });
        }
        else if (source.AsSpan().StartsWith("PK"u8))
        {
            using var workbook = Workbook.Open(new MemoryStream(source, writable: false));
            ShapeList shapes = presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes;
            _ = WorkbookImporter.ImportTable(shapes, workbook, workbook.Worksheets[0].Name + "!A1:D5");
        }
        else
        {
            _ = HtmlImporter.ImportSlides(presentation, Encoding.UTF8.GetString(source));
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] CreatePdf()
    {
        return Pdf.DeterminismTests.Subjects.First(static subject => subject.Name == "export-pdf").Produce(DeterminismDecks.Drawing());
    }

    // The workbook of a chart of the library.
    private static byte[] CreateWorkbook()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        _ = presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(8), Length.FromInches(5)));
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        using Stream entry = package.Entries.Single(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal)).Open();
        using var workbook = new MemoryStream();
        entry.CopyTo(workbook);
        return workbook.ToArray();
    }
}
