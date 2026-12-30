// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Bench.Tests;

/// <summary>T35.17.01 to T35.17.03, T26.15.02, T26.15.04, NFR-NFR-280 to 282 and FR-NAT-194: the gate of the native core with synthetic results.</summary>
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

    /// <summary>T26.15.03, FR-NAT-193: the level is what the kernels used, and a result that does not tell it enables nothing.</summary>
    [TestMethod]
    [DataRow(0xFUL, 0x6UL)]
    [DataRow(0x3UL, 0x2UL)]
    [DataRow(1UL << 16, 1UL << 16)]
    [DataRow(1UL, 0UL)]
    [DataRow(null, 0UL)]
    public void ProcessorLevel_IsThatOfTheKernels(ulong? found, ulong level)
    {
        BenchmarkResult[] results = [.. Results(("render.a", 30, 10)).Select(result => result with { Environment = result.Environment with { NativeCpuFeatures = found } })];
        NativeGateDecision decision = NativeGate.Decide(Rid, results, s_evidence, wasEnabled: true);

        Assert.AreEqual(level, decision.CpuFeatures);
        Assert.AreEqual(level != 0, decision.Enabled);
        if (level == 0)
        {
            Assert.AreEqual("processor: the results do not say which kernels were used", decision.Problems.Single());
        }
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
                    new("linux-x64", 0x6),
                ];
            }
            """.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        CollectionAssert.AreEqual(new[] { KeyValuePair.Create(Rid, 6UL) }, NativeGate.EnabledRids(source).ToArray());
        Assert.IsEmpty(NativeGate.EnabledRids(NativeGate.DefaultsSource([])));

        string report = NativeGate.Report(decisions, "1.0.0", "abc");
        StringAssert.Contains(report, "| linux-x64 | on by default, changed | 3.00 | R2: cpu, os | – |\n| osx-arm64 | opt-in | – | – | speed-up: not measured<br>sanitizers: no evidence<br>fuzzing: no evidence<br>size: no evidence<br>fallback: no evidence |\n", StringComparison.Ordinal);
        StringAssert.Contains(report, "\n## linux-x64\n\n| Benchmark | Managed ms | Native ms | Speed-up |\n|---|---:|---:|---:|\n| render.a | 30 | 10 | 3.00 |\n", StringComparison.Ordinal);
        StringAssert.Contains(report, "\nThe kernels used SSE4.1, AVX2; a processor without them stays managed.\n", StringComparison.Ordinal);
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

            string commit = Commit(folder, "native/core.rs", "one");
            WriteResults(folder, commit);
            foreach (string part in new[] { "parity", "sanitizers", "fallback" })
            {
                Write($"evidence/linux-x64/{part}.json", """{ "passed": true, "run": "run 1" }""");
            }

            Write("evidence/linux-x64/fuzzing.json", """{ "cleanNights": 9, "run": "run 1" }""");
            Write("evidence/linux-x64/size.json", """{ "bytes": 5000000 }""");
            string defaults = Path.Combine(folder, "NativeDefaults.g.cs");
            string[] arguments = ["native-gate", Path.Combine(folder, "results"), "--evidence", Path.Combine(folder, "evidence"), "--version", "1.0.0", "--commit", commit, "--repository", folder, "--rid", Rid, "--rid", "win-x64", "--report", Path.Combine(folder, "gate.md"), "--defaults", defaults];
            using StringWriter output = new();

            Assert.AreEqual(1, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output), output.ToString());
            StringAssert.Contains(output.ToString(), "The default of linux-x64 changes", StringComparison.Ordinal);
            Assert.AreEqual(0, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output), output.ToString());

            // Another level of the processor is another table, which has to be committed too.
            File.WriteAllText(defaults, File.ReadAllText(defaults).Replace("0x6", "0x2", StringComparison.Ordinal));
            Assert.AreEqual(1, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output));
            Assert.AreEqual(6UL, NativeGate.EnabledRids(File.ReadAllText(defaults))[Rid]);

            File.Delete(Path.Combine(folder, "evidence", "linux-x64", "fallback.json"));
            Assert.AreEqual(1, BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output));
            Assert.IsEmpty(NativeGate.EnabledRids(File.ReadAllText(defaults)));
        }
        finally
        {
            Delete(folder);
        }
    }

    [TestMethod]
    public void ResultOlderThanTheNativeSources_SwitchesTheCoreOffAndRefusesTheRelease()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-native-gate").FullName;
        try
        {
            string source = Commit(folder, "native/core.rs", "one");
            string later = Commit(folder, "README.md", "text");
            foreach (string part in new[] { "parity", "sanitizers", "fallback" })
            {
                WriteFile(folder, $"evidence/linux-x64/{part}.json", """{ "passed": true, "run": "run 1" }""");
            }

            WriteFile(folder, "evidence/linux-x64/fuzzing.json", """{ "cleanNights": 9, "run": "run 1" }""");
            WriteFile(folder, "evidence/linux-x64/size.json", """{ "bytes": 5000000 }""");
            string defaults = Path.Combine(folder, "NativeDefaults.g.cs");
            string report = Path.Combine(folder, "gate.md");

            (int Code, string Output) Decide(string commit)
            {
                WriteResults(folder, commit);
                using StringWriter output = new();
                string[] arguments = ["native-gate", Path.Combine(folder, "results"), "--evidence", Path.Combine(folder, "evidence"), "--version", "1.0.0", "--commit", commit, "--repository", folder, "--rid", Rid, "--report", report, "--defaults", defaults];
                return (BenchmarkCli.Run(arguments, new BenchmarkCatalog([]), output, output), output.ToString());
            }

            // The commit of the sources and one after it count; the first of them changes the default, which has to be committed.
            Assert.AreEqual(1, Decide(source).Code);
            Assert.AreEqual(0, Decide(source).Code);
            Assert.AreEqual(0, Decide(later).Code);
            CollectionAssert.AreEqual(new[] { Rid }, NativeGate.EnabledRids(File.ReadAllText(defaults)).Keys.ToArray());

            string changed = Commit(folder, "native/core.rs", "two");
            (int code, string text) = Decide(later);
            Assert.AreEqual(1, code, text);
            StringAssert.Contains(text, $"result: of {later[..9]}, which is older than the last change of native/ in {changed[..9]}", StringComparison.Ordinal);
            StringAssert.Contains(text, "The default of linux-x64 changes", StringComparison.Ordinal);
            StringAssert.Contains(File.ReadAllText(report), "| linux-x64 | opt-in, changed | 3.00 | R2: cpu, os | result: of ", StringComparison.Ordinal);
            Assert.IsEmpty(NativeGate.EnabledRids(File.ReadAllText(defaults)));

            Assert.IsNull(NativeSourceAge.Problem(folder, changed));
            Assert.AreEqual("result: of 000000000, which is not a commit of this repository", NativeSourceAge.Problem(folder, new string('0', 40)));
        }
        finally
        {
            Delete(folder);
        }
    }

    [TestMethod]
    public void WithoutHistory_NoResultCounts()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-native-gate").FullName;
        try
        {
            string origin = Path.Combine(folder, "origin");
            string shallow = Path.Combine(folder, "shallow");
            Commit(origin, "native/core.rs", "one");
            string last = Commit(origin, "README.md", "text");
            Git(folder, "clone", "--quiet", "--depth", "1", new Uri(origin).AbsoluteUri, shallow);

            Assert.IsNull(NativeSourceAge.Problem(origin, last));
            Assert.AreEqual("result: the last change of native/ is not known without the history", NativeSourceAge.Problem(shallow, last));
        }
        finally
        {
            Delete(folder);
        }
    }

    private static void WriteFile(string folder, string path, string text)
    {
        string file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private static void WriteResults(string folder, string commit)
    {
        BenchmarkResult[] results = [.. Results(("render.a", 30, 10)).Select(result => result with { CommitSha = commit })];
        WriteFile(folder, "results/linux-x64/results.json", ResultWriter.ToJson(Fake.Run(results)));
    }

    // Writes a file and commits it, in a repository that is made when there is none. Gives the commit.
    private static string Commit(string folder, string path, string text)
    {
        WriteFile(folder, path, text);
        if (!Directory.Exists(Path.Combine(folder, ".git")))
        {
            Git(folder, "init", "--quiet", "--initial-branch=main");
        }

        Git(folder, "add", "--", path);
        Git(folder, "-c", "commit.gpgsign=false", "-c", "user.name=fixture", "-c", "user.email=fixture@example.test", "-c", "core.autocrlf=false", "commit", "--quiet", "--message", path);
        return Git(folder, "rev-parse", "HEAD").Trim();
    }

    private static string Git(string folder, params string[] arguments)
    {
        ProcessStartInfo start = new("git", arguments) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode, string.Join(' ', arguments) + ": " + error.Result);
        return output;
    }

    // Git writes its objects read-only, which Windows does not delete.
    private static void Delete(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None }))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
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
        NativeGateDecision[] enabled = [.. NativeGate.EnabledRids(source).Select(static entry => new NativeGateDecision(entry.Key, true, true, 2, [], []) { CpuFeatures = entry.Value })];

        Assert.AreEqual(NativeGate.DefaultsSource(enabled), source);
    }
}
