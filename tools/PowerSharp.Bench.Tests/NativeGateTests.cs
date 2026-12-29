// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

/// <summary>T35.17.01 to T35.17.03 and NFR-NFR-280 to 282: the gate of the native core with synthetic results.</summary>
[TestClass]
public sealed class NativeGateTests
{
    private const string Rid = "linux-x64";

    private static readonly EvidenceCheck s_passed = new(true, "run 1");

    private static readonly NativeGateEvidence s_evidence = new(Rid) { Parity = s_passed, Sanitizers = s_passed, CleanFuzzNights = 7, BinaryBytes = 8 * 1024 * 1024, Fallback = s_passed };

    private static BenchmarkResult[] Results(params (string Id, double Managed, double Native)[] pairs)
    {
        return [.. pairs.SelectMany(static pair => new[] { Fake.Result(pair.Id, [pair.Managed]), Fake.Result(pair.Id + ".native", [pair.Native]) with { Backend = "native" } })];
    }

    [TestMethod]
    public void Speedup_IsTheGeometricMean()
    {
        NativeGateDecision decision = NativeGate.Decide(Rid, [.. Results(("render.a", 40, 10), ("render.b", 9, 9)), Fake.Result("render.c", [5])], s_evidence, wasEnabled: false);

        Assert.AreEqual(2, decision.Speedup, 1e-12);
        Assert.HasCount(2, decision.Benchmarks);
        Assert.IsTrue(decision.Enabled);
    }

    [TestMethod]
    [DataRow(1.5, false, true)]
    [DataRow(1.49, false, false)]
    [DataRow(1.49, true, true)]
    [DataRow(1.3, true, true)]
    [DataRow(1.29, true, false)]
    public void Threshold_DependsOnTheDefaultOfToday(double speedup, bool enabled, bool expected)
    {
        Assert.AreEqual(expected, NativeGate.Decide(Rid, Results(("render.a", 100 * speedup, 100)), s_evidence, enabled).Enabled);
    }

    [TestMethod]
    public void MissingEvidence_FailsTheGate()
    {
        BenchmarkResult[] results = Results(("render.a", 30, 10));
        foreach ((NativeGateEvidence evidence, string problem) in new (NativeGateEvidence, string)[]
        {
            (s_evidence with { Parity = null }, "parity: no evidence"),
            (s_evidence with { Sanitizers = new EvidenceCheck(false, "run 2") }, "sanitizers: failed (run 2)"),
            (s_evidence with { CleanFuzzNights = null }, "fuzzing: no evidence"),
            (s_evidence with { CleanFuzzNights = 6 }, "fuzzing: 6 clean nights of 7"),
            (s_evidence with { BinaryBytes = null }, "size: no evidence"),
            (s_evidence with { BinaryBytes = (8 * 1024 * 1024) + 1 }, "size: 8388609 bytes of at most 8388608"),
            (s_evidence with { Fallback = null }, "fallback: no evidence"),
        })
        {
            NativeGateDecision decision = NativeGate.Decide(Rid, results, evidence, wasEnabled: true);
            Assert.IsFalse(decision.Enabled);
            Assert.AreEqual(problem, decision.Problems.Single());
        }

        Assert.AreEqual("speed-up: not measured", NativeGate.Decide(Rid, [], s_evidence, wasEnabled: true).Problems.Single());
        Assert.HasCount(6, NativeGate.Decide(Rid, [], new NativeGateEvidence(Rid), wasEnabled: false).Problems);
    }

    [TestMethod]
    public void ResultsThatDoNotBelongTogether_AreRefused()
    {
        BenchmarkResult[] results = Results(("render.a", 30, 10));
        Assert.ThrowsExactly<ArgumentException>(() => NativeGate.Decide("win-x64", results, s_evidence, false));
        results[1] = results[1] with { CommitSha = "other" };
        Assert.ThrowsExactly<ArgumentException>(() => NativeGate.Decide(Rid, results, s_evidence, false));
    }

    [TestMethod]
    public void ReportAndDefaults_AreGenerated()
    {
        NativeGateDecision[] decisions =
        [
            NativeGate.Decide(Rid, Results(("render.a", 30, 10)), s_evidence, wasEnabled: false),
            NativeGate.Decide("osx-arm64", [], new NativeGateEvidence("osx-arm64") { Parity = s_passed }, wasEnabled: false),
        ];

        string source = NativeGate.DefaultsSource(decisions);
        StringAssert.Contains(source, """
            internal static class NativeDefaults
            {
                internal static IReadOnlyList<GateEntry> Entries { get; } =
                [
                    new("linux-x64", 0),
                ];
            }
            """.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        CollectionAssert.AreEqual(new[] { Rid }, NativeGate.EnabledRids(source).ToArray());
        Assert.IsEmpty(NativeGate.EnabledRids(NativeGate.DefaultsSource([])));

        string report = NativeGate.Report(decisions, "1.0.0", "abc");
        StringAssert.Contains(report, "| linux-x64 | on by default, changed | 3.00 | – |\n| osx-arm64 | opt-in | – | speed-up: not measured<br>sanitizers: no evidence<br>fuzzing: no evidence<br>size: no evidence<br>fallback: no evidence |\n", StringComparison.Ordinal);
        StringAssert.Contains(report, "\n## linux-x64\n\n| Benchmark | Managed ms | Native ms | Speed-up |\n|---|---:|---:|---:|\n| render.a | 30 | 10 | 3.00 |\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_WritesTheTableAndFailsWhenItChanges()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-native-gate").FullName;
        try
        {
            string Write(string path, string text)
            {
                string file = Path.Combine(folder, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
                return file;
            }

            Write("results/linux-x64/results.json", ResultWriter.ToJson(Fake.Run(Results(("render.a", 30, 10)))));
            foreach (string part in new[] { "parity", "sanitizers", "fallback" })
            {
                Write($"evidence/linux-x64/{part}.json", """{ "passed": true, "run": "run 1" }""");
            }

            Write("evidence/linux-x64/fuzzing.json", """{ "cleanNights": 9, "run": "run 1" }""");
            Write("evidence/linux-x64/size.json", """{ "bytes": 5000000 }""");
            string defaults = Path.Combine(folder, "NativeDefaults.g.cs");
            string[] arguments = ["native-gate", Path.Combine(folder, "results"), "--evidence", Path.Combine(folder, "evidence"), "--version", "1.0.0", "--commit", "abc", "--rid", Rid, "--rid", "win-x64", "--report", Path.Combine(folder, "gate.md"), "--defaults", defaults];
            using StringWriter output = new();

            Assert.AreEqual(1, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output), output.ToString());
            StringAssert.Contains(output.ToString(), "The default of linux-x64 changes", StringComparison.Ordinal);
            Assert.AreEqual(0, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output), output.ToString());

            File.Delete(Path.Combine(folder, "evidence", "linux-x64", "fallback.json"));
            Assert.AreEqual(1, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output));
            Assert.IsEmpty(NativeGate.EnabledRids(File.ReadAllText(defaults)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void RepositoryDefaults_AreWhatTheGeneratorWrites()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string source = File.ReadAllText(Path.Combine(directory!.FullName, "src", "PowerSharp.Rendering.Native", "NativeDefaults.g.cs")).ReplaceLineEndings("\n");
        NativeGateDecision[] enabled = [.. NativeGate.EnabledRids(source).Select(static rid => new NativeGateDecision(rid, true, true, 2, [], []))];

        Assert.AreEqual(NativeGate.DefaultsSource(enabled), source);
    }
}
