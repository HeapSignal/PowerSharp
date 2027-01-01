// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Import.Markdown.Tests.Conformance;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests;

// The smoke run of the Markdown fuzz targets (T40.37.02, FR-ENH-401, FR-TST-211, FR-TST-218): 10,000 mutations of the seed corpus
// fuzz/seeds/markdown (the specification examples and the pathological inputs) run in process under the oracle of FR-TST-213, in under
// a minute, and find nothing. A target accepts success and PowerSharpException subtypes (ResourceLimitExceededException is the rejection of
// FR-ENH-401). The import target takes a document to a deck and accepts a deck or a result with PSA4004 or a code of the deck builder.
[TestClass]
[DoNotParallelize] // It measures time.
[TestCategory(TestCategories.Fuzz)]
[Requirement("FR-ENH-401")]
public sealed class FuzzSmokeTests
{
    /// <summary>The mutations of one smoke run (not counting the seeds, which run first).</summary>
    private const int Mutations = 10_000;

    /// <summary>
    /// The campaigns that share the mutations of the import target. Each input makes a whole deck and checks it, about 3 ms on a fast computer, and on the slowest runners 10,000 of them one
    /// after another took 82 to 92 s. The other targets need seconds.
    /// </summary>
    private const int ImportCampaigns = 4;

    /// <summary>The time budget of one smoke run. The Windows machines of GitHub took 74 s for the import target (2027-01-01).</summary>
    private static readonly TimeSpan s_budget = TimeBudget.Limit(TimeSpan.FromSeconds(60), hostedFactor: 3);

    private static readonly string[] s_targets = ["markdown", "markdown-blocks", "markdown-inlines", "markdown-link-references", "markdown-import"];

    private static TargetRegistry SeededRegistry()
    {
        string? root = SeedCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/seeds was not found above " + AppContext.BaseDirectory + ".");
        return TargetRegistry.CreateDefault().WithSeeds(root);
    }

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(SeededRegistry().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target!;
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    [TestMethod]
    [DataRow("markdown", 1)]
    [DataRow("markdown-blocks", 1)]
    [DataRow("markdown-inlines", 1)]
    [DataRow("markdown-link-references", 1)]
    [DataRow("markdown-import", ImportCampaigns)]
    [Timeout(TestTimeouts.Slow)]
    public void Run_TenThousandMutations_FindNothingInUnderAMinute(string targetName, int campaigns)
    {
        IFuzzTarget target = Target(targetName);
        long inputs = target.Seeds.Count + (Mutations / campaigns);
        var results = new FuzzCampaignResult[campaigns];

        long started = Stopwatch.GetTimestamp();
        _ = Parallel.For(
            0,
            campaigns,
            index => results[index] = new Engine().Run(target, new FuzzCampaignOptions { Seed = 40_37_02 + index, MaxInputs = inputs, MaxDuration = Timeout.InfiniteTimeSpan }));
        TimeSpan elapsed = Stopwatch.GetElapsedTime(started);

        foreach (FuzzCampaignResult result in results)
        {
            Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings.Select(static finding => finding.Message)));
            Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason);
            Assert.AreEqual(inputs, result.Executions);
        }

        Assert.IsLessThan(s_budget, elapsed, $"{targetName}: {Mutations} mutations took {elapsed.TotalSeconds:F1} s.");
    }

    [TestMethod]
    public void Seeds_TheCorpusHoldsEverySpecificationExample()
    {
        IFuzzTarget target = Target("markdown");
        HashSet<string> seeds = [.. target.Seeds.Select(static seed => Encoding.UTF8.GetString(seed.Span))];
        List<string> missing = [];

        foreach (SpecExample example in SpecExampleData.CommonMark.Concat(SpecExampleData.GfmExtensions))
        {
            // The engine cuts inputs to 4096 bytes, so the corpus keeps the examples that fit.
            if (Encoding.UTF8.GetByteCount(example.Markdown) <= FuzzCampaignOptions.DefaultMaxInputLength && !seeds.Contains(example.Markdown))
            {
                missing.Add(example.Section + " " + example.Number);
            }
        }

        Assert.IsEmpty(missing, "Specification examples missing from fuzz/seeds/markdown: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void Seeds_TheCorpusPassesTheOracle_AndItsPathologicalInputsReachTheLimits()
    {
        IFuzzTarget target = Target("markdown");
        int clean = 0;
        int rejected = 0;

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);
            Assert.IsFalse(execution.Verdict.IsFailure, execution.Verdict.Primary?.Message);
            if (execution.Verdict.AcceptedExceptionType is null)
            {
                clean++;
            }
            else
            {
                Assert.EndsWith(nameof(ResourceLimitExceededException), execution.Verdict.AcceptedExceptionType, "Only a limit may reject a Markdown input.");
                rejected++;
            }
        }

        // Block depth 64 and inline depth 64 (MarkdownLimits): at least the quote, list and link nestings of the corpus are over them.
        Assert.IsGreaterThan(600, clean);
        Assert.IsGreaterThanOrEqualTo(4, rejected);
    }

    [TestMethod]
    [DataRow(65, true)]
    [DataRow(64, false)]
    public void Run_BlockQuotesAroundTheDepthLimit_AreRejectedOnlyBeyondIt(int depth, bool rejected)
    {
        IFuzzTarget target = Target("markdown");

        FuzzExecution execution = Engine.RunInput(target, Utf8(string.Concat(Enumerable.Repeat("> ", depth)) + "x\n"));

        Assert.IsFalse(execution.Verdict.IsFailure, execution.Verdict.Primary?.Message);
        Assert.AreEqual(rejected, execution.Verdict.AcceptedExceptionType is not null);
    }
}
