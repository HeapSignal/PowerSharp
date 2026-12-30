// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Text.Fonts;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Imaging;

/// <summary>
/// EMF, WMF and EMF+ files beside the pictures that Windows draws of them at 150 dots an inch (T14.26.02). <c>tests/fixtures/imaging/metafiles/manifest.json</c> lists the files: those of
/// <see cref="MetafileFixtures"/> and previews in decks of the corpus that Office made. With <c>POWERSHARP_VISUAL_OUT</c> set they are written to the folder <c>metafiles</c> there, with a list for
/// <c>eng/windows/office/Draw-Metafiles.ps1</c>, which draws them. The pictures come from <c>POWERSHARP_VISUAL_REFERENCE</c> or from the archive of the corpus with the tag
/// <c>feature:metafiles-reference</c>; both may have more files, which PowerPoint saved.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-IMG-010")]
[Requirement("TR-IMG-011")]
public sealed class MetafileVisualTests
{
    private const string Reference = "metafiles";
    private const string Folder = "tests/fixtures/imaging/metafiles/";
    private const double LeastSsim = 0.98;
    private const double DotsPerPoint = 150 / 72.0;
    private const int Scale = 4;
    private const int SmallestSide = 96;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static readonly Lazy<Manifest> s_manifest = new(static () => JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(RepositoryFiles.Path(Folder + "manifest.json")), s_json)!);

    private static readonly Lazy<FontProvider> s_installed = new(static () => FontProvider.Create());

    public static IEnumerable<string> Names => s_manifest.Value.Files.Select(static file => file.Name);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void AFile_DrawsItsDisplayList(string name)
    {
        FileEntry file = s_manifest.Value.Files.Single(file => file.Name == name);
        var sink = new RecordingDiagnosticsSink();
        using var blobs = new BlobStore();

        VectorImage image = Interpret(Read(file), blobs, true, sink);

        Assert.AreEqual(file.Reports ?? string.Empty, string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Distinct()));
        Snapshot.Match(DisplayListTextWriter.ToText(image.Content), name, ".psdl");
    }

    [TestMethod]
    public void TheManifest_ListsEveryFile_AndWritesTheListForWindows()
    {
        CollectionAssert.AreEqual(MetafileFixtures.Files.Keys.ToArray(), s_manifest.Value.Files.Where(static file => file.Deck is null).Select(static file => file.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.IsTrue(s_manifest.Value.Files.All(static file => file.License.Length > 0 && file.Purpose.Length > 0));
        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is not { Length: > 0 } output)
        {
            return;
        }

        string folder = Directory.CreateDirectory(Path.Combine(output, Reference)).FullName;
        List<object> list = [];
        foreach (FileEntry file in s_manifest.Value.Files.Where(static file => file.Deck is null || CorpusApi.Default.Get(file.Deck).IsCached))
        {
            byte[] data = Read(file);
            using var blobs = new BlobStore();
            SizeF points = Interpret(data, blobs, true, null).Size;

            // A picture of a few pixels shows nothing but the antialiasing of the letters, so it is drawn larger.
            double dots = DotsPerPoint * Math.Max(1, Math.Ceiling(SmallestSide / (Math.Min(points.Width, points.Height) * DotsPerPoint)));
            File.WriteAllBytes(Path.Combine(folder, file.Name), data);
            list.Add(new { file.Name, Width = (int)Math.Round(points.Width * dots), Height = (int)Math.Round(points.Height * dots), file.PlayAs, Scale = file.Scale ?? Scale });
        }

        File.WriteAllText(Path.Combine(folder, "list.json"), JsonSerializer.Serialize(list, s_json));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Files_LookAsInPowerPoint()
    {
        using var pictures = ReferencePictures.Open(Reference, "metafiles");
        List<string> faults = [];
        int compared = 0;
        foreach (string picture in pictures.Names.Where(static name => name.EndsWith(".png", StringComparison.Ordinal)))
        {
            string name = picture[..^".png".Length];
            FileEntry? file = s_manifest.Value.Files.FirstOrDefault(file => file.Name == name);
            if (file is null && !pictures.Names.Contains(name))
            {
                continue;
            }

            using var blobs = new BlobStore();
            RgbaImage expected = ExpectedPictures.Decode(pictures.Read(picture)!);
            RgbaImage actual = DrawAsWindows(file is null ? pictures.Read(name)! : Read(file), blobs, new PixelSize(expected.Width, expected.Height), file?.Scale ?? Scale);
            double ssim = Ssim.Compute(Enlarge(expected), Enlarge(actual));
            string line = string.Create(CultureInfo.InvariantCulture, $"{name}: SSIM {ssim:0.0000}");
            TestContext.WriteLine(line);
            compared++;
            if (ssim < LeastSsim != file?.Differs is { Length: > 0 })
            {
                faults.Add(line);
            }

            if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } output)
            {
                File.WriteAllBytes(Path.Combine(output, name + ".png"), TestPng.Write(actual.Over(255)));
            }
        }

        Assert.IsGreaterThanOrEqualTo(MetafileFixtures.Files.Count, compared, "Files of the manifest have no picture.");
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // Draw-Metafiles.ps1 draws four times as large, or as the manifest says, and reduces, and GDI counts hatches, dashes and hairlines in the pixels that it draws. So does this.
    private static RgbaImage DrawAsWindows(byte[] data, BlobStore blobs, PixelSize size, int scale)
    {
        SizeF points = Interpret(data, blobs, false, null).Size;
        VectorImage image = Interpret(data, blobs, false, null, new SizeF(points.Width / (size.Width * scale), points.Height / (size.Height * scale)));
        RgbaImage large = Draw(image, blobs, new PixelSize(size.Width * scale, size.Height * scale)).Over(255);
        byte[] pixels = new byte[size.Width * size.Height * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i / 4 % size.Width * scale;
            int y = i / 4 / size.Width * scale;
            int sum = scale * scale / 2;
            for (int j = 0; j < scale * scale; j++)
            {
                sum += large.Pixels[((((y + (j / scale)) * large.Width) + x + (j % scale)) * 4) + (i % 4)];
            }

            pixels[i] = (byte)(sum / (scale * scale));
        }

        return new RgbaImage(size.Width, size.Height, pixels);
    }

    // SSIM has a window of 11 pixels. A picture that is not twice as large in a direction is compared with each pixel repeated: every pixel counts, none is added.
    private static RgbaImage Enlarge(RgbaImage image)
    {
        int factor = (int)Math.Ceiling(2.0 * Ssim.WindowSize / Math.Min(image.Width, image.Height));
        if (factor <= 1)
        {
            return image;
        }

        int width = image.Width * factor;
        byte[] pixels = new byte[width * image.Height * factor * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = image.Pixels[(((i / 4 / width / factor * image.Width) + (i / 4 % width / factor)) * 4) + (i % 4)];
        }

        return new RgbaImage(width, image.Height * factor, pixels);
    }

    // The fonts of the test set for what must be the same everywhere, those of the computer beside a picture of Windows.
    private static VectorImage Interpret(byte[] data, BlobStore blobs, bool testFonts, RecordingDiagnosticsSink? sink, SizeF? pixel = null)
    {
        return MetafileInterpreter.Interpret(data, new MetafileOptions
        {
            Blobs = blobs,
            Diagnostics = sink,
            Fonts = testFonts ? TestFonts.Provider : s_installed.Value,
            PixelSize = pixel ?? new SizeF((float)(1 / DotsPerPoint), (float)(1 / DotsPerPoint)),
        });
    }

    private static RgbaImage Draw(VectorImage image, BlobStore blobs, PixelSize size)
    {
        var backend = new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs));
        using RasterImage raster = backend.Rasterize(image.Content, size, CancellationToken.None);
        using RasterImage? straight = raster.PixelFormat == PixelFormat.Rgba32 ? null : PixelConverter.Convert(raster, PixelFormat.Rgba32);
        return ManagedRasterVisualRenderer.Copy(straight ?? raster);
    }

    private static byte[] Read(FileEntry file)
    {
        if (file.Deck is null)
        {
            return MetafileFixtures.Files[file.Name]();
        }

        CorpusFile deck = CorpusApi.Default.Get(file.Deck);
        if (!deck.IsCached)
        {
            Assert.Inconclusive($"{file.Deck} is not in the corpus cache.");
        }

        using var zip = new ZipArchive(new MemoryStream(deck.ReadAllBytes()), ZipArchiveMode.Read);
        using Stream content = zip.GetEntry(file.Part!)!.Open();
        using var bytes = new MemoryStream();
        content.CopyTo(bytes);
        return bytes.ToArray();
    }

    private sealed record Manifest(IReadOnlyList<FileEntry> Files);

    /// <summary>A file of the manifest.</summary>
    /// <param name="Name">The name with its extension.</param>
    /// <param name="Purpose">What it shows.</param>
    /// <param name="License">The license.</param>
    /// <param name="Deck">The deck of the corpus that holds it, or <see langword="null"/> when <see cref="MetafileFixtures"/> makes it.</param>
    /// <param name="Part">The part of the deck.</param>
    /// <param name="PlayAs">What Windows plays: <c>emf</c> for the plain records, <c>gdi+</c> for an EMF that PowerPoint draws by the rules of GDI+, <see langword="null"/> for the records that count.</param>
    /// <param name="Reports">The codes that the interpreter reports.</param>
    /// <param name="Differs">Why the picture of Windows is not what PowerPoint draws. Such a file scores below the limit; the note goes when it no longer does.</param>
    /// <param name="Scale">How many times as large the file is drawn before it is reduced, or <see langword="null"/> for four times.</param>
    private sealed record FileEntry(string Name, string Purpose, string License, string? Deck = null, string? Part = null, string? PlayAs = null, string? Reports = null, string? Differs = null, int? Scale = null);
}
