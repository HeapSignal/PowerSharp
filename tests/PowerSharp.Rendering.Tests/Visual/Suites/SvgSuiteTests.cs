// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Images;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Visual.Suites;

/// <summary>
/// Renders the tests of the W3C SVG 1.1 test suite with the SVG interpreter and compares them with the reference pictures of the suite at a relaxed threshold (T36.17.04,
/// FR-TST-372). The suite is read from the cache of the external suites; without it the test is inconclusive. A small archive of the same structure is tested always.
/// </summary>
[TestClass]
[Requirement("FR-TST-372")]
public sealed class SvgSuiteTests
{
    /// <summary>The environment variable that names a folder for the drawn pictures, to look at them beside those of the suite.</summary>
    public const string PicturesVariable = "POWERSHARP_SVG_SUITE_PICTURES";

    private const string Suite = "w3c-svg-1.1-tests";

    /// <summary>Gets or sets the context, which receives the counts of a run.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Suite_RendersAsItsReferencePictures()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        var suites = ExternalSuites.Open(root);
        if (!suites.AreCached(Suite))
        {
            Assert.Inconclusive($"The suite {Suite} is not in the cache; fetch it with: {ExternalSuites.FetchCommand} -- --only {Suite}");
        }

        var expectations = SvgExpectations.Read(File.ReadAllBytes(Path.Combine(root, "tests", "PowerSharp.Rendering.Tests", "Visual", "Suites", "svg-expectations.json")));

        var report = SvgSuiteReport.Run(suites.Read(Suite)[0], expectations, Environment.GetEnvironmentVariable(PicturesVariable));

        TestContext.WriteLine($"{report.Cases} cases, {expectations.KnownFailures.Count} known failures, {report.Excluded} excluded.");
        Assert.IsGreaterThan(200, report.Cases, "The archive has too few tests with a reference picture.");
        Assert.IsEmpty(report.Problems, string.Join('\n', report.Problems));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Run_ComparesEveryTestOfAnArchive()
    {
        byte[] archive = Archive(
            ("suite/svg/shapes-rect-01.svg", Svg("<rect x='10' y='10' width='40' height='20' fill='#ff0000'/>")),
            ("suite/png/shapes-rect-01.png", Picture(10, 10, 40, 20)),
            ("suite/svg/shapes-rect-02.svg", Svg("<rect x='60' y='30' width='40' height='30' fill='#ff0000'/>")),
            ("suite/png/shapes-rect-02.png", Picture(10, 10, 40, 20)),
            ("suite/svg/broken-01.svg", Encoding.UTF8.GetBytes("<svg")),
            ("suite/png/broken-01.png", Picture(10, 10, 40, 20)),
            ("suite/svg/animate-01.svg", Svg(string.Empty)),
            ("suite/png/animate-01.png", Picture(10, 10, 40, 20)),
            ("suite/harness/svg/shapes-rect-01.svg", Svg(string.Empty)),
            ("suite/svg/no-picture-01.svg", Svg(string.Empty)));

        var plain = SvgSuiteReport.Run(archive, Expectations(string.Empty));
        var listed = SvgSuiteReport.Run(archive, Expectations("""{"name": "shapes-rect-02", "reason": "x"}, {"name": "broken-01", "reason": "x"}"""));
        var stale = SvgSuiteReport.Run(archive, Expectations("""
            {"name": "shapes-rect-01", "reason": "x"}, {"name": "shapes-rect-02", "reason": "x"}, {"name": "broken-01", "reason": "x"}, {"name": "gone-01", "reason": "x"}
            """));

        Assert.AreEqual((3, 1), (plain.Cases, plain.Excluded));
        Assert.HasCount(2, plain.Problems);
        StringAssert.StartsWith(plain.Problems[0], "broken-01: ", StringComparison.Ordinal);
        StringAssert.StartsWith(plain.Problems[1], "shapes-rect-02: SSIM ", StringComparison.Ordinal);
        Assert.IsEmpty(listed.Problems, string.Join('\n', listed.Problems));
        string[] problems = ["gone-01 is a known failure and no test of the archive", "shapes-rect-01 is a known failure and passes: remove it from the list"];
        CollectionAssert.AreEqual(problems, stale.Problems.ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Expectations_OfTheRepository_HaveAReasonForEveryEntry()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);

        var expectations = SvgExpectations.Read(File.ReadAllBytes(Path.Combine(root, "tests", "PowerSharp.Rendering.Tests", "Visual", "Suites", "svg-expectations.json")));

        Assert.IsGreaterThanOrEqualTo(0.9, expectations.MinSsim);
        Assert.IsTrue(expectations.Excluded.Values.Concat(expectations.KnownFailures.Values).All(static reason => reason.Length > 0));
        Assert.AreEqual("W3C-20150513", ExternalSuites.Open(root).Get(Suite).License);
    }

    private static SvgExpectations Expectations(string knownFailures)
    {
        return SvgExpectations.Read(Encoding.UTF8.GetBytes("""{"minSsim": 0.9, "excluded": [{"prefix": "animate-", "reason": "x"}], "knownFailures": [""" + knownFailures + "]}"));
    }

    private static byte[] Svg(string body)
    {
        return Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' width='120' height='90' viewBox='0 0 120 90'>{body}</svg>");
    }

    /// <summary>A white picture of 120 by 90 pixels with a red rectangle.</summary>
    private static byte[] Picture(int left, int top, int width, int height)
    {
        byte[] pixels = new byte[120 * 90 * 4];
        pixels.AsSpan().Fill(255);
        for (int y = top; y < top + height; y++)
        {
            for (int x = left; x < left + width; x++)
            {
                pixels.AsSpan(((y * 120) + x) * 4 + 1, 2).Clear();
            }
        }

        return TestPng.Write(new RgbaImage(120, 90, pixels));
    }

    private static byte[] Archive(params (string Name, byte[] Content)[] files)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            foreach ((string name, byte[] content) in files)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) });
            }
        }

        return output.ToArray();
    }
}

/// <summary>What the suite is expected to give: <c>svg-expectations.json</c>.</summary>
/// <param name="MinSsim">The lowest structural similarity of a test that passes.</param>
/// <param name="Excluded">The starts of the names of the tests that are not run, with the reason.</param>
/// <param name="KnownFailures">The tests that fail, with the reason.</param>
internal sealed record SvgExpectations(double MinSsim, IReadOnlyDictionary<string, string> Excluded, IReadOnlyDictionary<string, string> KnownFailures)
{
    public static SvgExpectations Read(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        return new SvgExpectations(root.GetProperty("minSsim").GetDouble(), Entries("excluded", "prefix"), Entries("knownFailures", "name"));

        Dictionary<string, string> Entries(string list, string key)
        {
            return root.GetProperty(list).EnumerateArray().ToDictionary(entry => entry.GetProperty(key).GetString()!, static entry => entry.GetProperty("reason").GetString()!, StringComparer.Ordinal);
        }
    }
}

/// <summary>What a run of the suite gave.</summary>
/// <param name="Cases">The number of tests that were rendered.</param>
/// <param name="Excluded">The number of tests that were not.</param>
/// <param name="Problems">The unexpected failures, and the listed failures that pass or do not exist, by name.</param>
internal sealed record SvgSuiteReport(int Cases, int Excluded, IReadOnlyList<string> Problems)
{
    /// <summary>Runs the tests of an archive (tar, gzip): every <c>svg/NAME.svg</c> that has a <c>png/NAME.png</c>. The folder <c>harness</c> has a page for each test with the same name, not the test.</summary>
    public static SvgSuiteReport Run(byte[] archive, SvgExpectations expectations, string? pictureFolder = null)
    {
        Dictionary<string, byte[]> others = new(StringComparer.Ordinal);
        Dictionary<string, byte[]> drawings = new(StringComparer.Ordinal);
        Dictionary<string, byte[]> pictures = new(StringComparer.Ordinal);
        using (var tar = new TarReader(new GZipStream(new MemoryStream(archive), CompressionMode.Decompress)))
        {
            while (tar.GetNextEntry() is { } entry)
            {
                string[] parts = entry.Name.Split('/');
                if (parts.Length < 2 || parts.Contains("harness") || entry.DataStream is null)
                {
                    continue;
                }

                using var content = new MemoryStream();
                entry.DataStream.CopyTo(content);
                int folder = Math.Max(0, Array.FindIndex(parts, static part => part is "svg" or "png" or "images" or "resources"));
                others[string.Join('/', parts[folder..])] = content.ToArray();
                Dictionary<string, byte[]>? files = (parts[^2], Path.GetExtension(entry.Name)) switch
                {
                    ("svg", ".svg") => drawings,
                    ("png", ".png") => pictures,
                    _ => null,
                };
                files?[Path.GetFileNameWithoutExtension(entry.Name)] = content.ToArray();
            }
        }

        var beside = new SvgSuiteFiles(others);
        int cases = 0;
        int excluded = 0;
        SortedDictionary<string, string> problems = new(StringComparer.Ordinal);
        HashSet<string> known = [.. expectations.KnownFailures.Keys];
        foreach (string name in drawings.Keys.Where(pictures.ContainsKey).Order(StringComparer.Ordinal))
        {
            if (expectations.Excluded.Keys.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                excluded++;
                continue;
            }

            cases++;
            string? failure = Compare(beside, name, drawings[name], pictures[name], expectations.MinSsim, string.IsNullOrEmpty(pictureFolder) ? null : Path.Combine(pictureFolder, name + ".png"));
            bool listed = known.Remove(name);
            if (listed && failure is null)
            {
                problems.Add(name, name + " is a known failure and passes: remove it from the list");
            }
            else if (!listed && failure is not null)
            {
                problems.Add(name, name + ": " + failure);
            }
        }

        foreach (string name in known)
        {
            problems.Add(name, name + " is a known failure and no test of the archive");
        }

        return new SvgSuiteReport(cases, excluded, [.. problems.Values]);
    }

    private static string? Compare(SvgSuiteFiles beside, string name, byte[] drawing, byte[] picture, double minSsim, string? output)
    {
        using var reference = RasterImage.Decode(picture);
        RgbaImage expected = OnPage(OnWhite(reference));
        try
        {
            using RasterImage drawn = SvgFallbackRenderer.Draw(beside.Prepare(name, expected.Width, expected.Height), expected.Width, expected.Height, beside.FontsOf(drawing), PowerSharp.Imaging.Codecs.ImageDecoderSet.Default, PowerSharp.Primitives.Limits.ResourceLimits.Server, default);
            RgbaImage actual = OnWhite(drawn);
            if (output is not null)
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllBytes(output, TestPng.Write(actual));
            }

            double ssim = ImageComparer.Compare(expected, actual).Ssim;
            return ssim >= minSsim ? null : string.Create(CultureInfo.InvariantCulture, $"SSIM {ssim:F3} is below {minSsim:F3}");
        }
        catch (PowerSharpException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// Leaves out what a reference picture has beyond the page of the suite, 480 by 360 pixels: three of the pictures were taken with one or two columns or rows too many, and a drawing at
    /// their size would be a stretched one.
    /// </summary>
    private static RgbaImage OnPage(RgbaImage image)
    {
        const int Width = 480;
        const int Height = 360;
        if ((image.Width == Width && image.Height == Height) || image.Width is < Width or > Width + 2 || image.Height is < Height or > Height + 2)
        {
            return image;
        }

        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            image.Pixels.AsSpan(y * image.Width * 4, Width * 4).CopyTo(pixels.AsSpan(y * Width * 4));
        }

        return new RgbaImage(Width, Height, pixels);
    }

    /// <summary>Puts a picture on white, as the pages of the suite show it.</summary>
    private static RgbaImage OnWhite(RasterImage image)
    {
        using RasterImage source = PowerSharp.Imaging.Processing.PixelConverter.Convert(image, PixelFormat.Rgba32);
        byte[] pixels = new byte[source.Width * source.Height * 4];
        for (int y = 0; y < source.Height; y++)
        {
            ReadOnlySpan<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < source.Width; x++)
            {
                int alpha = row[(4 * x) + 3];
                int to = ((y * source.Width) + x) * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    pixels[to + channel] = (byte)(((row[(4 * x) + channel] * alpha) + (255 * (255 - alpha)) + 127) / 255);
                }

                pixels[to + 3] = 255;
            }
        }

        return new RgbaImage(source.Width, source.Height, pixels);
    }
}
