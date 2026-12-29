// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Shapes;

/// <summary>Every preset shape at the four sizes of TR-SHP-001, filled and stroked (T09.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SHP-008")]
public sealed class PresetReferenceTests
{
    internal static readonly VisualFixture Fixture = new("presets", "Shapes", CreateDeck, 0.98) { Scope = ScoreScope.Shape, Margin = 8, HasExpectedPictures = false };

    // 914,400 EMU are 72 points.
    private static readonly (string Name, double Width, double Height)[] s_sizes = [("square", 72, 72), ("wide", 216, 72), ("high", 72, 216), ("without width", 0, 72)];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Presets_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    public void TheDeck_HasEveryPresetAtEverySize()
    {
        using Presentation deck = Fixture.Load();
        string[] names = [.. Enumerable.Range(1, deck.Slides.Count).SelectMany(page => VisualFixture.Shapes(deck, page)).Select(static shape => shape.Name)];

        CollectionAssert.AreEquivalent(Presets().SelectMany(static preset => s_sizes.Select(size => $"{preset} {size.Name}")).ToArray(), names);
    }

    private static IEnumerable<PresetShape> Presets()
    {
        return Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown);
    }

    // Two presets in a row and two rows on a slide: the high shape beside the other three.
    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide? slide = null;
        int index = 0;
        foreach (PresetShape preset in Presets())
        {
            if (index % 4 == 0)
            {
                slide = AddSlide(deck);
            }

            double x = 28 + (index % 2 * 470);
            double y = 26 + (index % 4 / 2 * 262);
            index++;
            AddLabel(slide!, x, y - 18, 200, preset.ToString());
            foreach (((string name, double width, double height), int place) in s_sizes.Select(static (size, place) => (size, place)))
            {
                (double left, double top) = place switch { 0 => (x, y + 6), 1 => (x + 100, y + 6), 2 => (x + 344, y + 6), _ => (x + 40, y + 130) };
                VectorShape shape = AddShape(slide!, $"{preset} {name}", preset, left, top, width, height, Orange);
                shape.Format.Line = Line(1.5);
            }
        }

        return deck;
    }
}
