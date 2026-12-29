// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.VisualTool;
using VisualCli = PowerSharp.VisualTool.Cli;

namespace PowerSharp.Tools.Tests.Visual;

/// <summary>Tests of the trend of the visual scores (T36.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-150")]
public sealed class VisualTrendTests
{
    private const string Page = "team/deck#slide-1";

    private static readonly DateOnly s_first = new(2026, 12, 20);

    [TestMethod]
    [DataRow(0.9702, 0, DisplayName = "a drop of 0.0098")]
    [DataRow(0.97, 0, DisplayName = "a drop of 0.01")]
    [DataRow(0.9698, 1, DisplayName = "a drop of 0.0102")]
    [DataRow(0.999, 0, DisplayName = "a better page")]
    public void Drop_IsReportedWhenItIsMoreThanAHundredth(double ssim, int alerts)
    {
        VisualHistory history = Nights(0.98, 0.98, 0.98);

        (_, VisualTrend trend) = Trends.Add(history, [Results(ssim)], s_first.AddDays(3));

        Assert.HasCount(alerts, trend.Alerts);
        Assert.AreEqual(1, trend.Compared);
    }

    // One bad night among the seven does not move the median, and a slow decline is found although no night is far from the one before.
    [TestMethod]
    public void Median_IsOfTheSevenDaysBefore()
    {
        VisualHistory history = Nights(0.5, 0.99, 0.99, 0.985, 0.985, 0.98, 0.98, 0.6);

        (VisualHistory next, VisualTrend trend) = Trends.Add(history, [Results(0.974)], s_first.AddDays(8));

        TrendAlert alert = trend.Alerts.Single();
        Assert.AreEqual((0.985, 7, 0.974), (alert.Median, alert.Days, alert.Ssim));
        Assert.HasCount(8, next.Pages.Single().Scores);
        Assert.AreEqual(s_first.AddDays(1), next.Pages.Single().Scores[0].Date, "The night that is too old is still there.");
    }

    [TestMethod]
    public void NewPage_AndSecondRunOfADay_AreNotComparedWithThemselves()
    {
        (VisualHistory history, VisualTrend first) = Trends.Add(new VisualHistory(VisualHistory.CurrentSchema, []), [Results(0.99)], s_first);
        (VisualHistory again, VisualTrend second) = Trends.Add(history, [Results(0.9), Results(0.95)], s_first);

        Assert.AreEqual((0, 0), (first.Compared, second.Compared));
        Assert.AreEqual(new DayScore(s_first, 0.9), again.Pages.Single().Scores.Single());
    }

    [TestMethod]
    public void Command_HandsTheHistoryToTheNextNight()
    {
        using var folder = new TestTempDirectory();
        string history = folder.GetPath("none.json");
        for (int day = 0; day < 3; day++)
        {
            _ = folder.WriteAllText(Path.Combine("results", "suite", VisualResults.FileName), Results(day == 2 ? 0.9 : 0.98).ToJson());
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            string today = s_first.AddDays(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            int code = VisualCli.Run(["trend", "--results", "results", "--history", history, "--out", "out", "--today", today], output, error, folder.Path, TimeProvider.System);

            Assert.AreEqual(VisualCli.Success, code, error.ToString());
            StringAssert.Contains(output.ToString(), day == 2 ? "1 below their median" : "0 below their median");
            history = folder.GetPath("out", Trends.HistoryFile);
        }

        VisualTrendOfDashboard(folder.GetPath("out", Trends.TrendFile));
    }

    [TestMethod]
    [DataRow("trend --results x --out y", "trend needs")]
    [DataRow("trend --results x --history h --out y --today 28.12.2026", "--today needs")]
    public void Command_WithoutWhatItNeeds_IsAUsageError(string arguments, string message)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.AreEqual(VisualCli.UsageError, VisualCli.Run(arguments.Split(' '), output, error, Path.GetTempPath(), TimeProvider.System));
        StringAssert.Contains(error.ToString(), message);
    }

    // The two tools share a file and no code.
    private static void VisualTrendOfDashboard(string file)
    {
        var trend = global::PowerSharp.Reports.VisualTrend.Read(file);
        Assert.AreEqual(new global::PowerSharp.Reports.VisualDrop(Page, "truth", 0.9, 0.98, 2), trend.Drops.Single());
    }

    private static VisualHistory Nights(params double[] scores)
    {
        var history = new VisualHistory(VisualHistory.CurrentSchema, []);
        for (int day = 0; day < scores.Length; day++)
        {
            (history, _) = Trends.Add(history, [Results(scores[day])], s_first.AddDays(day));
        }

        return history;
    }

    private static VisualResults Results(double ssim)
    {
        var metrics = new ImageComparison(ssim, PixelMetrics.Compute(new RgbaImage(1, 1), new RgbaImage(1, 1)));
        return new VisualResults
        {
            RendererVersion = "1.0.0",
            RendererBuild = "abc",
            SubsetFailures = [],
            Pages =
            [
                new PageResult { Page = Page, Settings = VisualSettings.Default, Failed = false, Baselines = [new BaselineResult { Kind = "truth", Failed = false, Metrics = metrics }, new BaselineResult { Kind = "regression", Failed = false }] },
            ],
        };
    }
}
