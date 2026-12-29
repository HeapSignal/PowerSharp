using System.Text.Json;
using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the flaky rate of a week (T36.12.03) and of the visual trend on the dashboard (T36.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FlakyRateTests
{
    private static readonly DateOnly s_today = new(2026, 12, 28);

    private static readonly DashboardOptions s_options = new("Nightly dashboard", "77", "abc123", null, DashboardOptions.DefaultMaxListed);

    [TestMethod]
    [Requirement("FR-TST-464")]
    public void Week_HasSevenDaysAndOneNightForEach()
    {
        FlakyNight[] before =
        [
            new(s_today.AddDays(-7), 100, 100),
            new(s_today.AddDays(-1), 1, 1000),
            new(s_today.AddDays(-6), 2, 3000),
            new(s_today, 50, 50),
        ];

        var week = FlakyRate.Add(before, new FlakyNight(s_today, 1, 4000));

        CollectionAssert.AreEqual(new[] { s_today.AddDays(-6), s_today.AddDays(-1), s_today }, week.Nights.Select(static night => night.Date).ToArray());
        Assert.AreEqual(4.0 / 8000, week.Rate, 1e-12);
        Assert.IsFalse(week.IsAboveLimit);
        StringAssert.Contains(week.Describe(), "0.050% (4 flaky tests in 8000 test executions of 3 nights); within the limit");
    }

    [TestMethod]
    [Requirement("NFR-TST-003")]
    [DataRow(1, 1000, false, DisplayName = "0.1% is allowed")]
    [DataRow(2, 1999, true, DisplayName = "more is not")]
    [DataRow(0, 0, false, DisplayName = "no test ran")]
    public void Limit_IsATenthOfAPercent(int flaky, int executions, bool isAbove)
    {
        Assert.AreEqual(isAbove, FlakyRate.Add([], new FlakyNight(s_today, flaky, executions)).IsAboveLimit);
    }

    // The nights go from dashboard to dashboard, and the alert is about the week: a bad night in a good week is none.
    [TestMethod]
    [Requirement("FR-TST-464")]
    [Requirement("NFR-TST-003")]
    public void Dashboards_HandTheNightsOn_AndTheWeekDecidesAboutTheAlert()
    {
        using TestTempDirectory temp = new();
        Dashboard good = Night(temp, "a", 9999, 0, PreviousDashboard.Empty, s_today.AddDays(-1));
        Dashboard bad = Night(temp, "b", 1998, 4, Next(temp, good), s_today);

        Assert.IsGreaterThan(Dashboard.FlakyRateLimit, bad.FlakyRate);
        Assert.AreEqual(4.0 / (9999 + 2006), bad.Week!.Rate, 1e-12);
        Assert.IsFalse(bad.Regressions.Any(static regression => regression.Key == "flaky-rate"));

        Dashboard worse = Night(temp, "c", 1998, 40, Next(temp, bad), s_today.AddDays(1));

        Regression alert = worse.Regressions.Single(static regression => regression.Key == "flaky-rate");
        StringAssert.Contains(alert.Lines[0], "of 3 nights); above the limit of 0.1%");
        StringAssert.Contains(DashboardRender.RenderMarkdown(worse), "Flaky rate of the last 7 days");
        StringAssert.Contains(DashboardRender.RenderHtml(worse), "<p class=\"bad\">Flaky rate of the last 7 days");
    }

    [TestMethod]
    [Requirement("FR-TST-150")]
    public void VisualTrend_IsShownAndOpensOneIssue()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("trend.json", """
            { "schema": "powersharp-visual-trend/1", "compared": 12, "alerts": [ { "page": "team/deck#slide-2", "baseline": "truth", "ssim": 0.95, "median": 0.97125, "days": 6 } ] }
            """);

        Dashboard dashboard = Night(temp, "a", 10, 0, PreviousDashboard.Empty, s_today, VisualTrend.Read(file));

        Regression regression = dashboard.Regressions.Single();
        Assert.AreEqual("visual-trend", regression.Key);
        const string Row = "0.9500 | 0.9713 | 6 |";
        StringAssert.Contains(string.Join('\n', regression.Lines), Row);
        StringAssert.Contains(DashboardRender.RenderMarkdown(dashboard), Row);
        StringAssert.Contains(DashboardRender.RenderHtml(dashboard), "<td>0.9500</td><td>0.9713</td><td>6</td>");
        Assert.AreEqual(0, Night(temp, "b", 10, 0, PreviousDashboard.Empty, s_today, new VisualTrend(12, [])).Regressions.Count);
        Assert.ThrowsExactly<DashboardInputException>(() => VisualTrend.Read(temp.WriteAllText("other.json", "{}")));
    }

    private static PreviousDashboard Next(TestTempDirectory temp, Dashboard dashboard)
    {
        return PreviousDashboard.Read(temp.WriteAllText("dashboard.json", DashboardJson.Render(dashboard)));
    }

    private static Dashboard Night(TestTempDirectory temp, string name, int passed, int flaky, PreviousDashboard previous, DateOnly day, VisualTrend? trend = null)
    {
        string tests = string.Join(',', Enumerable.Range(0, flaky).Select(static i => $$"""{"suite":"S","test":"S.T{{i}}","outcome":"flaky","attempts":["failed","passed"]}"""));
        string json = $$"""{"schema":"powersharp-test-outcomes/1","run":{"attempts":2},"summary":{"total":{{passed + flaky}},"passed":{{passed}},"failed":0,"flaky":{{flaky}},"skipped":0},"tests":[{{tests}}]}""";
        _ = temp.WriteAllText(Path.Combine(name, "test-results-linux-x64", "outcomes.json"), json);
        return Dashboard.Create(s_options, OutcomesReader.ReadAll([temp.GetPath(name)]), [], null, previous, day, trend);
    }
}
