// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

/// <summary>T35.09.03 and FR-NFR-071: three slow nights in a row make an issue with the trend and the suspects.</summary>
[TestClass]
public sealed class RegressionReporterTests
{
    private static readonly DateTimeOffset s_start = new(2026, 6, 1, 2, 0, 0, TimeSpan.Zero);

    private static TrendRecord Night(int day, double milliseconds, string branch = TrendStore.MainBranch, string id = "load.pptx.M", int hour = 0)
    {
        double[] samples = [.. Enumerable.Range(0, 20).Select(i => milliseconds * (1 + (i % 5 * 0.001)))];
        return new TrendRecord(TrendStore.CurrentSchemaVersion, $"c{day}{(hour == 0 ? string.Empty : "b")}", branch, "r1", s_start.AddDays(day).AddHours(hour), Fake.Run(Fake.Result(id, samples)));
    }

    private static IReadOnlyList<RegressionIssue> Find(params TrendRecord[] records)
    {
        return RegressionReporter.Find(records, static (from, to) => [$"{to} after {from}"]);
    }

    [TestMethod]
    public void ThreeSlowNights_AreOneIssue()
    {
        RegressionIssue issue = Find(Night(0, 9.9), Night(1, 10), Night(2, 11), Night(3, 11.2), Night(4, 10.8)).Single();

        Assert.AreEqual("[perf] load.pptx.M is slower", issue.Title);
        StringAssert.Contains(issue.Body, "The last median is 8% above that of the reference", StringComparison.Ordinal);
        StringAssert.Contains(issue.Body, "| 2026-06-02 | c1 | 10.02 | reference |\n| 2026-06-03 | c2 | 11.022 | +10% |\n", StringComparison.Ordinal);
        StringAssert.Contains(issue.Body, "```text\nc2 after c1\n```", StringComparison.Ordinal);
    }

    [TestMethod]
    public void OtherTrends_AreNone()
    {
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 11), Night(3, 11)), "only two slow nights");
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 11), Night(3, 10), Night(4, 11)), "a good night between them");
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 10.4), Night(3, 10.4), Night(4, 10.4)), "4% are within the threshold");
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 11, "topic"), Night(3, 11, "topic"), Night(4, 11)), "another branch");
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 11), Night(2, 11, hour: 5), Night(3, 11)), "two runs of one night");
        Assert.IsEmpty(Find(Night(1, 10), Night(2, 11), Night(3, 11), Night(4, 11), Night(5, 1, id: "other")), "a benchmark that did not run last night");
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void Command_WritesTheIssuesOfEveryComputer()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-perf").FullName;
        try
        {
            string file = Path.Combine(folder, "issues.json");
            using StringWriter output = new();

            Assert.AreEqual(0, BenchmarkCli.Run(["regressions", "--store", Path.Combine(folder, "none"), "--out", file], new BenchmarkCatalog([]), output, TextWriter.Null));
            Assert.AreEqual("[]\n", File.ReadAllText(file));
            Assert.AreEqual(2, BenchmarkCli.Run(["regressions", "--store", folder], new BenchmarkCatalog([]), output, TextWriter.Null));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
