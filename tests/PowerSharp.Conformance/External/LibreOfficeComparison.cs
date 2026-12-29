// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Conformance.External;

/// <summary>A page in LibreOffice against the same page of PowerSharp.</summary>
/// <param name="Page">The number of the page from 1.</param>
/// <param name="Ssim">The structural similarity.</param>
/// <param name="PixelShare">The share of the pixels that differ by more than 16 of 255 in a channel.</param>
/// <param name="MaxDifference">The largest difference of a channel.</param>
public sealed record LibreOfficePage(int Page, double Ssim, double PixelShare, int MaxDifference);

/// <summary>The result of one written file.</summary>
/// <param name="Id">The corpus ID or another name of the deck.</param>
/// <param name="Format">The format that PowerSharp wrote, for example <c>pptx</c>.</param>
/// <param name="Pdf">The conversion to PDF, which has every slide.</param>
/// <param name="Png">The conversion to PNG, which has the first slide.</param>
/// <param name="Pages">The pages that were compared.</param>
/// <param name="Note">Why no page or not every page was compared, or <see langword="null"/>.</param>
public sealed record LibreOfficeFile(string Id, string Format, LibreOfficeConversion Pdf, LibreOfficeConversion Png, IReadOnlyList<LibreOfficePage> Pages, string? Note)
{
    /// <summary>Gets a value indicating whether LibreOffice opened the file and wrote both outputs.</summary>
    public bool IsConverted => Pdf.IsConverted && Png.IsConverted;
}

/// <summary>
/// The cross-check with LibreOffice (T36.13.02, FR-TST-340): each file that PowerSharp wrote is converted to PDF and PNG, and the pages are compared with those of the managed rasterizer. A file that
/// does not open is an error. The similarity of the pages is a second opinion only: LibreOffice lays out text in its own way, so the numbers are recorded and no threshold judges them.
/// </summary>
public sealed class LibreOfficeComparison
{
    private const int Dpi = 96;

    private readonly LibreOfficeRunner _runner;
    private readonly ViewerProgram? _pdfToPng;

    /// <summary>Initializes a comparison.</summary>
    /// <param name="runner">LibreOffice.</param>
    /// <param name="pdfToPng">The program <c>pdftoppm</c> of Poppler, which draws the pages of the PDF file. Without it (<see langword="null"/>) only the first slide is compared, from the PNG file.</param>
    public LibreOfficeComparison(LibreOfficeRunner runner, ViewerProgram? pdfToPng)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
        _pdfToPng = pdfToPng;
    }

    /// <summary>Checks one file.</summary>
    /// <param name="id">The corpus ID or another name of the deck.</param>
    /// <param name="file">What PowerSharp wrote.</param>
    /// <param name="format">Its format as a file name extension.</param>
    /// <param name="source">The presentation whose pages are compared with those of LibreOffice, or <see langword="null"/> for the file as PowerSharp reads it.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The result.</returns>
    public async Task<LibreOfficeFile> CheckAsync(string id, byte[] file, string format, Presentation? source = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(file);
        using var folder = new TestTempDirectory();
        string input = folder.WriteAllBytes("deck." + format, file);
        LibreOfficeConversion pdf = await _runner.ConvertAsync(input, "pdf", folder.GetPath("pdf"), ct);
        LibreOfficeConversion png = await _runner.ConvertAsync(input, "png", folder.GetPath("png"), ct);
        if (!pdf.IsConverted && !png.IsConverted)
        {
            return new LibreOfficeFile(id, format, pdf, png, [], null);
        }

        using Presentation? loaded = source is null ? Presentation.Load(file) : null;

        // LibreOffice leaves hidden slides out of a PDF file.
        Slide[] slides = [.. (source ?? loaded!).Slides.Where(static slide => !slide.Hidden)];
        List<RgbaImage> theirs = [];
        string? note = null;
        if (_pdfToPng is not null && pdf.OutputPath is { } document)
        {
            theirs = await DrawAsync(document, folder.GetPath("pages"), ct);
            note = theirs.Count == slides.Length ? null : FormattableString.Invariant($"LibreOffice has {theirs.Count} pages, and the deck has {slides.Length} slides that are shown.");
        }
        else if (png.OutputPath is { } picture)
        {
            theirs.Add(TestPng.Read(await File.ReadAllBytesAsync(picture, ct)).Over(255));
            note = "Only the first slide was compared: pdftoppm is not there.";
        }

        var pages = new List<LibreOfficePage>();
        for (int i = 0; i < Math.Min(theirs.Count, slides.Length); i++)
        {
            RgbaImage page = theirs[i];
            using RenderedImage image = slides[i].RenderToImage(new RasterOptions { Width = page.Width, Height = page.Height }, cancellationToken: ct);
            RgbaImage ours = TestPng.Read(image.Encode().Span).Over(255);

            // pdftoppm rounds the paper up to whole pixels, and LibreOffice the paper to 1/100 mm: a row or column more is no other size.
            int width = Math.Min(ours.Width, page.Width);
            int height = Math.Min(ours.Height, page.Height);
            if (Math.Max(ours.Width, page.Width) - width <= 1 && Math.Max(ours.Height, page.Height) - height <= 1)
            {
                ours = ours.Crop(0, 0, width, height);
                page = page.Crop(0, 0, width, height);
            }
            else
            {
                note = FormattableString.Invariant($"Page {i + 1} has another size: {ours.Width} x {ours.Height} and {page.Width} x {page.Height}.");
                continue;
            }

            var metrics = PixelMetrics.Compute(ours, page);
            pages.Add(new LibreOfficePage(i + 1, Ssim.Compute(ours, page), metrics.ShareAbove16, metrics.MaxChannelDifference));
        }

        return new LibreOfficeFile(id, format, pdf, png, pages, note);
    }

    /// <summary>Gives the results as a SARIF run for the dashboard: an error for each file that LibreOffice did not open or convert, and a note with the numbers for each page.</summary>
    /// <param name="files">The results.</param>
    /// <param name="subset">The name of the subset.</param>
    /// <param name="version">The version of LibreOffice.</param>
    /// <returns>The run.</returns>
    public static SarifRun ToSarif(IReadOnlyCollection<LibreOfficeFile> files, string subset, string version)
    {
        ArgumentNullException.ThrowIfNull(files);
        SarifRunBuilder log = HarnessRules.Create(HarnessRules.LibreOfficeHarness);
        foreach (LibreOfficeFile file in files)
        {
            string[] place = (file.Id + "." + file.Format).Split('/', 2);
            string? part = place.Length > 1 ? place[1] : null;
            foreach ((string target, LibreOfficeConversion conversion) in new[] { ("PDF", file.Pdf), ("PNG", file.Png) })
            {
                if (!conversion.IsConverted)
                {
                    _ = log.AddFinding(new HarnessFinding(conversion.IsOpened ? "PSH-LO-002" : "PSH-LO-001", target + ": " + conversion.Message, place[0], part));
                }
            }

            foreach (LibreOfficePage page in file.Pages)
            {
                _ = log.AddFinding(new HarnessFinding(
                    "PSH-LO-003",
                    FormattableString.Invariant($"Page {page.Page} has an SSIM of {page.Ssim:F4}."),
                    place[0],
                    part,
                    Metrics: new Dictionary<string, double> { ["page"] = page.Page, ["ssim"] = page.Ssim, ["pixelShare"] = page.PixelShare, ["maxDifference"] = page.MaxDifference }));
            }
        }

        return log.WithInvocation(new HarnessInvocation(subset, new Dictionary<string, string> { ["LibreOffice"] = version })
        {
            Counts = new Dictionary<string, double> { ["files"] = files.Count },
        }).Build();
    }

    /// <summary>Gives the results as a Markdown table.</summary>
    /// <param name="files">The results.</param>
    /// <param name="version">The version of LibreOffice.</param>
    /// <returns>The text, with LF line ends.</returns>
    public static string ToMarkdown(IReadOnlyCollection<LibreOfficeFile> files, string version)
    {
        ArgumentNullException.ThrowIfNull(files);
        StringBuilder text = new StringBuilder("## Files in LibreOffice ").Append(version).Append("\n\n| Deck | Format | Opens | Pages compared | SSIM, lowest and mean | Note |\n|---|---|---|---|---|---|\n");
        foreach (LibreOfficeFile file in files)
        {
            string scores = file.Pages.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{file.Pages.Min(static page => page.Ssim):F4}, {file.Pages.Average(static page => page.Ssim):F4}");
            string note = file.IsConverted ? file.Note ?? "" : "PDF: " + (file.Pdf.Message ?? "written") + "; PNG: " + (file.Png.Message ?? "written");
            text.Append(CultureInfo.InvariantCulture, $"| {file.Id} | {file.Format} | {(file.IsConverted ? "yes" : "**no**")} | {file.Pages.Count} | {scores} | {note.Replace('|', '/')} |\n");
        }

        return text.ToString();
    }

    private async Task<List<RgbaImage>> DrawAsync(string document, string folder, CancellationToken ct)
    {
        _ = Directory.CreateDirectory(folder);
        _ = await _pdfToPng!.RunAsync(["-png", "-r", Dpi.ToString(CultureInfo.InvariantCulture), document, Path.Combine(folder, "page")], ct);

        // page-01.png: as many digits as the last number has, so the names are in the order of the pages.
        var images = new List<RgbaImage>();
        foreach (string picture in Directory.EnumerateFiles(folder, "*.png").Order(StringComparer.Ordinal))
        {
            images.Add(TestPng.Read(await File.ReadAllBytesAsync(picture, ct)).Over(255));
        }

        return images;
    }
}
