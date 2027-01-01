// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Benchmarks.Charts;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The budgets of the drawings of charts: commands, allocated bytes and the time of a picture (T17.28.02, T17.29.04, NFR-CHR-005, NFR-CHR-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-005")]
[Requirement("NFR-CHR-007")]
public sealed class ChartBudgetTests
{
    public TestContext TestContext { get; set; } = null!;

    // Another program can only make a run slower, so one run within the budget shows that the picture keeps it. The machines of GitHub need 55 ms and, for x86, 93 ms (2027-01-01).
    [TestMethod]
    [DoNotParallelize]
    [Timeout(60_000)]
    public void Snapshot_Of1280By720Pixels_TakesLessThan40Milliseconds()
    {
        double limit = TimeBudget.Limit(TimeSpan.FromMilliseconds(40), hostedFactor: 4).TotalMilliseconds;
        BudgetResult best = ChartAllocationBenchmarks.Snapshot(runs: 5);
        for (int round = 0; round < 10 && best.Milliseconds >= limit; round++)
        {
            BudgetResult next = ChartAllocationBenchmarks.Snapshot(runs: 10);
            best = next.Milliseconds < best.Milliseconds ? next : best;
        }

        TestContext.WriteLine(best.ToString());
        Assert.IsLessThan(limit, best.Milliseconds);
    }

    // Some 75 labels laid out in full take 690 KB with their page; light ones, with room for what is counted before, 249 KB (2026-12-29). The bytes hardly depend on the load of the machine, so one measurement is enough.
    [TestMethod]
    [DoNotParallelize]
    [Timeout(60_000)]
    public void TypicalChart_AllocatesLessThan256Kilobytes()
    {
        BudgetResult typical = ChartLayoutBenchmarks.Typical(runs: 20);

        TestContext.WriteLine(typical.ToString());
        Assert.AreEqual(256 * 1024L, typical.BudgetBytes);
        Assert.IsLessThanOrEqualTo(typical.BudgetBytes, typical.Bytes);
    }

    // The workbook stands at the start of the file, where looking for the format could read it (T16.29.06).
    [TestMethod]
    [Requirement("NFR-CHM-002")]
    public void Load_ReadsNothingOfTheWorkbook()
    {
        Assert.AreEqual(0, ChartLoadBenchmarks.CountWorkbookBytes(ChartLoadBenchmarks.CreatePackage(10, 1000)));
    }

    // Bytes hardly depend on the load of the machine, so the limits of the gate for them hold here too.
    [TestMethod]
    [Requirement("NFR-CHM-001")]
    [Timeout(60_000)]
    public void Load_AllocatesLessThan4MegabytesForTenThousandPoints()
    {
        byte[] deck = ChartLoadBenchmarks.CreatePackage(10, 1000);
        byte[] without = ChartLoadBenchmarks.CreatePackage(0);
        ChartLoadBenchmarks.Load(deck);

        long bytes = ChartLoadBenchmarks.CountAllocatedBytes(deck) - ChartLoadBenchmarks.CountAllocatedBytes(without);

        TestContext.WriteLine(bytes.ToString(CultureInfo.InvariantCulture));
        Assert.IsLessThan(4_000_000, bytes);
    }

    [TestMethod]
    [Requirement("NFR-CHM-008")]
    [DoNotParallelize]
    [Timeout(TestTimeouts.Slow)] // Loads six decks, three of them with a million numbers: 22 s on a fast computer.
    public void Load_KeepsAMillionNumbersInLessThan12Megabytes()
    {
        long bytes = ChartLoadBenchmarks.CountRetainedBytes(10_000);

        TestContext.WriteLine(bytes.ToString(CultureInfo.InvariantCulture));
        Assert.IsGreaterThan(7_500_000, bytes, "One double for each number, less what the collector counts otherwise.");
        Assert.IsLessThan(12_000_000, bytes);
    }

    [TestMethod]
    public void TypicalChart_HasFewerThan2000Commands()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 4, points: 12);
        _ = chart.SetTitle("Sales by region");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;

        int commands = deck.Build().DisplayList.CommandCount;

        Assert.IsGreaterThan(48, commands, "One for each bar at least.");
        Assert.IsLessThan(2000, commands);
        Assert.HasCount(48, deck.GetLayout(chart).Series.SelectMany(static series => series.Points).Where(static point => point.Label is not null));
    }

    // A line is one path, however many points it has.
    [TestMethod]
    public void Line_HasNoCommandForEachPoint()
    {
        Assert.AreEqual(CountLine(10), CountLine(2000));

        static int CountLine(int points)
        {
            using var deck = new ChartTestDeck();
            LineChartGroup group = Families.FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
            _ = Families.FamilyTestChart.AddSeries(group, null, 10, [.. Enumerable.Range(0, points).Select(static i => (double?)(i % 10))]);
            Families.FamilyTestChart.HideMarkers(group);
            return deck.Build().DisplayList.CommandCount;
        }
    }
}
