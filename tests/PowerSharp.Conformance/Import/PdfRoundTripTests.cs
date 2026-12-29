// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Import.Pdf;
using PowerSharp.Pictures;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Import;

/// <summary>
/// Decks of the corpus go to PDF and back in editable mode (T31.29.02). Each paragraph of a slide has to be on the imported slide in one piece, so characters in another order count as lost. The pictures
/// that a slide should come back with are counted in its display list, which neither the PDF export nor the import writes: pictures of vector formats become shapes, the poster of a video or an embedded
/// object is a picture, and a picture that is cut to a form is a shape that is filled with it. Where the page has effects or fills that PDF does not have, the export draws pictures of its own (a shadow,
/// for example), and there may be more, but never fewer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-IMP-006")]
public sealed class PdfRoundTripTests
{
    private const double MinimumCharacters = 0.99;
    private const double MinimumMedianSsim = 0.90;
    private const int ListedSlides = 40;

    // What a PDF page can say (FR-PDF-101). The export draws a picture of everything else, such as an effect, a gradient that follows a form or the sum of colors at the edges of a solid.
    private const BackendCapabilities PdfConstructs = BackendCapabilities.BlendModes | BackendCapabilities.RectGradients | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs | BackendCapabilities.Links | BackendCapabilities.StructureTags | BackendCapabilities.Isolation;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void DecksOfTheCorpus_ComeBackFromPdf()
    {
        CorpusFile[] files = [.. CorpusApi.Query("format:pptx and not hostile and not malformed").Where(static file => file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("No deck of the corpus is in the cache; run: " + CorpusApi.FetchCommand);
        }

        var results = new ConcurrentBag<SlideResult>();
        var slideCounts = new ConcurrentBag<string>();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 4), CancellationToken = TestContext.CancellationToken };
        _ = Parallel.ForEach(files, parallel, file => Run(file, results, slideCounts, TestContext.CancellationToken));

        SlideResult[] slides = [.. results.OrderBy(static slide => slide.Name, StringComparer.Ordinal)];
        double characters = slides.Sum(static slide => (double)slide.Found) / slides.Sum(static slide => slide.Characters);
        double median = Thresholds.Median(slides.Select(static slide => slide.Ssim));
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{files.Length} decks, {slides.Length} slides, characters {characters:P3}, median SSIM {median:F4}"));
        TestContext.WriteLine(List(slides.Where(static slide => slide.Found < slide.Characters)));

        Assert.IsEmpty(slideCounts, string.Join('\n', slideCounts));
        SlideResult[] pictures = [.. slides.Where(static slide => slide.IsExact ? slide.ImportedPictures != slide.Pictures : slide.ImportedPictures < slide.Pictures)];
        Assert.IsEmpty(pictures, List(pictures));
        Assert.IsGreaterThanOrEqualTo(MinimumCharacters, characters, List(slides.Where(static slide => slide.Found < slide.Characters)));
        Assert.IsGreaterThanOrEqualTo(MinimumMedianSsim, median, List(slides.OrderBy(static slide => slide.Ssim)));
    }

    private static string List(IEnumerable<SlideResult> slides)
    {
        return string.Join('\n', slides.Take(ListedSlides).Select(static slide => string.Create(
            CultureInfo.InvariantCulture,
            $"{slide.Name}: {slide.Found} of {slide.Characters} characters, {slide.ImportedPictures} of {slide.Pictures} pictures{(slide.IsExact ? string.Empty : " or more")}, SSIM {slide.Ssim:F4}")));
    }

    private static void Run(CorpusFile file, ConcurrentBag<SlideResult> results, ConcurrentBag<string> slideCounts, CancellationToken cancellationToken)
    {
        var clock = new TestClock();
        var rendering = new RenderOptions { Fonts = TestFonts.Options, Time = clock, MaxDegreeOfParallelism = 1 };
        using var source = Presentation.Load(file.ReadAllBytes());
        using var pdf = new MemoryStream();
        _ = source.SaveAsPdf(pdf, new PdfExportOptions { Pages = ExportPageSelection.All with { IncludeHidden = true }, Rendering = rendering }, cancellationToken);
        using var imported = Presentation.Create();
        _ = PdfImporter.ImportPages(imported, pdf.ToArray(), new PdfReadOptions { Fonts = TestFonts.Options }, cancellationToken);
        if (imported.Slides.Count != source.Slides.Count)
        {
            slideCounts.Add($"{file.Id}: {source.Slides.Count} slides came back as {imported.Slides.Count}");
            return;
        }

        // The scene draws a shape that a perspective camera sees as a picture, when it has a rasterizer for it, as in the export.
        RenderOptions drawing = rendering with { Contributors = rendering.Contributors with { Islands = new ManagedRasterBackend() } };
        for (int i = 0; i < source.Slides.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (Slide slide, Slide back) = (source.Slides[i], imported.Slides[i]);
            (int characters, int found) = CompareText(Texts(slide, clock), string.Concat(Texts(back, clock)));
            DisplayList page = slide.BuildDisplayList(drawing, cancellationToken);
            bool isExact = FallbackPlanner.Plan(page, PdfConstructs).IsEmpty;
            int pictures = CountPictures(page, page.Commands, page.Payloads, ref isExact);
            results.Add(new SlideResult(
                string.Create(CultureInfo.InvariantCulture, $"{file.Id} {i + 1:D3}"),
                characters,
                found,
                pictures,
                CountPictures(back.Shapes.Shapes),
                isExact,
                Compare(slide, back, rendering, cancellationToken)));
        }
    }

    private static IEnumerable<string> Texts(Slide slide, TestClock clock)
    {
        return SlideTextParts.Paragraphs(slide, FieldContext.For(slide, clock))
            .Select(static text => string.Concat(text.Normalize(NormalizationForm.FormC).Where(static character => !char.IsWhiteSpace(character) && !char.IsControl(character))));
    }

    // The longest paragraphs first, so that a short one does not take a part of a long one.
    private static (int Characters, int Found) CompareText(IEnumerable<string> paragraphs, string page)
    {
        (int characters, int found) = (0, 0);
        foreach (string paragraph in paragraphs.OrderByDescending(static text => text.Length))
        {
            characters += paragraph.Length;
            int at = page.IndexOf(paragraph, StringComparison.Ordinal);
            if (at >= 0)
            {
                found += paragraph.Length;
                page = string.Concat(page.AsSpan(0, at), "\0", page.AsSpan(at + paragraph.Length));
            }
        }

        return (characters, found);
    }

    private static int CountPictures(IEnumerable<Shape> shapes)
    {
        return shapes.Where(static shape => !shape.IsHidden).Sum(static shape => shape switch
        {
            ShapeGroup group => CountPictures(group.Shapes),
            PictureShape or VectorShape { Format.Fill: PictureFill } => 1,
            _ => 0,
        });
    }

    private static int CountPictures(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, ref bool isExact)
    {
        int count = 0;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.DrawImage when page.Resources.Images[command.AsDrawImage(payloads).Image] is ImageResource { VectorContent: { } vector }:
                    count += CountPictures(page, page.Resources.SubLists[vector].Commands, page.Resources.SubLists[vector].Payloads, ref isExact);
                    break;
                case Opcode.DrawImage:
                    count++;
                    break;
                case Opcode.DrawList:
                    SubList list = page.Resources.SubLists[command.AsDrawList(payloads).SubList];
                    count += CountPictures(page, list.Commands, list.Payloads, ref isExact);
                    break;
                case Opcode.FillPath when page.Resources.Paints[command.AsFillPath().Paint] is not (SolidPaint or LinearGradientPaint or RadialGradientPaint):
                    isExact = false;
                    break;
            }
        }

        return count;
    }

    private static double Compare(Slide slide, Slide back, RenderOptions rendering, CancellationToken cancellationToken)
    {
        var raster = new RasterOptions { Dpi = 96 };
        using RenderedImage expected = slide.RenderToImage(raster, rendering, cancellationToken);
        using RenderedImage actual = back.RenderToImage(raster, rendering, cancellationToken);
        RgbaImage first = TestPng.Read(expected.Encode().Span).Over(255);
        RgbaImage second = TestPng.Read(actual.Encode().Span).Over(255);

        // A page of PDF has its size in points with two decimals, so the last pixel can be missing.
        Assert.IsLessThanOrEqualTo(1, Math.Max(Math.Abs(first.Width - second.Width), Math.Abs(first.Height - second.Height)));
        (int width, int height) = (Math.Min(first.Width, second.Width), Math.Min(first.Height, second.Height));
        return Ssim.Compute(first.Crop(0, 0, width, height), second.Crop(0, 0, width, height));
    }

    private sealed record SlideResult(string Name, int Characters, int Found, int Pictures, int ImportedPictures, bool IsExact, double Ssim);
}
