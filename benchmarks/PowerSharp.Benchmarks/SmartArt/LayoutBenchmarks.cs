// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Text;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>
/// Times the layout of a diagram with its text against NFR-SMA-003 (T18.29.01) on one thread: under 25 ms for 50 nodes, and under 150 ms for an organization chart of 500. The fonts are those of the computer.
/// </summary>
public static class LayoutBenchmarks
{
    /// <summary>The number of nodes of a diagram.</summary>
    public const int NodeCount = 50;

    /// <summary>The number of nodes of the organization chart.</summary>
    public const int ChartNodeCount = 500;

    /// <summary>The time budget of a diagram in milliseconds.</summary>
    public const double BudgetMilliseconds = 25;

    /// <summary>The time budget of the organization chart in milliseconds.</summary>
    public const double ChartBudgetMilliseconds = 150;

    /// <summary>Lays a diagram out. The service keeps nothing between two calls.</summary>
    /// <param name="frame">The frame of the diagram.</param>
    /// <param name="service">The layout service, or <see langword="null"/> for the one with the fonts of the computer.</param>
    /// <param name="trace">Whether to record the steps (FR-SMA-283).</param>
    /// <returns>The result.</returns>
    public static SmartArtLayoutResult Layout(DiagramShape frame, ISmartArtLayoutService? service = null, bool trace = false)
    {
        return (service ?? RenderingLayoutServices.Default.SmartArt!).Layout(frame, new SmartArtLayoutRequest { Trace = trace }, CancellationToken.None);
    }

    /// <summary>Measures the layout.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <param name="nodes">The number of nodes, or 0 for that of the budget.</param>
    /// <param name="service">The layout service, or <see langword="null"/> for the one with the fonts of the computer.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Measure(SmartArtLayout layout, int runs = 50, int nodes = 0, ISmartArtLayoutService? service = null)
    {
        bool isChart = layout == SmartArtLayout.OrganizationChart;
        (Presentation presentation, DiagramShape frame) = SmartArtBenchmarkDeck.Create(layout, nodes > 0 ? nodes : isChart ? ChartNodeCount : NodeCount);
        using Presentation owned = presentation;
        (double time, long bytes) = BudgetResult.Best(runs, () => frame, input => _ = Layout(input, service));
        return new BudgetResult("NFR-SMA-003 layout of " + layout, time, bytes, isChart ? ChartBudgetMilliseconds : BudgetMilliseconds, 0);
    }

    /// <summary>
    /// Counts what the searches of a layout allocate after their first two tries (NFR-SMA-007, T18.29.04): a container whose content does not fit is laid out up to twelve times with other scales. The layout is made
    /// twice with the same buffers, and the second one counts, so what a try adds to the buffers, such as the lines of a text in a width that no other had, does not.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="nodes">The number of nodes.</param>
    /// <returns>The number of counted tries and the bytes that they allocated.</returns>
    public static (int Tries, long Bytes) CountSearchAllocations(SmartArtLayout layout, int nodes)
    {
        (Presentation presentation, DiagramShape frame) = SmartArtBenchmarkDeck.Create(layout, nodes);
        using Presentation owned = presentation;
        var counter = new SearchCounter();
        Size2D size = frame.GetLocalToSlideTransform().LocalSize;
        var buffers = new LayoutBuffers();
        Run(null);
        Run(counter.Count);
        return (counter.Tries, counter.Bytes);

        void Run(Action<LayoutItem, int>? searching)
        {
            _ = SmartArtLayoutEngine.Run(
                frame.Diagram, size.Width, size.Height, static () => SharedFonts.Provider, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None, searching: searching, buffers: buffers);
        }
    }

    private sealed class SearchCounter
    {
        // The bytes at the last try of the search in a container, by its depth: one search at a time goes on there.
        private readonly long[] _last = new long[LayoutPass.MaxDepth + 1];

        internal int Tries { get; private set; }

        internal long Bytes { get; private set; }

        internal void Count(LayoutItem container, int number)
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            if (number > 1)
            {
                Tries++;
                Bytes += now - _last[container.Depth];
            }

            _last[container.Depth] = now;
        }
    }
}
