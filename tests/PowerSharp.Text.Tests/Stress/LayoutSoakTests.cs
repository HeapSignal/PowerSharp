// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Layout;
using PowerSharp.Text.Tests.Layout.Snapshots.Fixtures;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Stress;

/// <summary>
/// The text engine under load (T12.24.05): the text of 10,000 slides with one provider, whose caches stay within their bounds (NFR-LYT-009), and eight threads that lay
/// out with one provider for ten minutes, without a failure or another result (TR-LYT-014). The job <c>reliability</c> of the night sets <c>POWERSHARP_RELIABILITY</c>;
/// without it the tests run in a short form. The fonts are those that the tests build.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class LayoutSoakTests
{
    private const int Threads = 8;

    private static readonly bool s_long = string.Equals(Environment.GetEnvironmentVariable("POWERSHARP_RELIABILITY"), "1", StringComparison.Ordinal);

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Every body has its own words, so that the caches get much more than they may keep.</summary>
    [TestMethod]
    [Timeout(1_800_000)]
    [Requirement("NFR-LYT-009")]
    public void TheTextOfManySlides_KeepsTheCachesWithinTheirBounds()
    {
        const int BodiesOfASlide = 6;
        int slides = s_long ? 10_000 : 150;
        var random = new Random(20261228);
        using FontProvider provider = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
        long middle = 0;
        int most = 0;
        for (int slide = 0; slide < slides; slide++)
        {
            for (int body = 0; body < BodiesOfASlide; body++)
            {
                LayoutRunStyle style = Style(body % 2 == 0 ? "Latin" : "Second", size: 10 + (body * 2));
                var input = new TextLayoutInput { TextRectangle = new SizeF(300, 100), Box = NoInsets, Paragraphs = [Paragraph(null, (Words(random, 12), style))] };
                TextLayout layout = TextLayoutEngine.Layout(input, provider);
                foreach (PositionedGlyphRun run in layout.GlyphRuns)
                {
                    foreach (uint glyph in run.Run.GlyphIds)
                    {
                        _ = run.Run.Face.GetOutline(glyph);
                    }
                }
            }

            most = Math.Max(most, provider.Shaping.Count);
            Assert.IsLessThanOrEqualTo(ShapingCache.DefaultMaxEntries, provider.Shaping.Count);
            Assert.IsLessThanOrEqualTo(ShapingCache.DefaultCapacityBytes, provider.Shaping.SizeInBytes);
            Assert.IsLessThanOrEqualTo(OutlineCache.DefaultCapacityBytes, provider.Outlines.SizeInBytes);
            Assert.IsLessThanOrEqualTo(FaceCache.DefaultCapacityBytes, provider.Faces.SizeInBytes);
            if (slide == slides / 2)
            {
                middle = RetainedMemory.Read();
            }
        }

        long grown = RetainedMemory.Read() - middle;
        TestContext.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{slides} slides: at most {most} shaped texts, {provider.Shaping.SizeInBytes} bytes; outlines {provider.Outlines.SizeInBytes}, faces {provider.Faces.SizeInBytes}; {grown} bytes more than in the middle"));
        Assert.IsGreaterThan(0, provider.Outlines.Hits);
        if (s_long)
        {
            // The cache of shaped texts is full, by its entries or by its bytes (one text needs less than a hundredth of them): what is kept does not grow any more.
            Assert.IsTrue(most == ShapingCache.DefaultMaxEntries || provider.Shaping.SizeInBytes > ShapingCache.DefaultCapacityBytes / 100 * 99, "The cache of shaped texts was never full.");
            Assert.IsLessThan(4 * 1024 * 1024, grown);
        }
    }

    [TestMethod]
    [Timeout(1_800_000)]
    [Requirement("TR-LYT-014")]
    public void EightThreadsWithOneProvider_NeverFailAndNeverDiffer()
    {
        TimeSpan duration = s_long ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(1);
        string[] names = [.. LayoutFixtures.All.Keys.Order(StringComparer.Ordinal)];
        string[] expected = [.. names.Select(static name =>
        {
            using FontProvider alone = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
            return DeterminismTests.Hash(TextLayoutEngine.Layout(LayoutFixtures.All[name], alone));
        })];
        using FontProvider shared = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
        string?[] failures = new string?[Threads];
        long[] layouts = new long[Threads];
        using var start = new Barrier(Threads);
        Thread[] threads =
        [
            .. Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
            {
                try
                {
                    var random = new Random(thread);
                    start.SignalAndWait();
                    var clock = Stopwatch.StartNew();
                    while (clock.Elapsed < duration && Array.TrueForAll(failures, static failure => failure is null))
                    {
                        int i = random.Next(names.Length);
                        string actual = DeterminismTests.Hash(TextLayoutEngine.Layout(LayoutFixtures.All[names[i]], shared));
                        if (!string.Equals(expected[i], actual, StringComparison.Ordinal))
                        {
                            failures[thread] = names[i] + " is laid out in another way.";
                        }

                        layouts[thread]++;

                        // Now and then a thread begins with empty caches, while the others use them.
                        if (thread == 0 && layouts[thread] % 500 == 0)
                        {
                            shared.Shaping.Clear();
                            shared.Outlines.Clear();
                        }
                    }
                }
                catch (Exception exception)
                {
                    failures[thread] = exception.ToString();
                }
            })),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{layouts.Sum()} layouts by {Threads} threads in {duration}"));
        Assert.AreEqual(string.Empty, string.Join('\n', failures.OfType<string>()));
        Assert.IsTrue(Array.TrueForAll(layouts, static count => count > 0));
    }

    private static string Words(Random random, int count)
    {
        return string.Join(' ', Enumerable.Range(0, count).Select(_ => string.Concat(Enumerable.Range(0, random.Next(2, 9)).Select(_ => (char)('a' + random.Next(26))))));
    }
}
