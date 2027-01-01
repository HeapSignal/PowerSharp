// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>What a score of a fixture belongs to.</summary>
internal enum ScoreScope
{
    /// <summary>The whole page.</summary>
    Page,

    /// <summary>Every top-level shape that is not a label, with a margin for its shadow or its depth.</summary>
    Shape,
}

/// <summary>
/// A deck that a test makes, with committed pictures of its pages and, once somebody drew it with PowerPoint, the comparison with those. <c>corpus/visual/generated-decks.json</c> has an
/// entry for each deck; its <c>reference</c> is the tag of the archive of PowerPoint's pictures in the corpus, or null while there is none. With <c>POWERSHARP_VISUAL_OUT</c> set the deck is
/// written to that folder, for PowerPoint to open, and with it a picture of each compared page, that of PowerPoint above ours. With <c>POWERSHARP_VISUAL_REFERENCE</c> set the pictures of PowerPoint come from
/// that folder, <c>&lt;name&gt;/slide-&lt;n&gt;.png</c> or <c>slide&lt;n&gt;.png</c>, and not from the corpus: a look at new ones before they are recorded.
/// </summary>
/// <param name="Name">The name in the manifest and of the expected pictures.</param>
/// <param name="Folder">The folder of the test below <c>Visual</c>.</param>
/// <param name="Create">Makes the deck.</param>
/// <param name="MinimumSsim">The least similarity with PowerPoint that the requirement asks for.</param>
internal sealed record VisualFixture(string Name, string Folder, Func<Presentation> Create, double MinimumSsim)
{
    /// <summary>The names of shapes that only explain the others start with this.</summary>
    public const string Label = "label";

    private const string Manifest = "corpus/visual/generated-decks.json";

    /// <summary>Gets what the least similarity applies to.</summary>
    public ScoreScope Scope { get; init; } = ScoreScope.Page;

    /// <summary>Gets the kind of the pages: <c>slide</c>, <c>notes</c> or <c>handout</c>.</summary>
    public string PageKind { get; init; } = "slide";

    /// <summary>Gets how the pages are made, when their kind has more than one way.</summary>
    public PageLayoutOptions? Layout { get; init; }

    /// <summary>Gets the colors of the pages: <c>color</c>, <c>grayscale</c> or <c>black-white</c>.</summary>
    public string ColorMode { get; init; } = "color";

    /// <summary>Gets the width of the committed pictures.</summary>
    public int Width { get; init; } = 960;

    /// <summary>Gets how far around a shape its picture goes, in points.</summary>
    public double Margin { get; init; } = 12;

    /// <summary>Gets the standard deviation of the blur of both pictures before a comparison with PowerPoint, in pixels at 1280 pixels a slide.</summary>
    public double Blur { get; init; }

    /// <summary>Gets how much more or less ink a shape may have than in PowerPoint, as a share, or <see langword="null"/> when nothing asks for it.</summary>
    public double? InkTolerance { get; init; }

    /// <summary>Gets the least share of pixels that are as in PowerPoint, except for a rounding of 1 of 255, or <see langword="null"/> when nothing asks for it.</summary>
    public double? MinimumEqual { get; init; }

    /// <summary>Gets how near to the outline of an ellipse or a rectangle a pixel is that <see cref="MinimumEqual"/> does not count, in pixels, or 0 to count them all.</summary>
    public double UncountedOutline { get; init; }

    /// <summary>Gets a value that tells whether the pages have committed pictures. A large deck that is made for the comparison with PowerPoint alone has none.</summary>
    public bool HasExpectedPictures { get; init; } = true;

    /// <summary>Gets the options of the page that is compared with PowerPoint, where PowerPoint does what is a choice here.</summary>
    public RenderOptions Options { get; init; } = new() { Fonts = InstalledFonts.Options };

    /// <summary>
    /// Gets how many times as large the page is drawn that is compared with PowerPoint. It is reduced by the mean of the pixels, as the reference was that PowerPoint exported larger. Effects that count
    /// whole pixels, as the area of a soft edge does, are finer in such a reference than in a page of its size.
    /// </summary>
    public int Oversampling { get; init; } = 1;

    /// <summary>Gets how the names of the shapes start that are not compared with PowerPoint.</summary>
    public string? Ignored { get; init; }

    /// <summary>Loads the deck from the file that PowerPoint would open.</summary>
    public Presentation Load()
    {
        using Presentation deck = Create();
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx, deck.Fonts.EmbeddedFonts.Count > 0 ? new SaveOptions { Layout = RenderingLayoutServices.Default } : null);
        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, Name + ".pptx"), stream.ToArray());
        }

        return Presentation.Load(stream.ToArray());
    }

    /// <summary>Draws a page with the fonts of the test set.</summary>
    public RgbaImage Render(Presentation deck, int page)
    {
        return Render(deck, page, Width, new RenderOptions { Fonts = TestFonts.Options });
    }

    /// <summary>Compares a page with its committed picture.</summary>
    public void AssertExpected(int page)
    {
        using Presentation deck = Load();
        ExpectedPictures.AssertMatches(Folder, string.Create(CultureInfo.InvariantCulture, $"{Name}-{page}"), Render(deck, page));
    }

    /// <summary>
    /// Compares every page with PowerPoint's picture of it. PowerPoint drew with the fonts of its computer, so this uses the installed ones. Without the pictures or the fonts the test is inconclusive.
    /// </summary>
    public void AssertLooksAsInPowerPoint(TestContext context)
    {
        using Presentation deck = Load();
        List<Score> scores = [.. PowerPointPages(deck).SelectMany(pair => Compare(deck, pair.Page, pair.Expected, pair.Actual))];
        IReadOnlyList<string> faults = Faults(scores, out string report);
        context.WriteLine(report);
        Assert.IsEmpty(faults, report);

        // The other pages were compared. The test does not pass, because these were not.
        AssertFonts(deck, Entries().Single(entry => entry.Name == Name).Pages);
    }

    /// <summary>Gets PowerPoint's picture of each page and ours of the same size with the installed fonts, or ends the test inconclusive without the pictures or the fonts. A page whose fonts are not here is left out.</summary>
    public IReadOnlyList<(int Page, RgbaImage Expected, RgbaImage Actual)> PowerPointPages(Presentation deck)
    {
        Entry entry = Entries().Single(entry => entry.Name == Name);
        string? given = Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_REFERENCE") is { Length: > 0 } folder && Directory.Exists(Path.Combine(folder, Name)) ? Path.Combine(folder, Name) : null;
        string? reference = entry.Reference;
        if (reference is null && given is null)
        {
            Assert.Inconclusive(entry.Recorded is null
                ? $"{Name}: no reference. Nobody drew the deck with PowerPoint yet; {Manifest} says how."
                : $"{Name}: PowerPoint's pictures are in the corpus as feature:{entry.Recorded}-reference, and ours do not agree yet: {entry.Open}");
        }

        if (PageKind == "slide")
        {
            Assert.HasCount(entry.Pages, deck.Slides, $"{Manifest} has another number of pages.");
        }

        // Slide.Export replaces an embedded font by an installed one, so such pictures say nothing about these decks.
        if (given is not null && entry.Windows == "pdf" && !File.Exists(Path.Combine(given, "pages.pdf")))
        {
            Assert.Inconclusive($"{Name}: the pictures are not made from a PDF file (pages.pdf beside them), so PowerPoint drew other fonts in place of the embedded ones: {string.Join(", ", deck.Fonts.EmbeddedFonts.Select(static font => font.Typeface))}");
        }

        int[] drawable = [.. Enumerable.Range(1, entry.Pages).Where(page => MissingFonts(deck, page).Length == 0)];
        if (drawable.Length == 0)
        {
            AssertFonts(deck, entry.Pages);
        }

        List<(int Page, RgbaImage Expected, RgbaImage Actual)> pages = [];
        foreach (int page in drawable)
        {
            RgbaImage expected = ExpectedPictures.Decode(given is null ? PowerPointRenders.ReferencePng(entry.PageReferences?.GetValueOrDefault(page) ?? reference!, page) : ReadGiven(given, page));
            RgbaImage actual = Reduce(Render(deck, page, expected.Width * Oversampling, Options), Oversampling);
            if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } output)
            {
                File.WriteAllBytes(Path.Combine(output, string.Create(CultureInfo.InvariantCulture, $"{Name}-{page}.png")), TestPng.Write(Below(expected, actual)));
            }

            pages.Add((page, expected, actual));
        }

        return pages;
    }

    /// <summary>Ends the test inconclusive when the deck asks for a font that this computer does not have.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="pages">The number of its pages.</param>
    public void AssertFonts(Presentation deck, int pages)
    {
        string[] missing = [.. Enumerable.Range(1, pages).SelectMany(page => MissingFonts(deck, page)).Distinct(StringComparer.Ordinal)];
        if (missing.Length > 0)
        {
            Assert.Inconclusive($"{Name}: the reference has fonts that are not here: {string.Join(", ", missing)}");
        }
    }

    private string[] MissingFonts(Presentation deck, int page)
    {
        var renderer = new ManagedRasterVisualRenderer(_ => deck, Layout is { } layout ? Options with { PageLayout = layout } : Options);
        return [.. renderer.GetMissingFonts(new VisualPage(Name, PageKind, page), new VisualSettings(PowerPointRenders.Width, 96, "color"))];
    }

    /// <summary>Makes a picture smaller by a whole number; a pixel is the mean of those that it replaces.</summary>
    internal static RgbaImage Reduce(RgbaImage image, int factor)
    {
        if (factor == 1)
        {
            return image;
        }

        RgbaImage small = new(image.Width / factor, image.Height / factor);
        for (int i = 0; i < small.Pixels.Length; i++)
        {
            int first = ((i / 4 / small.Width * factor * image.Width) + (i / 4 % small.Width * factor)) * 4;
            int sum = factor * factor / 2;
            for (int j = 0; j < factor * factor; j++)
            {
                sum += image.Pixels[first + (((j / factor * image.Width) + (j % factor)) * 4) + (i % 4)];
            }

            small.Pixels[i] = (byte)(sum / (factor * factor));
        }

        return small;
    }

    private static RgbaImage Below(RgbaImage above, RgbaImage below)
    {
        RgbaImage both = new(above.Width, above.Height + below.Height);
        above.Pixels.CopyTo(both.Pixels, 0);
        below.Pixels.CopyTo(both.Pixels, above.Pixels.Length);
        return both;
    }

    // The number of the page is the end of the name, with or without zeros or a hyphen before it.
    internal static byte[] ReadGiven(string folder, int page)
    {
        return File.ReadAllBytes(Directory.GetFiles(folder, "slide*.png")
            .Single(path => int.Parse(Path.GetFileNameWithoutExtension(path)["slide".Length..].TrimStart('-'), NumberStyles.None, CultureInfo.InvariantCulture) == page));
    }

    /// <summary>Lists the faults of a page that is compared with another picture of it, the worst first.</summary>
    /// <param name="deck">The deck, for the places of its shapes.</param>
    /// <param name="page">The number of the page.</param>
    /// <param name="expected">The picture to compare with.</param>
    /// <param name="actual">The page.</param>
    /// <param name="report">The ten worst scores.</param>
    public IReadOnlyList<string> Faults(Presentation deck, int page, RgbaImage expected, RgbaImage actual, out string report)
    {
        return Faults(Compare(deck, page, expected, actual), out report);
    }

    /// <summary>Lists the scores that miss a limit, the worst first.</summary>
    internal IReadOnlyList<string> Faults(IReadOnlyList<Score> scores, out string report)
    {
        Score[] sorted = [.. scores.OrderBy(static score => score.Ssim)];
        report = $"{Name}, the worst:\n{string.Join('\n', sorted.Take(Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_REFERENCE") is null ? 10 : int.MaxValue))}";
        return [.. sorted.Where(score => score.Ssim < MinimumSsim || (InkTolerance is { } tolerance && Math.Abs(score.Ink - 1) > tolerance) || score.Equal < (MinimumEqual ?? 0)).Select(static score => score.ToString())];
    }

    /// <summary>Gets the similarity of a page, or of each of its shapes.</summary>
    internal IReadOnlyList<Score> Compare(Presentation deck, int page, RgbaImage expected, RgbaImage actual)
    {
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        double sigma = Blur * expected.Width / 1280;
        (RgbaImage smoothExpected, RgbaImage smoothActual) = Blur > 0 ? (GaussianBlur.Apply(expected, sigma), GaussianBlur.Apply(actual, sigma)) : (expected, actual);
        if (Scope == ScoreScope.Page)
        {
            return [new Score($"page {page}", PowerSharp.Testing.Imaging.Ssim.Compute(smoothExpected, smoothActual), Ink(actual) / Ink(expected), Equal(expected, actual))];
        }

        List<Score> scores = [];
        foreach (Shape shape in Shapes(deck, page).Where(shape => Ignored is null || !shape.Name.StartsWith(Ignored, StringComparison.Ordinal)))
        {
            (int x, int y, int width, int height) = Area(deck, shape, expected);
            scores.Add(new Score(
                $"page {page}, {shape.Name}",
                PowerSharp.Testing.Imaging.Ssim.Compute(smoothExpected.Crop(x, y, width, height), smoothActual.Crop(x, y, width, height)),
                Ink(actual.Crop(x, y, width, height)) / Ink(expected.Crop(x, y, width, height)),
                Equal(expected.Crop(x, y, width, height), actual.Crop(x, y, width, height), UncountedOutline > 0 ? OutlineOf(deck, shape, expected, x, y) : null)));
        }

        return scores;
    }

    // How dark a picture is; the paper is white.
    private static double Ink(RgbaImage image)
    {
        return PowerSharp.Testing.Imaging.Ssim.Luma(image).Sum(static luma => 255 - luma);
    }

    // The share of the pixels that are the same but for a rounding.
    private static double Equal(RgbaImage expected, RgbaImage actual, Func<int, int, bool>? isOutline = null)
    {
        int equal = 0;
        int counted = 0;
        for (int i = 0; i < expected.Pixels.Length; i += 4)
        {
            if (isOutline is not null && isOutline(i / 4 % expected.Width, i / 4 / expected.Width))
            {
                continue;
            }

            counted++;
            if (Math.Abs(expected.Pixels[i] - actual.Pixels[i]) <= 1 && Math.Abs(expected.Pixels[i + 1] - actual.Pixels[i + 1]) <= 1 && Math.Abs(expected.Pixels[i + 2] - actual.Pixels[i + 2]) <= 1)
            {
                equal++;
            }
        }

        return (double)equal / counted;
    }

    // Tells which pixels of the picture of a shape its outline is near to.
    private Func<int, int, bool> OutlineOf(Presentation deck, Shape shape, RgbaImage image, int left, int top)
    {
        double scale = image.Width / deck.DeckSize.Width.ToPoints();
        ShapePlacement frame = shape.GetEffectiveFrame().Value;
        double a = frame.Extent.Width.ToPoints() * scale / 2;
        double b = frame.Extent.Height.ToPoints() * scale / 2;
        double centerX = (frame.Offset.X.ToPoints() * scale) + a - left;
        double centerY = (frame.Offset.Y.ToPoints() * scale) + b - top;
        (double sin, double cos) = Math.SinCos(frame.Rotation.Radians);
        bool isEllipse = shape is VectorShape { Geometry: PresetGeometry { Preset: PresetShape.Ellipse } };
        return (column, row) =>
        {
            double dx = column + 0.5 - centerX;
            double dy = row + 0.5 - centerY;
            double x = Math.Abs((dx * cos) + (dy * sin));
            double y = Math.Abs((dy * cos) - (dx * sin));
            double distance = isEllipse ? (Math.Sqrt((x * x / (a * a)) + (y * y / (b * b))) - 1) * Math.Min(a, b) : Math.Max(x - a, y - b);
            return Math.Abs(distance) < UncountedOutline;
        };
    }

    /// <summary>The shapes of a slide that are not labels.</summary>
    public static IEnumerable<Shape> Shapes(Presentation deck, int page)
    {
        return deck.Slides[page - 1].Shapes.Shapes.Where(static shape => !shape.Name.StartsWith(Label, StringComparison.Ordinal));
    }

    /// <summary>The pixels of a shape with the margin, inside of the picture.</summary>
    public (int X, int Y, int Width, int Height) Area(Presentation deck, Shape shape, RgbaImage image)
    {
        double scale = image.Width / deck.DeckSize.Width.ToPoints();
        ShapePlacement frame = shape.GetEffectiveFrame().Value;
        int left = Math.Max(0, (int)((frame.Offset.X.ToPoints() - Margin) * scale));
        int top = Math.Max(0, (int)((frame.Offset.Y.ToPoints() - Margin) * scale));
        int right = Math.Min(image.Width, (int)Math.Ceiling(((frame.Offset.X + frame.Extent.Width).ToPoints() + Margin) * scale));
        int bottom = Math.Min(image.Height, (int)Math.Ceiling(((frame.Offset.Y + frame.Extent.Height).ToPoints() + Margin) * scale));
        return (left, top, right - left, bottom - top);
    }

    /// <summary>The decks of the manifest.</summary>
    public static IReadOnlyList<Entry> Entries()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Manifest)));
        return
        [
            .. json.RootElement.GetProperty("decks").EnumerateArray().Select(static deck => new Entry(
                deck.GetProperty("name").GetString()!, deck.GetProperty("test").GetString()!, deck.GetProperty("pages").GetInt32(), deck.GetProperty("minimumSsim").GetDouble(), deck.GetProperty("reference").GetString(),
                deck.TryGetProperty("recorded", out JsonElement recorded) ? recorded.GetString() : null, deck.TryGetProperty("open", out JsonElement open) ? open.GetString() : null,
                deck.TryGetProperty("windows", out JsonElement windows) ? windows.GetString()! : "slides",
                deck.TryGetProperty("pageReferences", out JsonElement single) ? single.EnumerateObject().ToDictionary(static page => int.Parse(page.Name, NumberStyles.None, CultureInfo.InvariantCulture), static page => page.Value.GetString()!) : null)),
        ];
    }

    private RgbaImage Render(Presentation deck, int page, int width, RenderOptions options)
    {
        var renderer = new ManagedRasterVisualRenderer(_ => deck, Layout is null ? options : options with { PageLayout = Layout });
        return renderer.Render(new VisualPage("powersharp-generated/" + Name, PageKind, page), new VisualSettings(width, 96, ColorMode));
    }

    internal sealed record Score(string Name, double Ssim, double Ink, double Equal)
    {
        public override string ToString()
        {
            return string.Create(CultureInfo.InvariantCulture, $"{Name}: SSIM {Ssim:0.0000}, ink {Ink:0.00}, equal {Equal:0.000}");
        }
    }

    /// <summary>A deck of the manifest.</summary>
    /// <param name="Name">The name of the fixture.</param>
    /// <param name="Test">The class that makes it.</param>
    /// <param name="Pages">The number of its pages.</param>
    /// <param name="MinimumSsim">The least similarity with PowerPoint.</param>
    /// <param name="Reference">The tag of PowerPoint's pictures without <c>feature:</c> and <c>-reference</c>, or <see langword="null"/>.</param>
    /// <param name="Recorded">The tag of pictures that are in the corpus while our pages do not agree with them, written as that of the reference, or <see langword="null"/>.</param>
    /// <param name="Open">What does not agree with the recorded pictures, or <see langword="null"/>.</param>
    /// <param name="Windows">How PowerPoint for Windows gives the pages: <c>slides</c>, <c>notes</c>, <c>pdf</c>, <c>handout</c>, <c>print</c> or <c>none</c>.</param>
    /// <param name="PageReferences">The references of single pages that are not in <paramref name="Reference"/>, by the number of the page, or <see langword="null"/>.</param>
    public sealed record Entry(string Name, string Test, int Pages, double MinimumSsim, string? Reference, string? Recorded = null, string? Open = null, string Windows = "slides", IReadOnlyDictionary<int, string>? PageReferences = null);
}
