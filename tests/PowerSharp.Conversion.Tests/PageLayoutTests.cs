// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Imaging;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

/// <summary>What the scene options say about the pages of an export: notes pages, handouts and hidden slides.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-003")]
public sealed class PageLayoutTests
{
    private static readonly string[] s_formats = ["pdf", "xps", "svg", "emf", "html", "html5", "markdown", "gif", "xaml", "frames"];

    public required TestContext TestContext { get; init; }

    public static IEnumerable<string> Formats => s_formats;

    [TestMethod]
    [DynamicData(nameof(Formats))]
    public void APageLayoutThatTheExportWouldIgnore_IsRefused(string format)
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 1);

        foreach (PageLayoutOptions layout in new PageLayoutOptions[] { new NotesPageLayout(), new HandoutPageLayout() })
        {
            ArgumentException refused = Assert.ThrowsExactly<ArgumentException>(() => Export(presentation, format, new RenderOptions { PageLayout = layout }));
            Assert.Contains("RenderOptions.PageLayout", refused.Message);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Formats))]
    public void HiddenSlidesOfTheSceneOptions_AreInEveryExport(string format)
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 3);
        presentation.Slides[1].Hidden = true;

        Assert.AreEqual(2, Export(presentation, format, new RenderOptions()));
        Assert.AreEqual(3, Export(presentation, format, new RenderOptions { IncludeHiddenSlides = true }));
    }

    [TestMethod]
    [Requirement("FR-LOW-025")]
    public void TheImagesOfAHandout_HaveTheNumbersOfItsPages()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 5);
        ConvertOptions options = Options(new HandoutPageLayout { Kind = HandoutKind.Two }) with { Slides = SlideSelection.Range(2, null) };

        (string[] names, ConversionResult result) = Convert(presentation, options with { NamePattern = "{name}-{number}-{id}.{ext}" });

        CollectionAssert.AreEqual(new[] { $"deck-1-{presentation.Slides[1].Id}.png", $"deck-2-{presentation.Slides[3].Id}.png" }, names);
        Assert.AreEqual(2, result.PageCount);
        Assert.AreEqual(2, Converter.Convert(presentation, new MemoryStream(), ExportFormat.Tiff, options with { Format = ExportFormat.Tiff, Tiff = new TiffExportOptions { Render = options.Rendering! } }).PageCount);
    }

    [TestMethod]
    [Requirement("FR-LOW-025")]
    public void NotesThatGoOnOnASecondPage_HaveAFileOfTheirOwn()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 2);
        presentation.Slides[0].EnsureNotes().Text = string.Concat(Enumerable.Repeat("There is a lot to say about this slide. ", 110));

        (string[] names, ConversionResult result) = Convert(presentation, Options(new NotesPageLayout()) with { NamePattern = "{name}-{number}.{ext}" });

        Assert.AreEqual("deck-1-2.png, deck-1.png, deck-2.png", string.Join(", ", names));
        Assert.AreEqual(3, result.PageCount);
    }

    private static ConvertOptions Options(PageLayoutOptions layout)
    {
        return new ConvertOptions { Format = ExportFormat.Png, Raster = new RasterOptions { Dpi = 24f }, Rendering = new RenderOptions { PageLayout = layout } };
    }

    private (string[] Names, ConversionResult Result) Convert(Presentation presentation, ConvertOptions options)
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        ConversionResult result = Converter.Convert(presentation, Path.Combine(folder, "deck.png"), options);
        return ([.. Directory.GetFiles(folder).Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal)], result);
    }

    // Returns the number of pages.
    private static int Export(Presentation presentation, string format, RenderOptions rendering)
    {
        var output = new MemoryExportOutput();
        using var file = new MemoryStream();
        return format switch
        {
            "pdf" => presentation.SaveAsPdf(file, new PdfExportOptions { Rendering = rendering }).Summary.PageCount,
            "xps" => presentation.SaveAsXps(file, new XpsExportOptions { Rendering = rendering }).Summary.PageCount,
            "svg" => presentation.SaveAsSvg(output, new SvgDeckOptions { Svg = new SvgExportOptions { Rendering = rendering } }).Files.Count,
            "emf" => presentation.SaveAsEmf(output, new EmfDeckOptions { Emf = new EmfExportOptions { Rendering = rendering } }).Files.Count,
            "html" => presentation.SaveAsHtml(file, new HtmlExportOptions { Rendering = rendering }).Summary.PageCount,
            "html5" => presentation.SaveAsHtml5(file, new Html5ExportOptions { Rendering = rendering }).Summary.PageCount,
            "markdown" => presentation.SaveAsMarkdown(output, new MarkdownExportOptions { Rendering = rendering }).Summary.PageCount,
            "gif" => presentation.SaveAsGif(file, new GifExportOptions { Rendering = rendering, FrameSize = new PixelSize(32, 18) }).Summary.PageCount,
            "xaml" => presentation.SaveAsXaml(output, new XamlExportOptions { Rendering = rendering }).Summary.PageCount,
            // One file lists the frames.
            _ => presentation.SaveAsFrames(output, new FrameGenerationOptions { Rendering = rendering, FramesPerSecond = 1, FrameSize = new PixelSize(32, 18) }).Files.Count - 1,
        };
    }
}
