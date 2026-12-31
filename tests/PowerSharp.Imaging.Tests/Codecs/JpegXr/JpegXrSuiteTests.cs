// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Codecs.JpegXr;

/// <summary>
/// The conformance files of ITU-T T.834 (T14.11.04). The suite has no decoded pictures, so the tests ask for what follows from the files, and for what another decoder gave: every
/// file decodes completely, and the files that hold one picture without loss, with other overlap filters, tiles and orders, give the same pixels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-384")]
public sealed partial class JpegXrSuiteTests
{
    private const string Suite = "itu-t-t.834-jpeg-xr";

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void EveryFile_DecodesWithoutDamage()
    {
        ExternalSuites suites = Open();
        List<string> faults = [];
        int files = 0;
        foreach ((string name, byte[] data) in Files(suites, static _ => true))
        {
            files++;
            var sink = new CollectingDiagnosticsSink();
            try
            {
                using var image = RasterImage.Decode(data, new DecodeOptions { Diagnostics = sink });
                if (sink.Diagnostics.Any(static d => d.Code.ToString() is "PS1402" or "PS1403"))
                {
                    faults.Add(name + ": damaged");
                }
            }
            catch (ImageDecodeException exception)
            {
                faults.Add($"{name}: {exception.Message}");
            }
        }

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
        Assert.AreEqual(suites.Get(Suite).ExpectedPass.Single().Cases, files);
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void LosslessFilesOfOnePicture_GiveTheSamePixels()
    {
        var pictures = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int files = 0;
        foreach ((string name, byte[] data) in Files(Open(), static name => LosslessName().IsMatch(name)))
        {
            using var image = RasterImage.Decode(data);
            string chroma = LosslessName().Match(name).Groups["chroma"].Value;
            if (!pictures.TryGetValue(chroma, out HashSet<string>? hashes))
            {
                pictures.Add(chroma, hashes = []);
            }

            hashes.Add(HashRows(image));
            files++;
        }

        Assert.IsGreaterThan(40, files);
        Assert.HasCount(3, pictures);
        Assert.IsTrue(pictures.Values.All(static hashes => hashes.Count == 1), string.Join(", ", pictures.Select(static p => $"{p.Key}: {p.Value.Count}")));
    }

    /// <summary>
    /// The pixels that were compared once with those of an independent decoder (JxrDecApp of jxrlib 1.2, 2026-12-30). All are equal; those with inks
    /// and alpha differ by the rounding of 16 bits to 8. The file has the start of the SHA-256 of the rows. Pictures with linear colors are not
    /// in it, because their transfer curve is computed with floating point numbers; they were equal too.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void FilesComparedWithAnotherDecoder_KeepTheirPixels()
    {
        using Stream stream = typeof(JpegXrSuiteTests).Assembly.GetManifestResourceStream("jpeg-xr-golden.json")!;
        using var golden = JsonDocument.Parse(stream);
        var expected = golden.RootElement.EnumerateObject().ToDictionary(static p => p.Name + ".jxr", static p => p.Value.GetString()!, StringComparer.Ordinal);
        List<string> faults = [];
        int files = 0;
        foreach ((string name, byte[] data) in Files(Open(), expected.ContainsKey))
        {
            files++;
            using var image = RasterImage.Decode(data);
            if (!HashRows(image).StartsWith(expected[name], StringComparison.Ordinal))
            {
                faults.Add(name);
            }
        }

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
        Assert.HasCount(files, expected);
    }

    [GeneratedRegex("^Seattle_(Freq|Spat)_Ov[012]_[124]x[124]_(?<chroma>YUV4[24][024])(_HardTiles)?_QP1\\.jxr$", RegexOptions.CultureInvariant)]
    private static partial Regex LosslessName();

    private static string HashRows(RasterImage image)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.GetRowSpan(y));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static ExternalSuites Open()
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        if (!suites.AreCached(Suite))
        {
            Assert.Inconclusive($"The suite {Suite} is not in the cache; run '{ExternalSuites.FetchCommand}'.");
        }

        return suites;
    }

    private static IEnumerable<(string Name, byte[] Data)> Files(ExternalSuites suites, Func<string, bool> chosen)
    {
        using var archive = new ZipArchive(new MemoryStream(suites.Read(Suite)[0]));
        foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.Name.EndsWith(".jxr", StringComparison.Ordinal) && chosen(entry.Name)))
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            yield return (entry.Name, content.ToArray());
        }
    }
}
