// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Benchmarks.Import;

/// <summary>
/// T31.30.01: a page of 3,000 glyphs, 200 paths and two images that becomes shapes (at most 40 ms, NFR-IMP-001), the same page as a picture of 150 DPI (at most 120 ms, NFR-IMP-002), and what it
/// takes to open a file of 1,000 pages and read its page tree (at most 150 ms and 50 MB, NFR-IMP-003).
/// </summary>
internal static class PdfImportBenchmarks
{
    private const int ManyPages = 1_000;
    private const int PictureDpi = 150;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of(
            "imp.pdf.page.editable", "import", static () => PdfBenchmarkFiles.Create(1), static file => Import(file, new PdfReadOptions { Mode = PdfImportMode.Editable }, 1), "NFR-IMP-001");
        yield return Micro.Of("imp.pdf.page.picture", "import", static () => PdfBenchmarkFiles.Create(1), static file => Import(file, Picture, 1), "NFR-IMP-002");
        yield return Micro.Of(
            "imp.pdf.open.1000pages",
            "import",
            static () => PdfBenchmarkFiles.Create(ManyPages),
            static file =>
            {
                var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
                using var document = new PdfDocument(DocumentOpener.Open(file, null, reporter, new LimitGuard(reporter, CancellationToken.None)));
                if (document.Pages.Pages.Count != ManyPages)
                {
                    throw new InvalidOperationException("Pages are missing.");
                }
            },
            "NFR-IMP-003");
    }

    internal static void Import(byte[] file, PdfReadOptions options, int pages)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, file.AsMemory(), options with { Fonts = TestFonts.Options });
        if (result.Slides.Count != pages || result.Slides[0].Shapes.Shapes.Count == 0)
        {
            throw new InvalidOperationException("The import made too little.");
        }
    }

    private static PdfReadOptions Picture => new()
    {
        Mode = PdfImportMode.Picture,
        Picture = new PagePictureOptions(PictureDpi),
        Rasterizer = static blobs => new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) }),
    };
}
