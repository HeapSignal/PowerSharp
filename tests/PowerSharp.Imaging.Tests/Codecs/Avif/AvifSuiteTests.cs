// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Imaging.Codecs.Avif;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Codecs.Avif;

/// <summary>
/// The public test files of AVIF (T14.11.01): every profile, depth and subsampling with odd sizes, and transformations. The planes are
/// those of a second decoder (dav1d 1.5.3), bit by bit; avif-golden.json has their SHA-256.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class AvifSuiteTests
{
    private const string Suite = "av1-avif-link-u";

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void EveryFile_GivesThePlanesOfTheReference()
    {
        using Stream stream = typeof(AvifSuiteTests).Assembly.GetManifestResourceStream("avif-golden.json")!;
        using var golden = JsonDocument.Parse(stream);
        List<string> faults = [];
        int files = 0;
        foreach ((string name, byte[] data) in Files())
        {
            files++;
            IsoBmffReader reader = IsoBmffReader.Read(data, data.Length, out _)!;
            Av1Result result = Av1IntraDecoder.Decode(reader.GetData(reader.Items[reader.PrimaryItem])!, operatingPoint: 0, layer: -1, static (_, _, _) => { }, CancellationToken.None);
            if (result.Status != Av1Status.Complete || Av1IntraDecoderTests.Hash(result.Frame!) != golden.RootElement.GetProperty(name).GetString())
            {
                faults.Add($"{name}: {result.Status} {result.Message}");
            }
        }

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
        Assert.AreEqual(Open().Get(Suite).ExpectedPass.Single().Cases, files);
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void EveryFile_DecodesWithoutADiagnostic()
    {
        List<string> faults = [];
        foreach ((string name, byte[] data) in Files())
        {
            var sink = new CollectingDiagnosticsSink();
            try
            {
                using var image = RasterImage.Decode(data, new DecodeOptions { Diagnostics = sink });
                faults.AddRange(sink.Diagnostics.Select(diagnostic => $"{name}: {diagnostic.Code}"));
            }
            catch (ImageDecodeException exception)
            {
                faults.Add($"{name}: {exception.Message}");
            }
        }

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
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

    private static IEnumerable<(string Name, byte[] Data)> Files()
    {
        ExternalSuites suites = Open();
        IEnumerable<string> names = suites.Get(Suite).Archives.Select(static archive => archive.FileName);
        return names.Zip(suites.Read(Suite));
    }
}
