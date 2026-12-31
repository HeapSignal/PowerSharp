// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Gives every series of a chart an index and an order of its own (SR-CHM-035, FR-CHM-041): the first series that has a value keeps it. A later one gets the smallest index that no series has, or the largest order plus one, in
/// the order of the file. A series without an order stands behind the series before it in the file.
/// </summary>
internal static class SeriesIndexRepair
{
    /// <summary>Repairs the series of a plot area that was read, with PS1603 for each change.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area.</param>
    public static void Repair(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        DataSeries[] all = [.. plotArea.GroupList.SelectMany(static group => group.SeriesList)];
        var declared = new HashSet<int>(all.Select(static series => series.Index)) { SeriesReader.Missing };
        var indices = new HashSet<int> { SeriesReader.Missing };
        PlaceMissingOrders(content, all);
        long largest = all.Length == 0 ? 0 : all.Max(static series => (long)series.Order);
        var orders = new HashSet<int> { SeriesReader.Missing };
        int next = 0;
        for (int i = 0; i < all.Length; i++)
        {
            DataSeries series = all[i];
            if (!indices.Add(series.Index))
            {
                while (!declared.Add(next))
                {
                    next++;
                }

                series.SetIndex(next);
                _ = indices.Add(next);
                Report(content, i, "c:idx");
            }

            if (!orders.Add(series.Order))
            {
                // Past the largest number the smallest free one is as good.
                largest = largest < int.MaxValue ? largest + 1 : FindFree(orders);
                series.Order = (int)largest;
                _ = orders.Add(series.Order);
                Report(content, i, "c:order");
            }
        }
    }

    // A series without c:order stands where the file has it: behind the series before it. The orders of those that follow move up when they leave it no room.
    private static void PlaceMissingOrders(ChartReadContext content, DataSeries[] all)
    {
        int first = Array.FindIndex(all, static series => series.Order == SeriesReader.Missing);
        if (first < 0 || all.Max(static series => (long)series.Order) + all.Length > int.MaxValue)
        {
            return;
        }

        // The declared orders give the sequence; each missing one is put behind the series before it in the file.
        List<int> sequence = [.. Enumerable.Range(0, all.Length).Where(i => all[i].Order != SeriesReader.Missing).OrderBy(i => all[i].Order)];
        for (int i = first; i < all.Length; i++)
        {
            if (all[i].Order == SeriesReader.Missing)
            {
                sequence.Insert(i == 0 ? 0 : sequence.IndexOf(i - 1) + 1, i);
            }
        }

        int last = SeriesReader.Missing;
        int lastDeclared = SeriesReader.Missing;
        foreach (int i in sequence)
        {
            // Two series of one order stay as they are: the repair of duplicates follows.
            int declared = all[i].Order;
            bool isDuplicate = declared != SeriesReader.Missing && declared == lastDeclared;
            lastDeclared = declared == SeriesReader.Missing ? lastDeclared : declared;
            int order = isDuplicate ? last : Math.Max(declared, last + 1);
            if (order != declared)
            {
                all[i].Order = order;
                Report(content, i, "c:order");
            }

            last = order;
        }
    }

    private static int FindFree(HashSet<int> orders)
    {
        int free = 0;
        while (orders.Contains(free))
        {
            free++;
        }

        return free;
    }

    private static void Report(ChartReadContext content, int position, string element)
    {
        content.Report(ChartDiagnostics.DuplicateSeriesIndex, string.Create(CultureInfo.InvariantCulture, $"{PlotAreaReader.Path}/*/c:ser[{position + 1}]/{element}"));
    }
}
