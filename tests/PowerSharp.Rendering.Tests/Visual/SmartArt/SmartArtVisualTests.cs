// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual.SmartArt;

/// <summary>
/// Every layout of SmartArt with 1, 3, 7 and 12 nodes beside PowerPoint's pictures (T18.28.01): once as the drawing part of the file has it, once as our layout engine lays it out. The step
/// <c>smartart-corpus</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> makes the decks, whose definitions are Microsoft's and stay out of Git, and the pictures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SMA-006")]
public sealed class SmartArtVisualTests
{
    /// <summary>The most that the fills of a slide may differ, in the units of CIEDE2000.</summary>
    private const double MostFillDifference = 2;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false, DisplayName = "drawing of the file")]
    [DataRow(true, DisplayName = "layout engine")]
    [Timeout(3_600_000, CooperativeCancellation = true)]
    public void EveryLayout_LooksAsInPowerPoint(bool engine)
    {
        using var files = ReferencePictures.Open("smartart-corpus", "smartart-corpus");
        using var run = new ReferenceRun(TestContext, engine ? "visual-smartart-engine" : "visual-smartart-drawing");
        List<string> faults = [];
        foreach (string name in files.Names.Where(static name => name.EndsWith(".pptx", StringComparison.Ordinal)))
        {
            string deckName = name[..^".pptx".Length];
            using var cases = JsonDocument.Parse(files.Read(deckName + ".json")!);
            using var deck = Presentation.Load(files.Read(name)!);
            foreach (JsonElement entry in cases.RootElement.EnumerateArray())
            {
                TestContext.CancellationToken.ThrowIfCancellationRequested();
                int number = entry.GetProperty("slide").GetInt32();
                SmartArtDiagram diagram = deck.Slides[number - 1].Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;
                string layout = entry.GetProperty("layout").GetString()!;
                if (engine && !TryRefresh(diagram, $"{deckName}#{number} {layout}", faults))
                {
                    // Without shapes the slide shows nothing, and that is what its score says.
                    diagram.Load(new SmartArtDrawing([]));
                }

                RgbaImage expected = ExpectedPictures.Decode(files.Read($"{deckName}/slide{number}.png") ?? throw new AssertFailedException($"{deckName} has no picture of slide {number}."));
                RgbaImage actual = run.Compare(deckName, number, [layout[(layout.LastIndexOf('/') + 1)..]], deck.Slides[number - 1], expected);
                double fills = FillDifference(expected, actual);
                if (fills > MostFillDifference)
                {
                    faults.Add($"{deckName}#{number} {layout}: the fills differ by {fills:0.0}");
                }
            }
        }

        TestContext.WriteLine(string.Join('\n', faults));
        run.Finish(SceneThresholds.Load() with { Median = 0.97, FifthPercentile = 0.93 }, TestContext);
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    [TestMethod]
    public void FillDifference_IgnoresThePaperAndTheEdges()
    {
        RgbaImage first = Picture((0x44, 0x72, 0xC4, 255));

        Assert.AreEqual(0, FillDifference(first, first));
        Assert.IsLessThan(1.0, FillDifference(first, Picture((0x45, 0x72, 0xC4, 255))));
        Assert.IsGreaterThan(MostFillDifference, FillDifference(first, Picture((0x60, 0x72, 0xC4, 255))));

        static RgbaImage Picture((byte, byte, byte, byte) fill)
        {
            RgbaImage picture = new(40, 20);
            for (int i = 0; i < 40 * 20; i++)
            {
                picture[i % 40, i / 40] = i % 40 is >= 10 and < 25 ? fill : ((byte)255, (byte)255, (byte)255, (byte)255);
            }

            return picture;
        }
    }

    // Lays the diagram out anew. A layout that the engine cannot evaluate is a fault of its own, so that the others are still compared.
    private bool TryRefresh(SmartArtDiagram diagram, string name, List<string> faults)
    {
        if (diagram.TryRefreshDrawing(new SmartArtLayoutService(), out IReadOnlyList<Diagnostic> diagnostics, TestContext.CancellationToken))
        {
            return true;
        }

        faults.Add($"{name}: no drawing, {string.Join("; ", diagnostics.Select(static diagnostic => $"{diagnostic.Code} {diagnostic.Message}"))}");
        return false;
    }

    // The median difference of the pixels that are inside of a flat color in both pictures and not the paper, which the first pixel shows.
    private static double FillDifference(RgbaImage expected, RgbaImage actual)
    {
        List<double> differences = [];
        for (int y = 1; y < expected.Height - 1; y += 2)
        {
            for (int x = 1; x < expected.Width - 1; x += 2)
            {
                if (expected[x, y] != expected[0, 0] && IsFlat(expected, x, y) && IsFlat(actual, x, y))
                {
                    differences.Add(ColorMetrics.DeltaE2000(Color(expected[x, y]), Color(actual[x, y])));
                }
            }
        }

        return differences.Count == 0 ? 0 : PowerSharp.Testing.Visual.Thresholds.Median(differences);

        static bool IsFlat(RgbaImage picture, int x, int y)
        {
            return picture[x - 1, y] == picture[x, y] && picture[x + 1, y] == picture[x, y] && picture[x, y - 1] == picture[x, y] && picture[x, y + 1] == picture[x, y];
        }

        static Rgb24 Color((byte R, byte G, byte B, byte A) pixel)
        {
            return new Rgb24(pixel.R, pixel.G, pixel.B);
        }
    }
}
