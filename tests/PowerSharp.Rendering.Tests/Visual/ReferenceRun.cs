// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>Compares slides with PowerPoint's pictures of them, writes a report with a picture of the differences of each, and holds the median and the fifth percentile against their limits.</summary>
internal sealed class ReferenceRun : IDisposable
{
    // Below it a report that stays has both pictures, to look at them.
    private const double Poor = 0.90;

    private readonly TestTempDirectory? _temporary;

    /// <summary>Starts a run whose report goes to <c>POWERSHARP_VISUAL_OUT</c>, to the results of the test, or to a folder that ends with the run.</summary>
    public ReferenceRun(TestContext context, string name)
    {
        string? kept = Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } output ? output : context.TestRunResultsDirectory;
        Folder = Path.Combine(kept ?? (_temporary = new TestTempDirectory()).Path, name);
    }

    /// <summary>Starts a run whose report goes to a folder.</summary>
    public ReferenceRun(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }

    public List<SceneScore> Scores { get; } = [];

    /// <summary>Compares a slide, at the size of the other picture. Slides of different decks can be compared at the same time.</summary>
    /// <param name="id">The name of the deck.</param>
    /// <param name="number">The number of the slide in the report.</param>
    /// <param name="tags">The features that the report names.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="expected">The picture of PowerPoint.</param>
    /// <param name="options">The options, or <see langword="null"/> for the fonts of this computer, with which PowerPoint drew.</param>
    /// <returns>Our picture.</returns>
    public RgbaImage Compare(string id, int number, IReadOnlyList<string> tags, Slide slide, RgbaImage expected, RenderOptions? options = null)
    {
        RgbaImage actual = RenderAtSizeOf(expected, slide, options ?? new RenderOptions { Fonts = InstalledFonts.Options });
        string picture = string.Create(CultureInfo.InvariantCulture, $"{id.Replace('/', '-').Replace('#', '-')}-{number}.png");
        _ = Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, picture), TestPng.Write(Heatmap.Draw(expected, actual)));
        double ssim = Ssim.Compute(expected, actual);
        lock (Scores)
        {
            Scores.Add(new SceneScore(string.Create(CultureInfo.InvariantCulture, $"{id}#{number}"), ssim, tags, picture));
        }

        if (_temporary is null && ssim < Poor)
        {
            File.WriteAllBytes(Path.Combine(Folder, Path.ChangeExtension(picture, ".expected.png")), TestPng.Write(expected));
            File.WriteAllBytes(Path.Combine(Folder, Path.ChangeExtension(picture, ".actual.png")), TestPng.Write(actual));
        }

        return actual;
    }

    /// <summary>Writes the report and fails when a limit is missed.</summary>
    public void Finish(SceneThresholds thresholds, TestContext? context = null)
    {
        _ = Directory.CreateDirectory(Folder);
        string report = thresholds.Report(Scores);
        File.WriteAllText(Path.Combine(Folder, "ssim.md"), report);
        File.WriteAllText(Path.Combine(Folder, "ssim.json"), JsonSerializer.Serialize(Scores, JsonSerializerOptions.Web));
        context?.WriteLine(report);
        Assert.IsEmpty(thresholds.Judge(Scores), report);
    }

    public static RgbaImage Render(Slide slide, RenderOptions options, int width = PowerPointRenders.Width, int height = PowerPointRenders.Height)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = width, Height = height, Backend = RasterBackendKind.Managed }, options);
        return ManagedRasterVisualRenderer.Copy(image.Pixels);
    }

    // The applications stretch a page to the whole pixels of a picture, such as 959.4 to 960. We do the same for less than a pixel; a page of another shape keeps its size, and the comparison fails.
    private static RgbaImage RenderAtSizeOf(RgbaImage expected, Slide slide, RenderOptions options)
    {
        RgbaImage actual = Render(slide, options, expected.Width, expected.Height);
        if ((actual.Width == expected.Width && actual.Height == expected.Height) || Math.Abs(actual.Width - expected.Width) > 1 || Math.Abs(actual.Height - expected.Height) > 1)
        {
            return actual;
        }

        using RenderedImage image = slide.RenderToImage(
            new RasterOptions { Width = expected.Width, Height = expected.Height, PreserveAspectRatio = false, Backend = RasterBackendKind.Managed }, options);
        return ManagedRasterVisualRenderer.Copy(image.Pixels);
    }

    public void Dispose()
    {
        _temporary?.Dispose();
    }
}
