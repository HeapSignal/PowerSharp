// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

// The rows of Benchmark_OneIteration_Runs are nearly all of the time, and each has a benchmark of its own.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PowerSharp.CorpusGen.Tests;

[TestClass]
public sealed class BenchmarkSmokeTests
{
    // How many benchmarks run that may share the process, or -1 while one runs that measures the whole process.
    private static readonly Lock s_gate = new();
    private static int s_running;

    private static readonly string[] s_small = ["none", "XS", "S", "M"];

    private static readonly IReadOnlyList<IBenchmark> s_benchmarks = HarnessCatalog.Create();

    // Those that run alone come last, so that they do not wait on the threads that the others need.
    public static IEnumerable<object[]> Small => s_benchmarks
        .Where(static benchmark => s_small.Contains(benchmark.Descriptor.SizeClass))
        .Select(static benchmark => benchmark.Descriptor.Id)
        .OrderBy(MeasuresTheProcess)
        .Select(static id => new object[] { id });

    [TestMethod]
    [DynamicData(nameof(Small))]
    public void Benchmark_OneIteration_Runs(string id)
    {
        IBenchmark benchmark = s_benchmarks.Single(candidate => candidate.Descriptor.Id == id);
        bool isAlone = MeasuresTheProcess(id);
        while (!TryEnter(isAlone))
        {
            Thread.Sleep(5);
        }

        try
        {
            RunOnce(benchmark);
        }
        finally
        {
            lock (s_gate)
            {
                s_running = isAlone ? 0 : s_running - 1;
            }
        }
    }

    private static bool TryEnter(bool isAlone)
    {
        lock (s_gate)
        {
            if (isAlone ? s_running != 0 : s_running < 0)
            {
                return false;
            }

            s_running = isAlone ? -1 : s_running + 1;
            return true;
        }
    }

    // The heap of the process, a time with a limit, or the events of the runtime: several listeners that begin and end at the same time can wait for each other for ever.
    // What native.memory measures are processes that it starts.
    private static bool MeasuresTheProcess(string id)
    {
        return (id.Contains("memory", StringComparison.Ordinal) && !id.StartsWith("native.memory.", StringComparison.Ordinal))
            || id.EndsWith(".stream.x1000", StringComparison.Ordinal)
            || id.StartsWith("scaling.decks.", StringComparison.Ordinal)
            || id.StartsWith("scaling.slides.", StringComparison.Ordinal);
    }

    private static void RunOnce(IBenchmark benchmark)
    {
        benchmark.Setup(1);
        try
        {
            benchmark.IterationSetup(0);
            benchmark.Run(0);
            benchmark.IterationTeardown(0);
            Assert.AreNotEqual("not-built", benchmark.Descriptor.InputSha256);

            // JSON has no infinity and no NaN, so a result with one could not be written.
            Assert.IsTrue((benchmark.Measure() ?? new Dictionary<string, double>()).Values.All(double.IsFinite));
        }
        finally
        {
            benchmark.Teardown();
        }
    }

    [TestMethod]
    public void Catalog_Ids_AreUnique()
    {
        _ = new BenchmarkCatalog(s_benchmarks);
    }

    /// <summary>It runs alone, because the listener hears what every presentation of the process reads.</summary>
    [TestMethod]
    [DoNotParallelize]
    public void Load_MDeck_ReadsNoMediaPayloadBytes()
    {
        byte[] deck = CorpusGenerator.Generate(SizeClass.M);
        long read = 0;
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, published) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName && instrument.Name == BlobStoreMetrics.BytesReadInstrumentName)
                {
                    published.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, bytes, _, _) => Interlocked.Add(ref read, bytes));
        listener.Start();

        using (var presentation = Presentation.Load(deck))
        {
            Assert.HasCount(SizeClasses.For(SizeClass.M).Slides, presentation.Slides);
        }


        Assert.AreEqual(0, Interlocked.Read(ref read));
    }
    [TestMethod]
    public void Catalog_GeneratedInputs_AreRegistered()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PowerSharp.slnx")))
        {
            root = root.Parent;
        }

        var catalog = InputCatalog.Load(Path.Combine(root!.FullName, "corpus", "perf", "manifest.json"));

        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            s_benchmarks.Select(benchmark => benchmark.Descriptor.InputId).Where(id => id.StartsWith("corpusgen/", StringComparison.Ordinal) && catalog.Find(id) is null).Distinct().ToArray());
    }

}
