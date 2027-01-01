// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion.Tests.Export;
using PowerSharp.Conversion.Tests.Queries;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

/// <summary>
/// What a picture or a medium that unpacks to very much does to an export: a small one is harmless and is drawn, one over a limit is left out with a warning, and no limit for
/// all parts together is given up (FR-DIA-165, FR-PKG-522).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PartLimitTests
{
    private const string LimitCode = "PS0511";
    private const string NotDrawnCode = "PS1406";

    private static readonly ExportFormat[] s_formats =
    [
        ExportFormat.Png, ExportFormat.Pdf, ExportFormat.Xps, ExportFormat.Svg, ExportFormat.Emf, ExportFormat.Gif, ExportFormat.Html, ExportFormat.Html5, ExportFormat.Markdown, ExportFormat.Text,
    ];

    public static IEnumerable<object[]> Formats => s_formats.Select(static format => new object[] { format });

    [TestMethod]
    [Requirement("FR-DIA-165")]
    [DynamicData(nameof(Formats))]
    public void ASmallPart_OfAHighRatio_IsNoBomb(ExportFormat format)
    {
        // 1 MB of one color, several hundred times its compressed size: the ratio counts after the first 1 MiB.
        List<Diagnostic> found = Convert(Pack(WithEveryUse(Bitmap(500, 500))), format, ResourceLimits.Untrusted, out byte[] output);

        Assert.IsNotEmpty(output);
        Assert.IsEmpty(found.Where(static item => item.Code.ToString() is LimitCode or NotDrawnCode), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    [DynamicData(nameof(Formats))]
    public void APictureOverTheRatio_IsLeftOut_AndUnpackedOnce(ExportFormat format)
    {
        // 2.5 MB of one color, as the poster of a deck that PowerPoint wrote.
        List<Diagnostic> found = Convert(Pack(WithEveryUse(Bitmap(1000, 640))), format, ResourceLimits.Untrusted, out byte[] output);

        Assert.IsNotEmpty(output);
        int refused = found.Count(static item => item.Code.ToString() == LimitCode);
        if (format == ExportFormat.Text)
        {
            Assert.AreEqual(0, refused, string.Join('\n', found));
            return;
        }

        Assert.AreEqual(1, refused, string.Join('\n', found));
        Assert.IsTrue(found.Any(static item => item.Code.ToString() == NotDrawnCode && item.Severity == DiagnosticSeverity.Warning), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void TwoPicturesOverTheRatio_OfOneSize_DoNotEndTheLoad()
    {
        // The load reads images of one size, to see whether they are the same.
        byte[] other = Bitmap(1000, 640);
        other[^1] = 1;
        using Presentation deck = Deck(Bitmap(1000, 640), other);

        List<Diagnostic> found = Convert(Pack(deck), ExportFormat.Svg, ResourceLimits.Untrusted, out _);

        Assert.AreEqual(2, found.Count(static item => item.Code.ToString() == LimitCode), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void ManySmallParts_StopAtTheLimitForAll()
    {
        // Each of eight pictures is below the limits for one part; together they are 8 MB, of which 4 may be unpacked.
        byte[][] pictures = [.. Enumerable.Range(1, 8).Select(static i => Bitmap(500, 500 + i))];
        using Presentation deck = Deck(pictures);
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxTotalUncompressedBytes = 4_000_000, MaxEntryUncompressedBytes = 4_000_000, MaxXmlPartBytes = 4_000_000 };

        List<Diagnostic> found = Convert(Pack(deck), ExportFormat.Svg, limits, out _);

        Assert.IsGreaterThanOrEqualTo(5, found.Count(static item => item.Code.ToString() == NotDrawnCode), string.Join('\n', found));
        Assert.IsTrue(found.Any(static item => item.Code.ToString() == LimitCode && item.Message.Contains(nameof(ResourceLimits.MaxTotalUncompressedBytes), StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void ASlideOverTheRatio_StillEndsTheLoad()
    {
        byte[] file = Pack(Deck(Bitmap(4, 4)), static (name, content) => name == "ppt/slides/slide1.xml" ? [.. content, .. Enumerable.Repeat((byte)' ', 2 << 20)] : content);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Presentation.Load(file, new LoadOptions { Limits = ResourceLimits.Untrusted }));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, thrown.LimitId);
    }

    [TestMethod]
    [Requirement("FR-IMG-500")]
    public void ACompressedSvgOverTheRatio_IsLeftOut()
    {
        using Presentation deck = Deck(Svgz(2 << 20, "red"));

        List<Diagnostic> found = Convert(Pack(deck), ExportFormat.Png, ResourceLimits.Untrusted, out _);

        Assert.IsTrue(found.Any(static item => item.Code.ToString() == LimitCode && item.Message.Contains(nameof(ResourceLimits.MaxCompressionRatio), StringComparison.Ordinal)), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-IMG-500")]
    public void ManyCompressedSvgs_ShareTheLimitForAll()
    {
        // Six archives in the archive, of 1 MB each: after 2.7 MB the others are left out.
        using Presentation deck = Deck([.. Enumerable.Range(1, 6).Select(static i => Svgz(1_000_000, "#00000" + i))]);
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxTotalUncompressedBytes = 2_700_000, MaxEntryUncompressedBytes = 2_700_000, MaxXmlPartBytes = 2_700_000 };

        List<Diagnostic> found = Convert(Pack(deck), ExportFormat.Svg, limits, out _);

        Assert.AreEqual(4, found.Count(static item => item.Code.ToString() == LimitCode), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-WEB-095")]
    public void AVideoOverTheRatio_LeavesItsPoster()
    {
        using Presentation deck = Deck();
        byte[] film = new byte[2 << 20];
        "\0\0\0\u0018ftypmp42"u8.CopyTo(film);
        _ = deck.Slides[0].Shapes.Shapes.AddVideo(film, Box(1), "video/mp4", deck.Images.Add(Bitmap(8, 8)).Reference);

        List<Diagnostic> found = Convert(Pack(deck), ExportFormat.Html5, ResourceLimits.Untrusted, out byte[] output);

        Assert.DoesNotContain("<video", Encoding.UTF8.GetString(output));
        Assert.IsTrue(found.Any(static item => item.Code.ToString() == "PS1501"), string.Join('\n', found));
    }

    [TestMethod]
    [Requirement("FR-PDF-400")]
    public async Task TheHint_FitsTheLimit()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        foreach ((LimitId limit, string advice, bool saysFewer) in new[]
        {
            (LimitIds.MaxCompressionRatio, "trusted", false), (LimitIds.MaxXmlDepth, "trusted", false), (LimitIds.MaxRenderPixels, "resolution", false),
            (LimitIds.MaxExportBytes, "fewer slides", true), (LimitIds.MaxSvgElements, "Leave that slide out", false),
        })
        {
            var host = new ExportHost();
            ExportHostServices services = host.Services with { Outputs = new RefusingOutputs(limit) };
            JsonElement error = ExportHost.Error(
                await ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a.pdf"}}""", services, TestContext.CancellationToken), "PSA2709", "");
            string hint = error.GetProperty("hint").GetString()!;
            Assert.Contains(advice, hint);
            Assert.AreEqual(saysFewer, hint.StartsWith("Export fewer slides", StringComparison.Ordinal), hint);
        }
    }

    public required TestContext TestContext { get; init; }

    private static List<Diagnostic> Convert(byte[] file, ExportFormat format, ResourceLimits limits, out byte[] output)
    {
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Load(file, new LoadOptions { Limits = limits, Diagnostics = DiagnosticsOptions.Default with { Sink = sink } });
        var files = new MemoryExportOutput();
        string extension = ExportFormats.GetDefaultExtension(format);
        var target = new DispatchTarget(files, "deck" + extension, sink) { NameOf = (_, position) => $"slide{position}{extension}" };
        _ = FormatDispatch.Write(presentation, format, [1], target, new ConvertOptions { Diagnostics = sink }, CancellationToken.None);
        output = files.Files.First().Value.ToArray();
        return [.. sink.Diagnostics];
    }

    internal static Presentation Deck(params byte[][] pictures)
    {
        Presentation presentation = FormatDispatchTests.Deck(1);
        for (int i = 0; i < pictures.Length; i++)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddPicture(presentation.Images.Add(pictures[i]).Reference, Box(i));
        }

        return presentation;
    }

    // One picture as a picture, a fill, a bullet, a poster, the background, and the look of a control, which is not drawn with the shapes.
    internal static Presentation WithEveryUse(byte[] picture)
    {
        Presentation presentation = Deck(picture);
        Slide slide = presentation.Slides[0];
        ImageReference image = presentation.Images[0].Reference;
        PictureFill Fill()
        {
            return new(new Blip(image), mode: new StretchMode(null));
        }

        slide.Background.Properties = new BackgroundProperties(Fill());
        slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(1)).Format.Fill = Fill();
        QueryDeck.Text(slide, "a point", 0, 0).TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.Picture(image);
        _ = slide.Shapes.Shapes.AddVideo("\0\0\0\u0018ftypmp42\0\0\0\0"u8.ToArray(), Box(2), "video/mp4", image);
        slide.Controls.AddWindowsMediaPlayer(Box(3), new Uri("https://example.invalid/a.mp4")).Fallback = Fill();
        return presentation;
    }

    internal static Rect2D Box(int index)
    {
        return new Rect2D(Length.FromCentimeters(1 + (3 * (index % 6))), Length.FromCentimeters(4 + (3 * (index / 6))), Length.FromCentimeters(2), Length.FromCentimeters(2));
    }

    internal static byte[] Bitmap(int width, int height)
    {
        byte[] file = new byte[54 + (width * height * 4)];
        "BM"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(28), 32);
        return file;
    }

    internal static byte[] Svgz(int length, string color)
    {
        string text = $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\" fill=\"{color}\"/>";
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text + new string(' ', length - text.Length - 6) + "</svg>"));
        }

        return output.ToArray();
    }

    // Saves a deck and compresses every part, so that the ratio is that of the content.
    internal static byte[] Pack(Presentation deck, Func<string, byte[], byte[]>? change = null)
    {
        using var saved = new MemoryStream();
        using (deck)
        {
            deck.Save(saved, DocumentFormat.Pptx);
        }

        saved.Position = 0;
        using var output = new MemoryStream();
        using (var source = new ZipArchive(saved, ZipArchiveMode.Read))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var content = new MemoryStream();
                using (Stream stream = entry.Open())
                {
                    stream.CopyTo(content);
                }

                byte[] bytes = content.ToArray();
                using Stream written = target.CreateEntry(entry.FullName, CompressionLevel.SmallestSize).Open();
                written.Write(change is null ? bytes : change(entry.FullName, bytes));
            }
        }

        return output.ToArray();
    }

    private sealed class RefusingOutputs(LimitId limit) : IExportOutputResolver
    {
        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return new(new Target(limit));
        }

        private sealed class Target(LimitId limit) : ExportOutputTarget
        {
            public override Uri? Link => null;

            public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
            {
                throw new ResourceLimitExceededException(limit, 1, 2);
            }

            public override ValueTask CommitAsync(CancellationToken ct)
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
