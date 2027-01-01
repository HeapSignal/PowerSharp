// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Every effect, every pair and some triples of effects on one shape with a line (T10.10.06): whether they compose in the order of PowerPoint.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-FMT-008")]
[Requirement("RR-FMT-032")]
[Requirement("FR-FMT-133")]
public sealed class EffectCompositionStudy
{
    internal static readonly VisualFixture Fixture = new("effect-combinations", "Formatting", CreateDeck, 0.95) { Scope = ScoreScope.Shape, Margin = 26, HasExpectedPictures = false };

    private static readonly (string Name, EffectList List)[] s_single =
    [
        ("blur", new EffectList(Blur: new Blur(Length.FromPoints(5)))),
        ("overlay", new EffectList(FillOverlay: new FillOverlay(Fill.Solid(Rgb(0xF0, 0xC0, 0x40)), BlendMode.Multiply))),
        ("glow", new EffectList(Glow: new Glow(Rgb(0xE0, 0x40, 0x40).WithAlpha(Ratio.FromPercent(70)), Length.FromPoints(9)))),
        ("inner", new EffectList(InnerShadow: new InnerShadow(Rgb(0x10, 0x10, 0x30).WithAlpha(Ratio.FromPercent(80)), Length.FromPoints(6), Length.FromPoints(8), Angle.FromDegrees(45)))),
        ("outer", new EffectList(OuterShadow: new OuterShadow(
            Rgb(0x20, 0x60, 0x30).WithAlpha(Ratio.FromPercent(70)), Length.FromPoints(4), Length.FromPoints(12), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, false))),
        ("reflection", new EffectList(Reflection: Reflection.Default with
        {
            BlurRadius = Length.FromPoints(0.5),
            StartOpacity = Ratio.FromPercent(60),
            EndOpacity = Ratio.Zero,
            EndPosition = Ratio.FromPercent(70),
            Distance = Length.FromPoints(2),
            Direction = Angle.FromDegrees(90),
            ScaleY = Ratio.FromPercent(-100),
            Alignment = RectAlignment.BottomLeft,
            RotateWithShape = false,
        })),
        ("soft", new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(7)))),
    ];

    // PowerPoint drew the pictures this many times as large and they were averaged. Its soft edge and the blurs depend on the size in pixels, so an order is judged on pictures made the same way.
    private const int Finer = 6;

    private static readonly string[] s_triples = ["glow outer reflection", "inner outer glow", "overlay inner soft", "soft outer reflection", "soft glow outer", "blur outer reflection", "overlay outer glow", "inner soft glow"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Combinations_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>
    /// Draws every shape again with two neighbouring effects swapped, one swap at a time, and compares both orders with PowerPoint. A pair is compared on its own shape and on the triples in which
    /// nothing is between the two.
    /// </summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void OtherOrders_AreNotCloserToPowerPoint()
    {
        var effects = Combinations().ToDictionary(static item => item.Name, static item => item.List);
        var usual = effects.Keys.ToDictionary(static name => name, static name => EffectOrderProbe.Usual.Where(name.Split(' ').Contains).ToArray());
        using Presentation deck = Fixture.Load();
        IReadOnlyList<(int Page, RgbaImage Expected, RgbaImage Actual)> pages = Fixture.PowerPointPages(deck);
        Dictionary<string, double> own = Get((page, copy) => Average(ReferenceRun.Render(copy.Slides[page.Page - 1], new RenderOptions(), page.Expected.Width * Finer, page.Expected.Height * Finer)));

        // The probe draws the usual order as the library does.
        Dictionary<string, double> same = Get((page, copy) => Average(new EffectOrderProbe(usual, effects).Render(copy, page.Page, page.Expected.Width * Finer)));
        Assert.IsEmpty(own.Where(item => Math.Abs(item.Value - same[item.Key]) > 1e-3).Select(item => $"{item.Key} {item.Value:F4} {same[item.Key]:F4}"));

        var results = new List<(string Pair, double Own, double Swapped)>();
        for (int first = 0; first < 2; first++)
        {
            int at = first;
            var swapped = usual.ToDictionary(static item => item.Key, item => item.Value.Length > at + 1 ? [.. item.Value[..at], item.Value[at + 1], item.Value[at], .. item.Value[(at + 2)..]] : item.Value);
            Dictionary<string, double> scores = Get((page, copy) => Average(new EffectOrderProbe(swapped, effects).Render(copy, page.Page, page.Expected.Width * Finer)));
            results.AddRange(usual.Where(item => item.Value.Length > at + 1).Select(item => ($"{item.Value[at]}, {item.Value[at + 1]}", own[item.Key], scores[item.Key])));
        }

        (string Pair, int Count, (double Median, double Lowest) Own, (double Median, double Lowest) Swapped)[] lines = results.GroupBy(static item => item.Pair).Select(static group => (
            Pair: group.Key,
            Count: group.Count(),
            Own: (Median: Median(group.Select(static item => item.Own)), Lowest: group.Min(static item => item.Own)),
            Swapped: (Median: Median(group.Select(static item => item.Swapped)), Lowest: group.Min(static item => item.Swapped)))).OrderBy(static line => line.Swapped.Median - line.Own.Median).ToArray();
        string table = string.Join('\n', lines.Select(static line => $"| {line.Pair} | {line.Count} | {line.Own.Median:F4} | {line.Own.Lowest:F4} | {line.Swapped.Median:F4} | {line.Swapped.Lowest:F4} |"));
        TestContext.WriteLine("| Pair | Shapes | Median | Lowest | Median swapped | Lowest swapped |\n" + table);
        Assert.HasCount(21, lines);

        // Four pairs give nearly the same picture in both orders; their scores are within 0.0015 of each other.
        Assert.IsEmpty(lines.Where(static line => line.Swapped.Median > line.Own.Median + 0.002).Select(static line => line.Pair), table);

        Dictionary<string, double> Get(Func<(int Page, RgbaImage Expected, RgbaImage Actual), Presentation, RgbaImage> draw)
        {
            using Presentation copy = Fixture.Load();
            return pages.SelectMany(page => Fixture.Compare(deck, page.Page, page.Expected, draw(page, copy))).ToDictionary(static score => score.Name[(score.Name.IndexOf(", ", StringComparison.Ordinal) + 2)..], static score => score.Ssim);
        }

        static RgbaImage Average(RgbaImage image)
        {
            byte[] pixels = new byte[image.Width / Finer * (image.Height / Finer) * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i / 4 % (image.Width / Finer) * Finer;
                int y = i / 4 / (image.Width / Finer) * Finer;
                int sum = Finer * Finer / 2;
                for (int j = 0; j < Finer * Finer; j++)
                {
                    sum += image.Pixels[((((y + (j / Finer)) * image.Width) + x + (j % Finer)) * 4) + (i % 4)];
                }

                pixels[i] = (byte)(sum / (Finer * Finer));
            }

            return new RgbaImage(image.Width / Finer, image.Height / Finer, pixels);
        }

        static double Median(IEnumerable<double> values)
        {
            double[] sorted = [.. values.Order()];
            return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
        }
    }

    /// <summary>The deck has 7 effects, their 21 pairs and the triples.</summary>
    [TestMethod]
    public void TheDeck_HasEveryPair()
    {
        using Presentation deck = Fixture.Load();
        int count = Enumerable.Range(1, deck.Slides.Count).Sum(page => VisualFixture.Shapes(deck, page).Count());

        Assert.AreEqual(7 + 21 + s_triples.Length, count);
        Assert.HasCount(count, Combinations().Select(static item => item.Name).Distinct());
    }

    private static IEnumerable<(string Name, EffectList List)> Combinations()
    {
        foreach ((string Name, EffectList List) item in s_single)
        {
            yield return item;
        }

        for (int i = 0; i < s_single.Length; i++)
        {
            for (int j = i + 1; j < s_single.Length; j++)
            {
                yield return (s_single[i].Name + " " + s_single[j].Name, Merge(s_single[i].List, s_single[j].List));
            }
        }

        foreach (string triple in s_triples)
        {
            yield return (triple, triple.Split(' ').Select(static name => s_single.Single(item => item.Name == name).List).Aggregate(Merge));
        }
    }

    private static EffectList Merge(EffectList a, EffectList b)
    {
        return new EffectList(a.Blur ?? b.Blur, a.FillOverlay ?? b.FillOverlay, a.Glow ?? b.Glow, a.InnerShadow ?? b.InnerShadow, a.OuterShadow ?? b.OuterShadow, null, a.Reflection ?? b.Reflection, a.SoftEdge ?? b.SoftEdge);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide? slide = null;
        int index = 0;
        foreach ((string name, EffectList list) in Combinations())
        {
            if (index % 12 == 0)
            {
                slide = AddSlide(deck);
            }

            double x = 60 + (index % 4 * 230);
            double y = 34 + (index % 12 / 4 * 174);
            AddLabel(slide!, x - 20, y - 30, 200, name);
            VectorShape shape = AddShape(slide!, name, PresetShape.RoundRectangle, x, y, 120, 72, Blue);
            shape.Format.Line = Line(4);
            shape.Format.Effects = list;
            index++;
        }

        return deck;
    }
}
