// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Visual;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Charts;

/// <summary>
/// The order of the entries of a legend and of the drawing in PowerPoint's pictures of combinations and stacked charts (T17.09.04): at the bottom in the deck <c>charts-default</c>, at the top in <c>charts-axes</c> and at the
/// right in <c>charts-labels</c>. The decks <c>legend-order</c> and <c>drawing-order</c> have trendlines and series that lie over each other; PowerPoint for macOS drew them (<c>corpus/charts/legend-order/README.md</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-024")]
[Requirement("FR-CHR-071")]
public sealed class LegendOrderVisualTests
{
    // The pictures have 96 pixels for 72 points.
    private const double PixelsPerPoint = 96.0 / 72;

    // How far the red, green and blue of a pixel may be from the color of a series together.
    private const int Tolerance = 24;

    // Entries whose tops are nearer than this are in one row, in points.
    private const double RowTolerance = 6;

    private static readonly string[] s_solids = ["3D", "Cylinder", "Cone", "Pyramid"];

    public TestContext TestContext { get; set; } = null!;

    // The key of each entry has the color of PowerPoint's key at the same place, and no other key of the legend has it.
    [TestMethod]
    [DataRow("charts-default")]
    [DataRow("charts-axes")]
    [DataRow("charts-labels")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void TheEntries_StandInTheOrderOfPowerPoint(string deckName)
    {
        using Presentation deck = PowerPointRenders.Deck(deckName);
        int compared = 0;
        List<string> faults = [];
        foreach (ChartCorpusSlide slide in Find(deck, deckName))
        {
            (ChartShape frame, LegendEntryLayout[] entries) = GetEntries(deck, slide);
            RgbaImage expected = PowerPointRenders.Reference(deckName, slide.Slide);
            RgbaImage actual = PowerPointRenders.Render(deck.Slides[slide.Slide - 1]);
            (int R, int G, int B)?[] theirs = [.. entries.Select(entry => GetInk(expected, frame, entry.KeyBounds))];
            (int R, int G, int B)?[] ours = [.. entries.Select(entry => GetInk(actual, frame, entry.KeyBounds))];
            for (int i = 0; i < entries.Length; i++)
            {
                // The lines of stock charts have no key.
                if (ours[i] is not { } own || theirs[i] is not { } other)
                {
                    if (ours[i] is not null || theirs[i] is not null)
                    {
                        faults.Add($"{slide}: only one picture has a key of entry {i}");
                    }

                    continue;
                }

                // The thin cross of a marker has no pixel of its full color, only mixtures with the white behind it: PowerPoint draws the key of Close on slide 61 with (156, 120, 189) at most.
                bool isThin = IsThin(expected, frame, entries[i].KeyBounds) && IsThin(actual, frame, entries[i].KeyBounds);
                int nearest = Enumerable.Range(0, entries.Length).Where(index => ours[index] is not null).MinBy(index => Difference(ours[index]!.Value, other, isThin));
                if (Difference(ours[nearest]!.Value, other, isThin) < Difference(own, other, isThin))
                {
                    faults.Add($"{slide}: PowerPoint has entry {nearest} at the place of entry {i} ({entries[i].Text.Text})");
                }

                compared++;
            }
        }

        TestContext.WriteLine($"{compared} keys");
        Assert.IsEmpty(faults, string.Join('\n', faults));
        Assert.IsGreaterThan(60, compared);
    }

    // A series that lies over another one in only one of the pictures leaves places whose surroundings have the one color here and the other color there. Edges that are a pixel apart do not.
    [TestMethod]
    [DataRow("charts-default")]
    [DataRow("charts-axes")]
    [DataRow("charts-labels")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void TheSeries_CoverEachOtherAsInPowerPoint(string deckName)
    {
        using Presentation deck = PowerPointRenders.Deck(deckName);
        int charts = 0;
        List<string> faults = [];
        // The faces of a solid have shades of their own.
        foreach (ChartCorpusSlide slide in Find(deck, deckName).Where(static slide => !s_solids.Any(solid => slide.Type.Contains(solid, StringComparison.Ordinal))))
        {
            (ChartShape frame, LegendEntryLayout[] entries) = GetEntries(deck, slide);
            RgbaImage expected = PowerPointRenders.Reference(deckName, slide.Slide);
            RgbaImage actual = PowerPointRenders.Render(deck.Slides[slide.Slide - 1]);
            (int R, int G, int B)[] colors = [.. entries.Select(entry => GetInk(actual, frame, entry.KeyBounds)).Where(static color => color is not null).Select(static color => color!.Value).Distinct()];
            if (colors.Length < 2)
            {
                continue;
            }

            charts++;
            int[] theirs = Classify(expected, colors);
            int[] ours = Classify(actual, colors);
            int[] swapped = FindSwapped(ours, theirs, expected.Width);
            string places = string.Join(' ', swapped.Take(12).Select(at => $"({at % expected.Width}, {at / expected.Width}: {ours[at]} for {theirs[at]})"));
            TestContext.WriteLine($"{slide}: {swapped.Length} {places}");
            if (swapped.Length > 0)
            {
                faults.Add($"{slide}: {swapped.Length} pixels have another series in front: {places}");
            }
        }

        Assert.IsEmpty(faults, string.Join('\n', faults));
        Assert.IsGreaterThan(8, charts);
    }

    // Trendlines, combinations and stacked charts with the legend at the right, at the top and at the bottom: the texts in the order in which they are read.
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void TheEntriesOfTheOrderDeck_AreReadAsInPowerPoint()
    {
        using Presentation deck = PowerPointRenders.Deck("legend-order");
        int compared = 0;
        List<string> faults = [];
        foreach (JsonElement item in Cases("legend-order"))
        {
            LegendLayout legend = GetFrame(deck, item).GetActualLayout().Legend!;
            string[] ours = [.. legend.Entries.OrderBy(static entry => Math.Round(entry.Bounds.Y.ToPoints() / RowTolerance)).ThenBy(static entry => entry.Bounds.X.ToPoints()).Select(static entry => entry.Text.Text)];
            // Where PowerPoint for Windows was measured with another order than PowerPoint for macOS, "ours" is that of Windows.
            string[] theirs = [.. item.GetProperty(item.TryGetProperty("ours", out _) ? "ours" : "entries").EnumerateArray().Select(static entry => entry.GetString()!)];
            if (!ours.SequenceEqual(theirs))
            {
                faults.Add($"{item.GetProperty("id").GetString()}: {string.Join(' ', ours)} instead of {string.Join(' ', theirs)}");
            }

            compared++;
        }

        Assert.IsEmpty(faults, string.Join('\n', faults));
        Assert.AreEqual(36, compared);
    }

    // Places where several series, error bars, trendlines, drop lines or axes meet: the color that is in front.
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void TheDrawingOrder_IsThatOfPowerPoint()
    {
        using Presentation deck = PowerPointRenders.Deck("drawing-order");
        int compared = 0;
        List<string> faults = [];
        foreach (JsonElement item in Cases("drawing-order"))
        {
            int slide = item.GetProperty("slide").GetInt32();
            RgbaImage expected = PowerPointRenders.Reference("drawing-order", slide);
            RgbaImage actual = PowerPointRenders.Render(deck.Slides[slide - 1]);
            foreach (JsonElement place in item.GetProperty("places").EnumerateArray())
            {
                (int x, int y) = (ToPixel(place.GetProperty("x").GetDouble()), ToPixel(place.GetProperty("y").GetDouble()));
                (int, int, int) theirs = Color(place.GetProperty("color"));

                // "ours" is what PowerSharp has in front where it follows PowerPoint for Windows, or where only PowerPoint for macOS was measured and the spec leaves the question open.
                (int, int, int) front = place.TryGetProperty("ours", out JsonElement own) ? Color(own) : theirs;
                Assert.IsLessThanOrEqualTo(Tolerance, Distance(theirs, Pixel(expected, x, y)), $"The manifest and the picture differ: {item}");
                if (Distance(front, Pixel(actual, x, y)) > Tolerance)
                {
                    faults.Add($"{item.GetProperty("id").GetString()} ({x}, {y}): {Pixel(actual, x, y)} instead of {front}");
                }

                compared++;
            }
        }

        Assert.IsEmpty(faults, string.Join('\n', faults));
        Assert.IsGreaterThanOrEqualTo(20, compared);
    }

    // The measure of the test of the series finds a line that goes behind a column.
    [TestMethod]
    public void FindSwapped_ALineBehindAColumn_IsFound()
    {
        const int Width = 20;
        int[] over = [.. Enumerable.Range(0, Width * Width).Select(static i => i / Width is >= 8 and < 11 ? 1 : i % Width < 10 ? 0 : -1)];
        int[] behind = [.. Enumerable.Range(0, Width * Width).Select(static i => i % Width < 10 ? 0 : i / Width is >= 8 and < 11 ? 1 : -1)];
        int[] shifted = [.. Enumerable.Range(0, Width * Width).Select(static i => i / Width is >= 9 and < 12 ? 1 : i % Width < 10 ? 0 : -1)];

        Assert.IsNotEmpty(FindSwapped(over, behind, Width));
        Assert.IsNotEmpty(FindSwapped(behind, over, Width));
        Assert.IsEmpty(FindSwapped(over, over, Width));
        Assert.IsEmpty(FindSwapped(over, shifted, Width));
    }

    private static IEnumerable<JsonElement> Cases(string deckName)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "charts", "legend-order", "manifest.json")));
        return [.. manifest.RootElement.GetProperty("cases").EnumerateArray().Where(item => item.GetProperty("deck").GetString() == deckName).Select(static item => item.Clone())];
    }

    private static ChartShape GetFrame(Presentation deck, JsonElement item)
    {
        return deck.Slides[item.GetProperty("slide").GetInt32() - 1].Shapes.Shapes.OfType<ChartShape>().Single();
    }

    private static (int R, int G, int B) Color(JsonElement value)
    {
        int color = int.Parse(value.GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (color >> 16, (color >> 8) & 255, color & 255);
    }

    private static (int R, int G, int B) Pixel(RgbaImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.Pixels.AsSpan(4 * ((y * image.Width) + x), 3);
        return (pixel[0], pixel[1], pixel[2]);
    }

    private static IEnumerable<ChartCorpusSlide> Find(Presentation deck, string deckName)
    {
        return ChartCorpus.Slides.Where(slide => slide.Deck == deckName && GetFrame(deck, slide).Chart is { Legend: not null } chart && chart.PlotArea.Groups.Count > 0 && (chart.PlotArea.Groups.Count > 1 || IsStacked(chart.PlotArea.Groups[0])));
    }

    private static bool IsStacked(ChartGroup group)
    {
        return group switch
        {
            BarChartGroup bars => bars.Grouping is BarGrouping.Stacked or BarGrouping.PercentStacked,
            LineChartGroup lines => lines.Grouping != LineGrouping.Standard,
            AreaChartGroup areas => areas.Grouping != LineGrouping.Standard,
            _ => false,
        };
    }

    private static ChartShape GetFrame(Presentation deck, ChartCorpusSlide slide)
    {
        return deck.Slides[slide.Slide - 1].Shapes.Shapes.OfType<ChartShape>().Single();
    }

    private static (ChartShape Frame, LegendEntryLayout[] Entries) GetEntries(Presentation deck, ChartCorpusSlide slide)
    {
        ChartShape frame = GetFrame(deck, slide);
        return (frame, [.. frame.GetActualLayout().Legend!.Entries]);
    }

    // The color that has the most of the pixels in the middle of a key that are not white.
    private static (int R, int G, int B)? GetInk(RgbaImage image, ChartShape frame, ChartBox key)
    {
        Dictionary<(int R, int G, int B), int> counts = CountInk(image, frame, key, out _);
        return counts.Count == 0 ? null : counts.MaxBy(static count => count.Value).Key;
    }

    // Less than a third of the key has its most frequent color.
    private static bool IsThin(RgbaImage image, ChartShape frame, ChartBox key)
    {
        Dictionary<(int R, int G, int B), int> counts = CountInk(image, frame, key, out int pixels);
        return counts.Count > 0 && 3 * counts.Values.Max() < pixels;
    }

    private static int Difference((int R, int G, int B) a, (int R, int G, int B) b, bool isThin)
    {
        return isThin ? Distance(WithoutWhite(a), WithoutWhite(b)) : Distance(a, b);
    }

    // The strongest color that gives this one when it is mixed with white.
    private static (int R, int G, int B) WithoutWhite((int R, int G, int B) color)
    {
        int most = Math.Max(1, 255 - Math.Min(color.R, Math.Min(color.G, color.B)));
        return (255 - ((255 - color.R) * 255 / most), 255 - ((255 - color.G) * 255 / most), 255 - ((255 - color.B) * 255 / most));
    }

    private static Dictionary<(int R, int G, int B), int> CountInk(RgbaImage image, ChartShape frame, ChartBox key, out int pixels)
    {
        var counts = new Dictionary<(int R, int G, int B), int>();
        Rect2D bounds = frame.GetSlideBounds(BoundsKind.Frame);
        int left = ToPixel((bounds.X + key.X).ToPoints());
        int right = ToPixel((bounds.X + key.X + key.Width).ToPoints());
        int top = ToPixel((bounds.Y + key.Y).ToPoints());
        int bottom = ToPixel((bounds.Y + key.Y + key.Height).ToPoints());
        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                ReadOnlySpan<byte> pixel = image.Pixels.AsSpan(4 * ((y * image.Width) + x), 3);
                (int, int, int) color = (pixel[0], pixel[1], pixel[2]);
                if (Distance(color, (255, 255, 255)) > 3 * Tolerance)
                {
                    counts[color] = counts.GetValueOrDefault(color) + 1;
                }
            }
        }

        pixels = (bottom - top + 1) * (right - left + 1);
        return counts;
    }

    private static int ToPixel(double points)
    {
        return (int)Math.Round(points * PixelsPerPoint);
    }

    private static int Distance((int R, int G, int B) a, (int R, int G, int B) b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    // The number of the color of each pixel, or -1.
    private static int[] Classify(RgbaImage image, (int R, int G, int B)[] colors)
    {
        int[] classes = new int[image.Width * image.Height];
        for (int i = 0; i < classes.Length; i++)
        {
            (int, int, int) color = (image.Pixels[4 * i], image.Pixels[(4 * i) + 1], image.Pixels[(4 * i) + 2]);
            classes[i] = Array.FindIndex(colors, other => Distance(other, color) <= Tolerance);
        }

        return classes;
    }

    private static int[] FindSwapped(int[] ours, int[] theirs, int width)
    {
        List<int> found = [];
        for (int i = (2 * width) + 2; i < ours.Length - (2 * width) - 2; i++)
        {
            // PowerPoint puts a marker up to two pixels from its exact place, so the one picture has nothing of the series that near, where the other one has nothing else around.
            if (ours[i] >= 0 && theirs[i] >= 0 && ours[i] != theirs[i]
                && ((!HasNear(theirs, i, ours[i], 2) && !HasNear(ours, i, theirs[i], 1)) || (!HasNear(ours, i, theirs[i], 2) && !HasNear(theirs, i, ours[i], 1))))
            {
                found.Add(i);
            }
        }

        return [.. found];

        bool HasNear(int[] classes, int at, int value, int distance)
        {
            for (int row = -distance; row <= distance; row++)
            {
                if (classes.AsSpan(at + (row * width) - distance, (2 * distance) + 1).Contains(value))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
