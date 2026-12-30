// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Visual.DocumentModel;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The page layouts around a slide (T24.26.04): a slide with its notes in both placements, the handouts that <see cref="NotesHandoutVisualTests"/> leaves out, and the area of the comments in
/// both placements, beside slides and notes pages. PowerPoint prints only the handouts; the other pages are PowerSharp's own, so their approved pictures are the only reference.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-012")]
public sealed class PageLayoutVisualTests
{
    private const string Folder = "Scene";

    internal static readonly IReadOnlyList<VisualFixture> Handouts =
    [
        .. new[] { HandoutKind.FourVertical, HandoutKind.SixVertical }
            .Select(static kind => new VisualFixture("handout-" + kind, Folder, NotesHandoutVisualTests.CreateDeck, 0.97) { PageKind = "handout", Width = 540, Layout = new HandoutPageLayout { Kind = kind } }),
    ];

    internal static readonly IReadOnlyList<VisualFixture> Fixtures =
    [
        SlideWithNotes("slide-notes-full", NotesPlacement.BelowFull),
        SlideWithNotes("slide-notes-truncated", NotesPlacement.BelowTruncated),
        .. Handouts,
        new("comments-right", Folder, CreateCommented, 0.95) { Layout = new SlidePageLayout { Comments = CommentsPlacement.Right } },
        new("comments-bottom", Folder, CreateCommented, 0.95) { Layout = new SlidePageLayout { Comments = CommentsPlacement.Bottom } },
        new("notes-comments-right", Folder, CreateCommented, 0.95) { PageKind = "notes", Width = 720, Layout = new NotesPageLayout { Comments = CommentsPlacement.Right } },
        new("notes-comments-bottom", Folder, CreateCommented, 0.95) { PageKind = "notes", Width = 540, Layout = new NotesPageLayout { Comments = CommentsPlacement.Bottom } },
    ];

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Every page of every fixture.</summary>
    public static IEnumerable<(string Name, int Page)> Pages => VisualFixture.Entries()
        .Where(static entry => Fixtures.Any(fixture => fixture.Name == entry.Name))
        .SelectMany(static entry => Enumerable.Range(1, entry.Pages).Select(page => (entry.Name, page)));

    public static IEnumerable<string> HandoutNames => Handouts.Select(static handout => handout.Name);

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Pages_LookAsExpected(string name, int page)
    {
        Fixtures.Single(fixture => fixture.Name == name).AssertExpected(page);
    }

    // Both classes together have to have every kind, so that a kind that is added later is not forgotten.
    [TestMethod]
    public void EveryKindOfHandout_HasAFixture()
    {
        CollectionAssert.AreEquivalent(
            Enum.GetNames<HandoutKind>(),
            NotesHandoutVisualTests.Handouts.Concat(Handouts).Select(static fixture => ((HandoutPageLayout)fixture.Layout!).Kind.ToString()).ToArray());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(HandoutNames))]
    public void Handouts_LookAsInPowerPoint(string name)
    {
        NotesHandoutVisualTests.WithoutFrames(Handouts.Single(handout => handout.Name == name)).AssertLooksAsInPowerPoint(TestContext);
    }

    private static VisualFixture SlideWithNotes(string name, NotesPlacement placement)
    {
        return new VisualFixture(name, Folder, CreateLongNotes, 0.95) { PageKind = "notes", Width = 540, Layout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = placement } };
    }

    // The first slide has more notes than a page takes, the second one a line of them.
    private static Presentation CreateLongNotes()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = AddSlide(deck);
            _ = AddText(slide, "number", 60, 40, 700, 120, $"Slide {i + 1}", 72, frame: false);
            _ = AddShape(slide, "shape", i == 0 ? PresetShape.Rectangle : PresetShape.Ellipse, 560, 200, 300, 260, i == 0 ? Blue : Orange);
        }

        deck.Slides[0].EnsureNotes().Text = string.Join('\n', Enumerable.Range(1, 150).Select(static number => $"Line {number} of the notes, which go on below the slide and on a second page."));
        deck.Slides[1].EnsureNotes().Text = "One line of notes.";
        return deck;
    }

    private static Presentation CreateCommented()
    {
        var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        _ = AddText(slide, "title", 60, 40, 700, 120, "A slide with comments", 48, frame: false);
        _ = AddShape(slide, "shape", PresetShape.Rectangle, 560, 200, 300, 260, Green);
        slide.EnsureNotes().Text = "Notes beside the comments.";
        Commenter first = deck.Commenters.Add("Ada Reviewer", "AR");
        Commenter second = deck.Commenters.Add("Ben Writer", "BW");
        Add(first, "The green box needs a label that says what it stands for.", 600, 220);
        Add(second, "Agreed.", 100, 60);
        Add(first, "This comment is long enough to be broken into several lines, in the narrow area at the right and in the wide one at the bottom of the page.", 300, 300);
        return deck;

        void Add(Commenter author, string text, double x, double y)
        {
            _ = slide.Comments.Add(author, text, new CommentOptions { Created = new DateTimeOffset(2026, 12, 25, 9, 30, 0, TimeSpan.Zero), Position = new Point2D(Length.FromPoints(x), Length.FromPoints(y)) });
        }
    }
}
