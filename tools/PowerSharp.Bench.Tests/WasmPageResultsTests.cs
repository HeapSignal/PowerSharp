// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Tools.WasmHeadlessRunner;

namespace PowerSharp.Bench.Tests;

/// <summary>What tools/WasmHeadlessRunner makes of the lines of the page that draws in a browser (T25.11.03, T25.11.04, TR-RAS-013, NFR-RAS-010).</summary>
[TestClass]
public sealed class WasmPageResultsTests
{
    private static readonly EnvironmentProbeResult s_computer = new(
        new EnvironmentInfo("R2", "cpu", 2, 4, 1024, "Linux", "linux-x64", "10.0.0", "concurrent", ServerGc: true, TieredPgo: true, NativeAot: false, NativeCoreAvailable: true), "abc123");

    [TestMethod]
    public void Hashes_AreReadAndCompared()
    {
        IReadOnlyDictionary<string, string> actual = PageResults.Hashes(["KERNELS vector128", "HASH 96/a 01", "HASH 96/b 02", "HASH 96/c 03", "something else"]);

        Assert.AreEqual("vector128", PageResults.Kernels(["KERNELS vector128"]));
        Assert.IsEmpty(PageResults.Compare(actual, new Dictionary<string, string> { ["96/a"] = "01", ["96/b"] = "02", ["96/c"] = "03" }));
        CollectionAssert.AreEqual(
            new[] { "96/b: expected ff, the page has 02", "96/c: there is no expected hash, the page has 03", "96/d: the page did not draw it" },
            PageResults.Compare(actual, new Dictionary<string, string> { ["96/a"] = "01", ["96/b"] = "ff", ["96/d"] = "04" }));
    }

    [TestMethod]
    public void Comparison_WithNothing_Fails()
    {
        Assert.IsNotEmpty(PageResults.Compare(new Dictionary<string, string>(), new Dictionary<string, string>()));
    }

    [TestMethod]
    public void HashFiles_AreReadTogether_AndMustBeWhatTheySay()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-wasm-");
        try
        {
            string first = Write("first.json", """{ "surfaces": { "96/a": "01" } }""");
            string second = Write("second.json", """{ "surfaces": { "96/b": "02" } }""");

            Assert.HasCount(2, PageResults.ReadHashes([first, second]));
            _ = Assert.ThrowsExactly<InvalidDataException>(() => PageResults.ReadHashes([first, first]));
            _ = Assert.ThrowsExactly<InvalidDataException>(() => PageResults.ReadHashes([Write("other.json", "{}")]));
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        string Write(string name, string text)
        {
            string path = Path.Combine(folder.FullName, name);
            File.WriteAllText(path, text);
            return path;
        }
    }

    [TestMethod]
    [DataRow(500, true)]
    [DataRow(401, true)]
    [DataRow(400, false)]
    [DataRow(90, false)]
    public void MedianAboveTheBudget_IsAWarning(int milliseconds, bool isWarning)
    {
        string[] lines = ["WARM-UP 9999.000", .. Enumerable.Range(0, 20).Select(_ => string.Create(CultureInfo.InvariantCulture, $"TIME {milliseconds}.000"))];

        BenchmarkResult result = PageResults.Trend(PageResults.Times(lines), s_computer, DateTimeOffset.UnixEpoch);

        Assert.AreEqual(milliseconds, result.MedianMs);
        Assert.AreEqual(20, result.Iterations);
        Assert.AreEqual(isWarning, PageResults.Describe(result, "vector128").Contains("WARNING", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Trend_TakesTheMedian_AndGoesIntoTheStore()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-wasm-");
        try
        {
            BenchmarkResult result = PageResults.Trend([40, 10, 30, 20], s_computer, DateTimeOffset.UnixEpoch);
            var store = new TrendStore(folder.FullName);
            _ = store.Append(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [result]), "main");

            Assert.AreEqual((25d, 40d, 10d), (result.MedianMs, result.P95Ms, result.MinMs));
            BenchmarkResult stored = store.Read("r2-browser-wasm-cpu-4").Single().Run.Results.Single();
            Assert.AreEqual("raster.wasm.typical1080p", stored.Id);
            Assert.AreEqual(25d, stored.MedianMs);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void PageWithoutTimes_Fails()
    {
        _ = Assert.ThrowsExactly<InvalidDataException>(() => PageResults.Times(["KERNELS scalar", "WARM-UP 1.000"]));
    }
}
