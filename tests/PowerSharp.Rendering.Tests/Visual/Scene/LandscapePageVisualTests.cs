// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// Notes pages and handouts on landscape pages, of slides with 4 : 3, up to the last page of each (T24.26.04). The page that
/// <see cref="DocumentModel.NotesHandoutVisualTests"/> has is a portrait one with slides of 16 : 9, and its handouts show one page.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-012")]
[Requirement("FR-SCN-321")]
[Requirement("FR-SCN-322")]
[Requirement("FR-SCN-323")]
public sealed class LandscapePageVisualTests
{
    private const string Folder = "Scene";

    internal static readonly IReadOnlyList<VisualFixture> Fixtures =
    [
        new("landscape-notes", Folder, CreateDeck, 0.97) { PageKind = "notes", Width = 720 },
        Handout(HandoutKind.One, expected: false),
        Handout(HandoutKind.Two, expected: false),
        Handout(HandoutKind.Three, expected: true),
        Handout(HandoutKind.FourVertical, expected: false),
        Handout(HandoutKind.SixHorizontal, expected: true),
        Handout(HandoutKind.NineHorizontal, expected: false),
    ];

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Every page of every fixture with a committed picture.</summary>
    public static IEnumerable<(string Name, int Page)> Pages => VisualFixture.Entries()
        .Where(static entry => Fixtures.Any(fixture => fixture.Name == entry.Name && fixture.HasExpectedPictures))
        .SelectMany(static entry => Enumerable.Range(1, entry.Pages).Select(page => (entry.Name, page)));

    public static IEnumerable<string> Names => Fixtures.Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Pages_LookAsExpected(string name, int page)
    {
        Fixtures.Single(fixture => fixture.Name == name).AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Names))]
    public void Pages_LookAsInPowerPoint(string name)
    {
        Fixtures.Single(fixture => fixture.Name == name).AssertLooksAsInPowerPoint(TestContext);
    }

    // PowerPoint leaves the frames of the slides out of a PDF file (spec 24, section 6.14).
    private static VisualFixture Handout(HandoutKind kind, bool expected)
    {
        return new VisualFixture("landscape-handout-" + kind, Folder, CreateDeck, 0.97)
        {
            PageKind = "handout",
            Width = 720,
            Layout = new HandoutPageLayout { Kind = kind, FrameSlides = false },
            HasExpectedPictures = expected,
        };
    }

    // Seven slides: more than one page of each handout but that of nine.
    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        deck.SetSlideSize(DeckSize.FromPreset(SlideSizePreset.Screen4x3));
        deck.NotesSize = new Size2D(Length.FromPoints(720), Length.FromPoints(540));
        for (int i = 0; i < 7; i++)
        {
            Slide slide = AddSlide(deck);
            slide.Background.Properties = new BackgroundProperties(Fill.Solid(i % 2 == 0 ? Pale : Rgb(0xF6, 0xEE, 0xE0)));
            _ = AddText(slide, "number", 40, 30, 400, 100, $"Slide {i + 1}", 60, frame: false);
            _ = AddShape(slide, "shape", i % 2 == 0 ? PresetShape.Rectangle : PresetShape.Ellipse, 400, 240, 260, 220, i % 2 == 0 ? Blue : Orange);
            slide.EnsureNotes().Text = i == 0 ? "The first line of the notes.\nThe second one, on a page that is wider than it is high, goes on for long enough to be broken into more than one line of the box below the slide." : $"Notes {i + 1}";
        }

        // Without a date of its own a page has that of the day on which it is drawn.
        _ = DefaultTemplate.EnsureHandoutMaster(deck);
        foreach (HeaderFooterScope scope in new[] { HeaderFooterScope.Notes, HeaderFooterScope.Handouts })
        {
            deck.HeaderFooter.Apply(new HeaderFooterSettings(true, "The footer", true, true, DateTimeItem.Fixed("25 December 2026"), true, "The header", Scope: scope));
        }

        return deck;
    }
}
