// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Benchmarks.Text;

/// <summary>Measures how the layout of different text bodies scales with threads that share a font provider (T12.24.05, NFR-LYT-010: at least 0.8 x N for N of 8 or less).</summary>
public static class ConcurrencyBenchmarks
{
    /// <summary>The least part of N times the speed of one thread that N threads reach (NFR-LYT-010).</summary>
    public const double Efficiency = 0.8;

    /// <summary>The most threads that NFR-LYT-010 speaks of.</summary>
    public const int MaxThreads = 8;

    private const int BodiesPerThread = 24;

    /// <summary>Lays out bodies with one thread, then with several, each with its own bodies.</summary>
    /// <param name="fonts">The provider that the threads share.</param>
    /// <param name="threads">The number of threads.</param>
    /// <param name="family">The font family.</param>
    /// <param name="rounds">How often a thread lays out its bodies in a run.</param>
    /// <param name="runs">The runs with each number of threads; the fastest counts.</param>
    /// <returns>The throughputs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is below 1.</exception>
    public static ScalingResult Layout(IFontProvider fonts, int threads, string family = "Noto Sans", int rounds = 200, int runs = 5)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(family);
        ArgumentOutOfRangeException.ThrowIfLessThan(threads, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        TextLayoutInput[][] bodies = [.. Enumerable.Range(0, threads).Select(thread => Bodies(family, thread))];

        // The first pass fills the caches and compiles the code.
        _ = Seconds(fonts, bodies, rounds);
        double one = double.MaxValue;
        double all = double.MaxValue;
        for (int run = 0; run < runs; run++)
        {
            one = Math.Min(one, Seconds(fonts, bodies[..1], rounds));
            all = Math.Min(all, Seconds(fonts, bodies, rounds));
        }

        double count = BodiesPerThread * rounds;
        return new ScalingResult(threads, count / one, count * threads / all);
    }

    private static double Seconds(IFontProvider fonts, TextLayoutInput[][] bodies, int rounds)
    {
        using var start = new Barrier(bodies.Length + 1);
        Thread[] threads =
        [
            .. bodies.Select(own => new Thread(() =>
            {
                start.SignalAndWait();
                for (int round = 0; round < rounds; round++)
                {
                    foreach (TextLayoutInput body in own)
                    {
                        _ = TextLayoutEngine.Layout(body, fonts);
                    }
                }
            })),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        start.SignalAndWait();
        long begin = Stopwatch.GetTimestamp();
        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        return Stopwatch.GetElapsedTime(begin).TotalSeconds;
    }

    private static TextLayoutInput[] Bodies(string family, int thread)
    {
        var slot = new FontSlotRequest(family);
        var style = new LayoutRunStyle { Fonts = new FontSlotRequests(slot, slot, slot), SizePt = 18, Language = "en-US" };
        var bodies = new List<TextLayoutInput>(BodiesPerThread);
        for (int i = 0; i < BodiesPerThread; i++)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"Body {i} of thread {thread}: revenue grew in every region this quarter, and the outlook is stable.");
            bodies.Add(new TextLayoutInput
            {
                TextRectangle = new SizeF(600, 100),
                Box = new TextBoxSettings { Autofit = LayoutAutofit.None },
                Paragraphs = [new LayoutParagraph(new LayoutParagraphStyle(), [new LayoutInline.Text(text, style, 0, text.Length)], style, null, 0)],
            });
        }

        return [.. bodies];
    }
}

/// <summary>The result of <see cref="ConcurrencyBenchmarks.Layout"/>.</summary>
/// <param name="Threads">The number of threads.</param>
/// <param name="OneThread">The bodies that one thread lays out in a second.</param>
/// <param name="AllThreads">The bodies that all threads lay out in a second.</param>
public readonly record struct ScalingResult(int Threads, double OneThread, double AllThreads)
{
    /// <summary>Gets how many times faster all threads are than one.</summary>
    public double Factor => AllThreads / OneThread;

    /// <summary>Gets a value indicating whether the threads scale as NFR-LYT-010 asks for.</summary>
    public bool WithinBudget => Factor >= ConcurrencyBenchmarks.Efficiency * Threads;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-LYT-010 layout by {Threads} threads: {AllThreads:0} bodies a second, {Factor:0.00} times those of one thread (budget {ConcurrencyBenchmarks.Efficiency * Threads:0.0}), {(WithinBudget ? "within" : "over")}");
    }
}
