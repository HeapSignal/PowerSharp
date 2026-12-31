// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Conformance;

/// <summary>
/// The public suites of raster files that are in <c>tests/external-suites.json</c> and have no test of their own (T14.26.01): the BMP Suite with the
/// reference pictures of its author, the data files of ITU-T T.83 for JPEG, and the files of the web platform tests of the W3C for PNG 3rd edition and for the
/// orientation of Exif, the files of libtiff for the depths of TIFF, and the test suite of pygif. Without the cache the tests are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PublicSuiteTests
{
    private const string BmpSuite = "bmpsuite-2.8";
    private const string GifSuite = "pygif-test-suite";
    private const string JpegSuite = "itu-t-t.83-jpeg";
    private const string TiffSuite = "libtiff-pics-3.8.0";
    private const string WebSuite = "web-platform-tests-images";

    /// <summary>
    /// The known failures are files that the author calls questionable: the OS/2 compressions with Huffman codes and 24-bit runs, the bit fields with alpha of Windows CE, 64 bits per pixel, a bitmap
    /// array, and a profile that exchanges red and green, which gives the picture back with a rounding of its own.
    /// </summary>
    [TestMethod]
    [Requirement("TR-IMG-006")]
    public void BmpSuite_GivesAReferencePictureOfEveryFile()
    {
        ExternalSuites suites = Open(BmpSuite);
        Dictionary<string, byte[]> files = Read(suites, BmpSuite);
        string page = Encoding.UTF8.GetString(files["html/bmpsuite.html"]);
        var passed = new List<string>();
        var failed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string row in page.Split("<tr").Where(static row => BmpName().IsMatch(row)))
        {
            string name = BmpName().Match(row).Groups[1].Value;
            string[] references = [.. PngName().Matches(row).Select(static match => match.Groups[1].Value)];
            if (references.Length == 0 || name.StartsWith("b/", StringComparison.Ordinal))
            {
                continue;
            }

            if (Compare(files[name], [.. references.Select(reference => files["html/" + reference])]) is { } fault)
            {
                failed.Add(name, fault);
            }
            else
            {
                passed.Add(name);
            }
        }

        ExternalSuite suite = suites.Get(BmpSuite);
        CollectionAssert.AreEquivalent(suite.KnownFailures.ToArray(), failed.Keys, string.Join(Environment.NewLine, failed.Select(static f => f.Key + ": " + f.Value)));
        Assert.HasCount(suite.ExpectedPass.Single().Cases, passed);
    }

    [TestMethod]
    [Requirement("TR-IMG-006")]
    public void BmpSuite_BadFiles_AreDecodedOrRefused()
    {
        foreach ((string name, byte[] data) in Read(Open(BmpSuite), BmpSuite).Where(static file => file.Key.StartsWith("b/", StringComparison.Ordinal)))
        {
            try
            {
                using var image = RasterImage.Decode(data, new DecodeOptions { Limits = new ImageLimits(MaxPixels: 10_000_000) });
                Assert.IsGreaterThan(0, image.Width, name);
            }
            catch (ImageDecodeException)
            {
                // The file has no picture that can be read.
            }
        }
    }

    /// <summary>
    /// Every GIF file of the suite against the frames, the delays and the number of plays that its description states. The suite puts images without a delay into the frame that follows them;
    /// here each of them is a frame of its own, as in PowerPoint and in browsers, so the frames of the suite are those of ours that have a delay, or the last one. A file for which the suite
    /// states no frame has to be read or refused, and nothing else. The known failures are three files without the data of an image, which are refused where the suite wants an empty picture,
    /// and codes that begin with 12 bits: the smallest code size of 11 names more colours than a palette of GIF has, and FR-IMG-291 ends at 8.
    /// </summary>
    [TestMethod]
    [Requirement("TR-IMG-005")]
    public void GifSuite_HasTheStatedFrames()
    {
        ExternalSuites suites = Open(GifSuite);
        Dictionary<string, byte[]> files = Read(suites, GifSuite);
        var faults = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] tests = Encoding.UTF8.GetString(files["TESTS"]).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int withFrames = 0;
        foreach (string test in tests)
        {
            Dictionary<string, string> description = Describe(Encoding.UTF8.GetString(files[test + ".conf"]));
            withFrames += description["config.frames"].Length > 0 ? 1 : 0;
            if (CompareGif(files, description) is { } fault)
            {
                faults.Add(test + ".gif", fault);
            }
        }

        ExternalSuite suite = suites.Get(GifSuite);
        CollectionAssert.AreEquivalent(suite.KnownFailures.ToArray(), faults.Keys, string.Join(Environment.NewLine, faults.Select(static f => f.Key + ": " + f.Value)));
        Assert.AreEqual(suite.ExpectedPass.Single().Cases, withFrames - faults.Count);
    }

    /// <summary>The streams of T.83 hold one picture through every process: other entropy coders, scans and orders have to give the same pixels.</summary>
    /// <param name="streams">The streams.</param>
    [TestMethod]
    [Requirement("TR-IMG-003")]
    [DataRow("A1")]
    [DataRow("C1 C2 D1 D2 G1 H1 K1 L1")]
    [DataRow("E1 E2 F1 F2 J1 N1")]
    public void T83Streams_OfOnePicture_GiveTheSamePixels(string streams)
    {
        Dictionary<string, byte[]> files = Read(Open(JpegSuite), JpegSuite);
        byte[]? first = null;
        foreach (string stream in streams.Split(' '))
        {
            byte[] data = files.First(file => file.Key.EndsWith("/" + stream + ".JPG", StringComparison.Ordinal)).Value;
            var sink = new CollectingDiagnosticsSink();
            using var image = RasterImage.Decode(data, new DecodeOptions { Diagnostics = sink });
            Assert.AreEqual((255, 257), (image.Width, image.Height), stream);
            Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.ToString() is "PS1402" or "PS1403"), stream);
            byte[] pixels = [.. Enumerable.Range(0, image.Height).SelectMany(y => image.GetRowSpan(y).ToArray())];
            first ??= pixels;
            Assert.AreEqual(0, first.Zip(pixels).Count(static pair => pair.First != pair.Second), stream);
        }
    }

    /// <summary>
    /// One picture in every depth from 2 to 32 bits. The files of 8 bits are the reference: a lower depth was cut off and not rounded, so it is off by one of its steps at most; a palette of few
    /// colours is compared on average. The known failures are the depths that the decoder does not read: gray and RGB with other than 1, 2, 4 (gray only), 8 and 16 bits, and a palette of 16 bits.
    /// </summary>
    [TestMethod]
    [Requirement("TR-IMG-007")]
    public void LibtiffDepths_ShowThePictureOfTheirKind()
    {
        ExternalSuites suites = Open(TiffSuite);
        Dictionary<string, byte[]> files = [];
        using (var gzip = new GZipStream(new MemoryStream(suites.Read(TiffSuite)[0]), CompressionMode.Decompress))
        using (var archive = new TarReader(gzip))
        {
            while (archive.GetNextEntry() is { } entry)
            {
                if (entry.Name.Contains("/depth/", StringComparison.Ordinal) && entry.Name.EndsWith(".tif", StringComparison.Ordinal))
                {
                    using var content = new MemoryStream();
                    entry.DataStream!.CopyTo(content);
                    files.Add(Path.GetFileNameWithoutExtension(entry.Name), content.ToArray());
                }
            }
        }

        var faults = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, byte[] data) in files)
        {
            int depth = int.Parse(name[^2..], CultureInfo.InvariantCulture);
            string kind = name[..^3].Replace("planar", "contig", StringComparison.Ordinal);
            try
            {
                byte[] expected = Decode(files[kind + "-08"], out _, out _);
                byte[] actual = Decode(data, out int width, out int height);
                Assert.AreEqual((73, 43), (width, height), name);
                bool isPalette = kind.Contains("palette", StringComparison.Ordinal);
                IEnumerable<int> differences = expected.Zip(actual, static (a, b) => Math.Abs(a - b));
                double most = isPalette ? differences.Average() : differences.Max();
                int allowed = depth < 8 ? 255 / ((1 << depth) - 1) : 2;
                if (most > allowed)
                {
                    faults.Add(name + ".tif", $"differs by {most}, not {allowed}");
                }
            }
            catch (ImageDecodeException exception)
            {
                faults.Add(name + ".tif", exception.Message);
            }
        }

        ExternalSuite suite = suites.Get(TiffSuite);
        CollectionAssert.AreEquivalent(suite.KnownFailures.ToArray(), faults.Keys, string.Join(Environment.NewLine, faults.Select(static f => f.Key + ": " + f.Value)));
        Assert.AreEqual(suite.ExpectedPass.Single().Cases, files.Count - faults.Count);
    }

    /// <summary>The results are those that the pages of the suite state, with the tolerance of the pages.</summary>
    /// <param name="name">The file.</param>
    /// <param name="red">The red of the pixel at 5, 5.</param>
    /// <param name="green">The green.</param>
    /// <param name="blue">The blue.</param>
    /// <param name="alpha">The alpha.</param>
    [TestMethod]
    [Requirement("TR-IMG-002")]
    [DataRow("cICP-and-iCCP.png", 0, 128, 0, 255)]
    [DataRow("cicp-display-p3.png", 27, 104, 157, 255)]
    [DataRow("exif-orientation-bottom-right.png", 0, 255, 0, 255)]
    [DataRow("srgb_green.png", 0, 128, 0, 255)]
    [DataRow("trns-high-bits-set.png", 255, 0, 0, 0)]
    public void WebPlatformPng_HasTheStatedPixel(string name, int red, int green, int blue, int alpha)
    {
        using var image = RasterImage.Decode(Open(WebSuite).Read(WebSuite, name), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32, ApplyOrientation = true });
        byte[] pixel = image.GetRowSpan(5).Slice(20, 4).ToArray();

        int[] expected = [red, green, blue, alpha];
        Assert.IsTrue(expected.Zip(pixel).All(static pair => Math.Abs(pair.First - pair.Second) <= 2), string.Join(", ", pixel));
    }

    [TestMethod]
    [Requirement("TR-IMG-002")]
    public void WebPlatformPng_WithDamageThatDoesNotMatter_IsTheSamePicture()
    {
        ExternalSuites suites = Open(WebSuite);
        byte[] expected = Decode(suites.Read(WebSuite, "no-invalid-chunks.png"), out _, out _);
        foreach (string name in (string[])["invalid-unknown-ancillary.png", "invalid-unknown-ancillary-after-IDAT.png"])
        {
            CollectionAssert.AreEqual(expected, Decode(suites.Read(WebSuite, name), out _, out _), name);
        }

        _ = Decode(suites.Read(WebSuite, "bad-idat-crc.png"), out int width, out int height);
        Assert.AreEqual((32, 32), (width, height));
    }

    [TestMethod]
    [Requirement("TR-IMG-004")]
    [DataRow("1-ul")]
    [DataRow("2-ur")]
    [DataRow("3-lr")]
    [DataRow("4-lol")]
    [DataRow("5-lu")]
    [DataRow("6-ru")]
    [DataRow("7-rl")]
    [DataRow("8-llo")]
    public void WebPlatformJpeg_WithAnOrientation_LooksLikeTheTurnedPicture(string name)
    {
        ExternalSuites suites = Open(WebSuite);
        using var image = RasterImage.Decode(suites.Read(WebSuite, $"exif-orientation-{name}.jpg"), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32, ApplyOrientation = true });
        using var expected = RasterImage.Decode(suites.Read(WebSuite, $"exif-orientation-{name}-pre-rotated.jpg"), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });

        Assert.AreEqual((expected.Width, expected.Height), (image.Width, image.Height));
        double difference = Enumerable.Range(0, image.Height)
            .Average(y => image.GetRowSpan(y)[..(image.Width * 4)].ToArray().Zip(expected.GetRowSpan(y)[..(image.Width * 4)].ToArray()).Average(static pair => Math.Abs(pair.First - pair.Second)));
        Assert.IsLessThan(3.0, difference);
    }

    // Null when the pixels are those of one of the references.
    private static string? Compare(byte[] data, byte[][] references)
    {
        try
        {
            byte[] actual = Decode(data, out int width, out int height);
            string fault = string.Empty;
            foreach (byte[] reference in references)
            {
                byte[] expected = Decode(reference, out int expectedWidth, out int expectedHeight);
                if ((width, height) != (expectedWidth, expectedHeight))
                {
                    fault = $"{width} x {height}";
                    continue;
                }

                // The color of a pixel that nobody sees does not matter. Scaling of short fields may round to the other side.
                int most = 0;
                for (int i = 0; i < actual.Length; i += 4)
                {
                    for (int k = expected[i + 3] == 0 && actual[i + 3] == 0 ? 4 : 0; k < 4; k++)
                    {
                        most = Math.Max(most, Math.Abs(actual[i + k] - expected[i + k]));
                    }
                }

                if (most <= 1)
                {
                    return null;
                }

                fault += $"differs by {most}; ";
            }

            return fault;
        }
        catch (ImageDecodeException exception)
        {
            return exception.Message;
        }
    }

    // The values of an INI file by "section.name".
    private static Dictionary<string, string> Describe(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string section = string.Empty;
        foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries))
        {
            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (line.StartsWith('['))
            {
                section = line.Trim('[', ']') + ".";
            }
            else if (equals > 0)
            {
                values[section + line[..equals].Trim()] = line[(equals + 1)..].Trim();
            }
        }

        return values;
    }

    private static string? CompareGif(Dictionary<string, byte[]> files, Dictionary<string, string> description)
    {
        byte[] data = files[description["config.input"]];
        string[] frames = description["config.frames"].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        try
        {
            TimeSpan[] delays;
            using (var image = RasterImage.Decode(data, new DecodeOptions { Limits = new ImageLimits(MaxPixels: 10_000_000, MaxDimension: 65_535) }))
            {
                if (frames.Length == 0)
                {
                    return null;
                }

                // One file is called endless although it does not say so; without an extension a picture plays once.
                bool isStated = data.AsSpan().IndexOf("NETSCAPE2.0"u8) >= 0 || data.AsSpan().IndexOf("ANIMEXTS1.0"u8) >= 0;
                int plays = (isStated ? description["config.loop-count"] : "0") switch { "infinite" => 0, string count => int.Parse(count, CultureInfo.InvariantCulture) + 1 };
                if (image.Metadata.LoopCount != plays)
                {
                    return $"{image.Metadata.LoopCount} plays, not {plays}";
                }

                delays = [.. image.Metadata.FrameDelays];
            }

            // A delay of 0 is reported as 100 ms, and no file states that one.
            int[] shown = [.. Enumerable.Range(0, delays.Length)];
            if (shown.Length != frames.Length)
            {
                shown = frames.Length == 1 ? shown[^1..] : [.. shown.Where(index => delays[index] != TimeSpan.FromMilliseconds(100))];
            }

            if (shown.Length != frames.Length)
            {
                return $"{delays.Length} images for {frames.Length} frames";
            }

            for (int i = 0; i < frames.Length; i++)
            {
                if (description.TryGetValue(frames[i] + ".delay", out string? delay)
                    && delays[shown[i]] != TimeSpan.FromMilliseconds(10 * int.Parse(delay, CultureInfo.InvariantCulture)))
                {
                    return $"frame {i} has the delay {delays[shown[i]].TotalMilliseconds} ms";
                }

                byte[] actual = Decode(data, out int width, out int height, shown[i]);
                if (description["config.width"] != width.ToString(CultureInfo.InvariantCulture) || description["config.height"] != height.ToString(CultureInfo.InvariantCulture))
                {
                    return $"{width} x {height}";
                }

                // The color of a pixel that nobody sees does not matter.
                byte[] expected = files[description[frames[i] + ".pixels"]];
                for (int at = 0; at < expected.Length; at += 4)
                {
                    if ((expected[at + 3] | actual[at + 3]) != 0 && !expected.AsSpan(at, 4).SequenceEqual(actual.AsSpan(at, 4)))
                    {
                        return $"frame {i}, pixel {at / 4 % width}, {at / 4 / width}: {string.Join(' ', actual[at..(at + 4)])}, not {string.Join(' ', expected[at..(at + 4)])}";
                    }
                }
            }

            return null;
        }
        catch (PowerSharpException exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return frames.Length == 0 ? null : exception.Message;
        }
    }

    private static byte[] Decode(byte[] data, out int width, out int height, int frame = 0)
    {
        using var image = RasterImage.Decode(data, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32, FrameIndex = frame, Limits = new ImageLimits(MaxDimension: 65_535) });
        (width, height) = (image.Width, image.Height);
        int bytes = width * 4;
        return [.. Enumerable.Range(0, height).SelectMany(y => image.GetRowSpan(y)[..bytes].ToArray())];
    }

    private static ExternalSuites Open(string suite)
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        if (!suites.AreCached(suite))
        {
            Assert.Inconclusive($"The suite {suite} is not in the cache; run '{ExternalSuites.FetchCommand}'.");
        }

        return suites;
    }

    // The files by their path without the folder of the release.
    private static Dictionary<string, byte[]> Read(ExternalSuites suites, string suite)
    {
        using var archive = new ZipArchive(new MemoryStream(suites.Read(suite)[0]));
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.Name.Length > 0))
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            string name = entry.FullName.Replace('\\', '/');
            if (suite == GifSuite)
            {
                // Only the test suite of the repository.
                int folder = name.IndexOf("/test-suite/", StringComparison.Ordinal);
                if (folder < 0)
                {
                    continue;
                }

                name = name[(folder + "/test-suite/".Length)..];
            }

            files[suite == BmpSuite ? name[(name.IndexOf('/', StringComparison.Ordinal) + 1)..] : name] = content.ToArray();
        }

        return files;
    }

    [GeneratedRegex("\\.\\./([gqbx]/[\\w.-]+\\.bmp)", RegexOptions.CultureInvariant)]
    private static partial Regex BmpName();

    [GeneratedRegex("src=\"([\\w.-]+\\.(?:png|jpg))\"", RegexOptions.CultureInvariant)]
    private static partial Regex PngName();
}
