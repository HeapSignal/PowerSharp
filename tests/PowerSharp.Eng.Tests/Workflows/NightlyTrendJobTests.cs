// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Budgets;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>The nightly jobs that measure and keep the results (T02.09.02, T02.10.04, T35.09.06): what one of them uploads is what the trend store downloads.</summary>
[TestClass]
public sealed class NightlyTrendJobTests
{
    private static readonly string s_nightly = Read("nightly.yml");

    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("perf-nightly.yml")]
    public void Workflow_PassesTheLint(string file)
    {
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/" + file, Read(file)));
    }

    [TestMethod]
    public void TrendStore_WaitsForEveryMeasurement_AndTakesItsArtifact()
    {
        string job = Job("trend-store");

        Assert.Contains("\n    needs: [harness-benchmarks, startup-benchmarks, clean-build, performance]\n", job);
        Assert.Contains("for name in benchmarks-harness benchmarks-startup clean-build benchmarks-r1; do", job);
        Assert.Contains("\n          name: benchmarks-harness\n", Job("harness-benchmarks"));
        Assert.Contains("\n          name: benchmarks-startup\n", Job("startup-benchmarks"));
        Assert.Contains("\n          name: clean-build\n", Job("clean-build"));
        Assert.Contains("\n          name: benchmarks-r1\n", Read("perf-nightly.yml"));
        Assert.Contains("--workflow nightly.yml --branch main ", job);
        Assert.Contains("--branch \"$GITHUB_REF_NAME\"", job);
    }

    [TestMethod]
    [DataRow("harness-benchmarks")]
    [DataRow("startup-benchmarks")]
    [DataRow("clean-build")]
    public void MeasuringJob_NamesItsComputer(string job)
    {
        Assert.Contains("\n      POWERSHARP_BENCH_MACHINE: R2\n", Job(job));
    }

    [TestMethod]
    public void CleanBuild_StopsTheBuildServersAndCleansBeforeTheClock_AndUsesABudgetOfTheFile()
    {
        string job = Job("clean-build");

        Assert.IsLessThan(job.IndexOf("start=$(date", StringComparison.Ordinal), job.IndexOf("dotnet build-server shutdown\n          git clean -xdfq\n", StringComparison.Ordinal));
        Assert.Contains("measure build.clean ", job);
        Assert.Contains(static budget => budget.Id == "build.clean", BuildBudgets.Parse(File.ReadAllText(RepoPaths.Combine("eng", "build-budgets.json"))));
    }

    /// <summary>T02.09.03: the second build has a time and a log of its own, and the trend store takes the time.</summary>
    [TestMethod]
    public void SecondBuild_IsMeasuredAndChecked_AndItsTimeIsKept()
    {
        string job = Job("clean-build");

        Assert.IsGreaterThan(job.IndexOf("measure build.clean ", StringComparison.Ordinal), job.IndexOf("measure build.no-op ", StringComparison.Ordinal));
        Assert.Contains("steps.build.outcome == 'success'", job);
        Assert.Contains("check-incremental artifacts/clean-build/no-op.binlog", job);
        Assert.Contains("--out artifacts/clean-build/no-op/results.json", job);
        Assert.Contains(" artifacts/trend-results/*/no-op/results.json;", Job("trend-store"));
        Assert.Contains(static budget => budget.Id == "build.no-op", BuildBudgets.Parse(File.ReadAllText(RepoPaths.Combine("eng", "build-budgets.json"))));
    }

    /// <summary>NFR-NFR-130 to NFR-NFR-133: no benchmark of the harness has the start of a program, so what judges the budgets on R1 also needs the results of the command that times it.</summary>
    [TestMethod]
    [DataRow("perf-nightly.yml", "artifacts/benchmarks/r1", "budgets \"${results[@]}\" >")]
    [DataRow("_perf-gate.yml", "artifacts/perf", "release-gate artifacts/perf/results.json artifacts/perf/startup/results.json ")]
    public void ReferenceComputer_TimesTheStartOfThePrograms_AndJudgesIt(string file, string folder, string judges)
    {
        string workflow = Read(file);

        int measured = workflow.IndexOf("-- startup --input artifacts/startup-input/S-1.pptx --out artifacts/startup\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, measured);
        Assert.IsGreaterThan(measured, workflow.IndexOf($"cp artifacts/startup/results.* {folder}/startup/\n", StringComparison.Ordinal));
        Assert.IsGreaterThan(measured, workflow.IndexOf(judges, StringComparison.Ordinal));
    }

    [TestMethod]
    public void TrendStore_KeepsTheStartOfTheProgramsOnR1WithTheOtherResultsOfTheNight()
    {
        Assert.Contains("startup=\"$(dirname \"$results\")/startup/results.json\"", Job("trend-store"));
        Assert.Contains(" trend \"${files[@]}\" ", Job("trend-store"));
        Assert.Contains("results+=(artifacts/r1/startup/results.json)", Read("perf-nightly.yml"));
        Assert.Contains(" trend \"${results[@]}\" ", Read("perf-nightly.yml"));
    }

    [TestMethod]
    public void Duration_WaitsForEveryOtherJob_AndUsesABudgetOfTheFile()
    {
        string job = Job("duration");
        string all = Job("report-failures").Split("\n    needs: [")[1].Split(']')[0];

        Assert.Contains($"\n    needs: [{all.Replace(", duration", string.Empty, StringComparison.Ordinal)}]\n", job);
        Assert.Contains("measure nightly.duration ", job);
        Assert.Contains(static budget => budget.Id == "nightly.duration", BuildBudgets.Parse(File.ReadAllText(RepoPaths.Combine("eng", "build-budgets.json"))));
    }

    /// <summary>FR-TST-443: the report lists every P0 requirement without a test, and it also reads the tests that have another name or lie beside the tools.</summary>
    [TestMethod]
    public void RequirementReport_ReadsEveryTestAssembly_AndListsEveryMilestone()
    {
        string job = Job("dashboard");

        Assert.Contains("requirements --tests tests --tests tools --tests fuzz --tests tests/PowerSharp.Conformance/bin/Release/net10.0/PowerSharp.Conformance.dll ", job);
        Assert.Contains("--due-by M7\n", job);
    }

    /// <summary>T36.26.02: the next night continues the scores of this one, and the dashboard shows their trend.</summary>
    [TestMethod]
    public void VisualJob_KeepsTheScores_AndTheDashboardTakesThem()
    {
        string visual = Job("visual");
        string dashboard = Job("dashboard");

        Assert.Contains("--filter \"TestCategory=Visual\"", visual);
        Assert.Contains("--name visual-history ", visual);
        Assert.Contains("\n          name: visual-history\n", visual);
        Assert.Contains("\n    needs: [test, test-musl, visual, verapdf, libreoffice]\n", dashboard);
        Assert.Contains("--name visual-history ", dashboard);
        Assert.Contains("--visual-trend artifacts/visual-trend/visual-trend.json", dashboard);
        Assert.Contains("--today \"$(date -u +%F)\"", dashboard);
    }

    /// <summary>Everybody can download the pictures and the differences, so these jobs fetch only files that may be passed on (T02.10.01, T02.10.02, FR-TST-483).</summary>
    [TestMethod]
    [DataRow("visual")]
    [DataRow("conformance")]
    [DataRow("verapdf")]
    [DataRow("svg-browsers")]
    [DataRow("export-viewers")]
    public void JobWithTheCorpus_FetchesOnlyWhatMayBePassedOn(string name)
    {
        Assert.Contains("\n          CORPUS_STORE_KEY: ${{ secrets.CORPUS_STORE_KEY }}\n        run: bash eng/ci/fetch-public-corpus.sh\n", Job(name));
        Assert.DoesNotContain("path: corpus", Job(name));
        Assert.Contains("\n        run: bash eng/ci/fetch-public-corpus.sh\n", Job(name));
        Assert.DoesNotContain("-- fetch", Job(name));
    }

    /// <summary>The only job with the files that must not be passed on uploads nothing, keeps nothing in a cache and has no output of the tests in its log (FR-TST-483).</summary>
    [TestMethod]
    public void JobWithTheWholeCorpus_MakesNothingOfItPublic()
    {
        string job = Job("whole-corpus");

        Assert.AreEqual(2, s_nightly.Split("fetch-public-corpus.sh --whole").Length);
        Assert.IsGreaterThan(job.IndexOf("annotate.sh dotnet build ", StringComparison.Ordinal), job.IndexOf("fetch-public-corpus.sh --whole\n", StringComparison.Ordinal));
        Assert.Contains("\n        run: bash eng/ci/test-with-whole-corpus.sh tests/PowerSharp.Conformance \"$TESTS\" \"$FEWEST\"\n", job);
        Assert.DoesNotContain("upload-artifact", job);
        Assert.DoesNotContain("path: corpus", job);
        Assert.DoesNotContain("dotnet test", job);
        Assert.Contains("\n    if: ${{ vars.CORPUS_STORE != '' }}\n", job);
    }

    /// <summary>A test without its file is inconclusive, which fails nothing, so each job says how many tests must have compared something.</summary>
    [TestMethod]
    [DataRow("visual", "visual.trx", 200)]
    [DataRow("conformance", "conformance.trx", 150)]
    public void JobWithTheCorpus_FailsWhenNextToNothingWasCompared(string name, string results, int least)
    {
        string job = Job(name);

        Assert.Contains($" -name {results} -exec grep ", job);
        Assert.Contains($"if [ \"${{passed:-0}}\" -lt {least} ]; then echo \"::error::", job);
    }

    [TestMethod]
    public void PerformanceWorkflow_IsCalledByTheNight_AndHasNoScheduleOfItsOwn()
    {
        Assert.Contains("\n    uses: ./.github/workflows/perf-nightly.yml\n", Job("performance"));
        Assert.Contains("\n  workflow_call:\n", Read("perf-nightly.yml"));
        Assert.DoesNotContain("\n  schedule:", Read("perf-nightly.yml"));
    }

    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    // From the key of the job to the next key at the same depth.
    private static string Job(string name)
    {
        string[] lines = s_nightly[(s_nightly.IndexOf($"\n  {name}:\n", StringComparison.Ordinal) + 1)..].Split('\n');
        return "\n" + string.Join('\n', lines.Take(1).Concat(lines.Skip(1).TakeWhile(static line => !(line.StartsWith("  ", StringComparison.Ordinal) && line.Length > 2 && char.IsAsciiLetter(line[2]))))) + "\n";
    }
}
