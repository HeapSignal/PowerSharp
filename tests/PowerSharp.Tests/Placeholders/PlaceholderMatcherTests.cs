// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the placeholder matcher: slide placeholders on their layout, layout placeholders on their master and notes-slide
/// placeholders on the notes master, with the type classes, the type fallback, the declared absence of a counterpart, the
/// explanation, <c>PS0710</c> and the per-version cache (T07.02.03, FR-DOM-101 to FR-DOM-104, FR-DOM-110, FR-DOM-111, spec 07
/// section 6.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-101")]
[Requirement("FR-DOM-102")]
[Requirement("FR-DOM-103")]
[Requirement("FR-DOM-104")]
[Requirement("FR-DOM-110")]
public sealed class PlaceholderMatcherTests
{
    private static readonly Guid s_seed = new("8b1f4d27-6c3e-4a95-9d02-f3a7c5e10b68");

    private static readonly PlaceholderRole[] s_bodyClass =
    [
        PlaceholderRole.Body, PlaceholderRole.Subtitle, PlaceholderRole.Object, PlaceholderRole.Chart, PlaceholderRole.Table,
        PlaceholderRole.ClipArt, PlaceholderRole.Diagram, PlaceholderRole.Media, PlaceholderRole.Picture, PlaceholderRole.Unknown,
    ];

    /// <summary>A presentation with one master, one layout and a collecting editing sink; the notes master is added on demand.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new CollectingDiagnosticsSink();
            Presentation.EditDiagnostics = new DiagnosticsReporter(Sink);
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            Layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(Layout);
            Master.Layouts.AttachLast(Layout);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
        }

        public Presentation Presentation { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public NotesMaster AddNotesMaster()
        {
            var notesMaster = new NotesMaster(Presentation);
            _ = Presentation.SetNotesMaster(notesMaster);
            return notesMaster;
        }
    }

    // ---- Fixtures ----

    private static VectorShape AddPlaceholder(SlideBase page, PlaceholderRole type, uint? index = null)
    {
        var shape = new VectorShape { Placeholder = new Placeholder(type, index) };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.ToString())];
    }

    private static string Ref(Shape shape)
    {
        Slide slide = shape.FindAncestor<Slide>()!;
        return "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture) + "/shape:" + shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    // ---- Slide on layout: index (FR-DOM-102, step 2) ----

    [TestMethod]
    public void Slide_IndexMatch_BindsTheLayoutPlaceholderWithTheSameIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Title);
        VectorShape first = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);
        VectorShape second = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 2);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 2);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(second, binding.Parent);
        Assert.AreSame(deck.Layout, binding.Counterpart);
        Assert.AreSame(onSlide, binding.Shape);
        CollectionAssert.AreEqual(new Shape[] { second }, binding.Candidates.ToArray());
        Assert.AreNotSame(first, binding.Parent);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Slide_AbsentIndex_ReadsAsZeroOnBothSides()
    {
        var deck = new Deck();
        VectorShape explicitZero = AddPlaceholder(deck.Layout, PlaceholderRole.Title, 0);
        VectorShape absent = AddPlaceholder(deck.Layout, PlaceholderRole.Body);

        VectorShape titleSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);
        VectorShape zeroSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title, 0);

        Assert.AreSame(explicitZero, PlaceholderMatcher.Match(titleSlide, deck.Layout).Parent, "An absent idx on the slide is 0.");
        CollectionAssert.AreEqual(new Shape[] { explicitZero, absent }, PlaceholderMatcher.Match(zeroSlide, deck.Layout).Candidates.ToArray(), "An absent idx on the layout is 0 too.");
        Assert.AreSame(explicitZero, PlaceholderMatcher.Match(zeroSlide, deck.Layout).Parent, "The first of the equal indexes in z-order wins.");
    }

    [TestMethod]
    public void Slide_IndexMatch_IgnoresTheType()
    {
        var deck = new Deck();
        VectorShape chart = AddPlaceholder(deck.Layout, PlaceholderRole.Chart, 3);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Picture, 3);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(chart, binding.Parent);
    }

    [TestMethod]
    public void Slide_IndexMatch_TakesPrecedenceOverTheTypeFallback()
    {
        var deck = new Deck();
        VectorShape titleByType = AddPlaceholder(deck.Layout, PlaceholderRole.Title, 0);
        VectorShape byIndex = AddPlaceholder(deck.Layout, PlaceholderRole.Object, 5);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title, 5);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(byIndex, binding.Parent);
        Assert.AreNotSame(titleByType, binding.Parent);
    }

    [TestMethod]
    public void Slide_DuplicateIndexOnTheLayout_TakesTheFirstInZOrderAndListsAllCandidates()
    {
        var deck = new Deck();
        VectorShape back = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 4);
        VectorShape front = AddPlaceholder(deck.Layout, PlaceholderRole.Object, 4);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 4);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreSame(back, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { back, front }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void Slide_PlaceholderInAGroupOfTheLayout_TakesPartInPaintOrder()
    {
        var deck = new Deck();
        VectorShape top = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 9);
        var group = new ShapeGroup();
        var inGroup = new VectorShape { Placeholder = new Placeholder(PlaceholderRole.Body, 8) };
        group.Shapes.Add(inGroup);
        deck.Layout.Shapes.Shapes.Insert(0, group);
        VectorShape onSlide8 = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 8);
        VectorShape onSlide9 = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 9);

        Assert.AreSame(inGroup, PlaceholderMatcher.Match(onSlide8, deck.Layout).Parent);
        Assert.AreSame(top, PlaceholderMatcher.Match(onSlide9, deck.Layout).Parent);
    }

    // ---- Slide on layout: no counterpart (FR-DOM-101, step 1) ----

    [TestMethod]
    [DataRow(PlaceholderRole.Title, PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.CenteredTitle, PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.Body, PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.Subtitle, PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.Object, PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.Picture, PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.DateTime, PlaceholderRole.DateTime)]
    [DataRow(PlaceholderRole.Footer, PlaceholderRole.Footer)]
    [DataRow(PlaceholderRole.SlideNumber, PlaceholderRole.SlideNumber)]
    public void Slide_IndexOf4294967295_InheritsFromTheMasterEvenWhenTheLayoutHasTheType(PlaceholderRole type, PlaceholderRole onMasterType)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, type);
        VectorShape onMaster = AddPlaceholder(deck.Master, onMasterType);
        onMaster.Transform = new DeclaredTransform(new Point2D(new Length(503999), new Length(226080)), new Size2D(new Length(9071640), new Length(946440)), null, null, null);
        VectorShape onSlide = AddPlaceholder(deck.Slide, type, Placeholder.NoLayoutCounterpart);
        deck.Slide.Layout = deck.Layout;

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(onMaster, binding.Parent);
        Assert.AreSame(deck.Master, binding.Counterpart);
        Assert.AreEqual(onMaster.GetEffectiveFrame().Value, onSlide.GetEffectiveFrame().Value);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Slide_IndexOf4294967295_HasNoParentOnTheLayoutEvenWhenALayoutPlaceholderHasTheIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Title);
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Body, Placeholder.NoLayoutCounterpart);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title, Placeholder.NoLayoutCounterpart);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreSame(deck.Master, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics, "The index is the file's own statement, not a repair.");
    }

    // ---- Slide on layout: type fallback (step 3) ----

    [TestMethod]
    [DataRow(PlaceholderRole.Title, PlaceholderRole.CenteredTitle)]
    [DataRow(PlaceholderRole.CenteredTitle, PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.Title, PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.DateTime, PlaceholderRole.DateTime)]
    [DataRow(PlaceholderRole.Footer, PlaceholderRole.Footer)]
    [DataRow(PlaceholderRole.SlideNumber, PlaceholderRole.SlideNumber)]
    [DataRow(PlaceholderRole.Header, PlaceholderRole.Header)]
    [DataRow(PlaceholderRole.SlideImage, PlaceholderRole.SlideImage)]
    public void Slide_NoIndexMatch_TitleAndSingletonClassesFallBackToTheClassOnTheLayout(PlaceholderRole onSlideType, PlaceholderRole onLayoutType)
    {
        var deck = new Deck();
        VectorShape onLayout = AddPlaceholder(deck.Layout, onLayoutType, 40);
        VectorShape onSlide = AddPlaceholder(deck.Slide, onSlideType, 41);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.TypeFallback, binding.Rule);
        Assert.AreSame(onLayout, binding.Parent);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
        Assert.AreEqual(Ref(onSlide), deck.Sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    public void Slide_TypeFallback_TakesTheFirstOfTheClassInZOrder()
    {
        var deck = new Deck();
        VectorShape first = AddPlaceholder(deck.Layout, PlaceholderRole.CenteredTitle, 10);
        VectorShape second = AddPlaceholder(deck.Layout, PlaceholderRole.Title, 11);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title, 12);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreSame(first, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { first, second }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void Slide_TypeFallback_DoesNotCrossSingletonClasses()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.DateTime, 10);
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Footer, 11);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.SlideNumber, 12);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
    }

    [TestMethod]
    public void Slide_TypeFallback_DoesNotCrossBetweenTitleAndBody()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title, 12);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onSlide, deck.Layout).Rule);
    }

    // ---- Slide on layout: unmatched (step 4) ----

    [TestMethod]
    [DataRow(PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.Subtitle)]
    [DataRow(PlaceholderRole.Object)]
    [DataRow(PlaceholderRole.Chart)]
    [DataRow(PlaceholderRole.Table)]
    [DataRow(PlaceholderRole.ClipArt)]
    [DataRow(PlaceholderRole.Diagram)]
    [DataRow(PlaceholderRole.Media)]
    [DataRow(PlaceholderRole.Picture)]
    [DataRow(PlaceholderRole.Unknown)]
    public void Slide_BodyClass_HasNoFallbackAndIsReportedWhenTheIndexIsMissing(PlaceholderRole type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Object, 2);
        var onSlide = new VectorShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderRole.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 7) };
        deck.Slide.Shapes.Shapes.Add(onSlide);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreSame(deck.Layout, binding.Counterpart);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
        Assert.AreEqual(Ref(onSlide), deck.Sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    public void Slide_UnknownType_BindsByIndexOnly()
    {
        var deck = new Deck();
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Object, 6);
        var cameo = new VectorShape { Placeholder = Placeholder.FromTypeToken("cameo", 6) };
        deck.Slide.Shapes.Shapes.Add(cameo);

        PlaceholderBinding binding = PlaceholderMatcher.Match(cameo, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(onLayout, binding.Parent);
    }

    [TestMethod]
    public void Slide_LayoutWithoutPlaceholders_HasNoParentAndNoCandidates()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Slide_ShapesOnTheLayoutThatAreNotPlaceholders_AreNeverCandidates()
    {
        var deck = new Deck();
        deck.Layout.Shapes.Shapes.Add(new VectorShape());
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onSlide, deck.Layout).Rule);
    }

    // ---- Layout on master (FR-DOM-103) ----

    [TestMethod]
    [DataRow(PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.CenteredTitle)]
    public void Layout_TitleClass_BindsTheMasterTitle(PlaceholderRole type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        VectorShape title = AddPlaceholder(deck.Master, PlaceholderRole.Title);
        VectorShape onLayout = AddPlaceholder(deck.Layout, type, 0);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(title, binding.Parent);
        Assert.AreSame(deck.Master, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Layout_ParentOfTheTitleClass_IsOfTypeTitleExactly()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderRole.CenteredTitle);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Layout_BodyClass_BindsTheMasterBodyWhateverTheTypeAndTheIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderRole.Title);
        VectorShape body = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);

        foreach (PlaceholderRole type in s_bodyClass)
        {
            var onLayout = new VectorShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderRole.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 17) };
            deck.Layout.Shapes.Shapes.Add(onLayout);

            PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

            Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule, type.ToString());
            Assert.AreSame(body, binding.Parent, type.ToString());
        }
    }

    [TestMethod]
    [DataRow(PlaceholderRole.DateTime)]
    [DataRow(PlaceholderRole.Footer)]
    [DataRow(PlaceholderRole.SlideNumber)]
    public void Layout_Singletons_BindTheMasterPlaceholderOfTheSameType(PlaceholderRole type)
    {
        var deck = new Deck();
        PlaceholderRole[] singletons = [PlaceholderRole.DateTime, PlaceholderRole.Footer, PlaceholderRole.SlideNumber];
        var onMaster = new Dictionary<PlaceholderRole, VectorShape>();
        uint index = 10;
        foreach (PlaceholderRole each in singletons)
        {
            onMaster[each] = AddPlaceholder(deck.Master, each, index++);
        }

        VectorShape onLayout = AddPlaceholder(deck.Layout, type, 99);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(onMaster[type], binding.Parent);
        Assert.HasCount(1, binding.Candidates);
    }

    [TestMethod]
    [DataRow(PlaceholderRole.Header)]
    [DataRow(PlaceholderRole.SlideImage)]
    public void Layout_HeaderAndSlideImage_HaveNoParentOnAMasterEvenWhenOneHoldsThem(PlaceholderRole type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, type);
        VectorShape onLayout = AddPlaceholder(deck.Layout, type);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Layout_TakesTheFirstMasterPlaceholderInZOrder()
    {
        var deck = new Deck();
        VectorShape first = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        VectorShape second = AddPlaceholder(deck.Master, PlaceholderRole.Body, 2);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 2);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreSame(first, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { first, second }, binding.Candidates.ToArray());
    }

    // ---- Notes slide on notes master (FR-DOM-104) ----

    [TestMethod]
    [DataRow(PlaceholderRole.Body)]
    [DataRow(PlaceholderRole.SlideImage)]
    [DataRow(PlaceholderRole.Header)]
    [DataRow(PlaceholderRole.DateTime)]
    [DataRow(PlaceholderRole.Footer)]
    [DataRow(PlaceholderRole.SlideNumber)]
    public void NotesSlide_BindsTheNotesMasterPlaceholderOfTheSameType(PlaceholderRole type)
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        PlaceholderRole[] types =
        [
            PlaceholderRole.SlideImage, PlaceholderRole.Body, PlaceholderRole.Header, PlaceholderRole.DateTime,
            PlaceholderRole.Footer, PlaceholderRole.SlideNumber,
        ];
        var onMaster = new Dictionary<PlaceholderRole, VectorShape>();
        uint index = 0;
        foreach (PlaceholderRole each in types)
        {
            onMaster[each] = AddPlaceholder(notesMaster, each, index++);
        }

        var notes = new NotesPage(deck.Presentation);
        VectorShape onNotes = AddPlaceholder(notes, type, 50);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onNotes, notesMaster, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.Type, binding.Rule);
        Assert.AreSame(onMaster[type], binding.Parent);
        Assert.AreSame(notesMaster, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    [DataRow(PlaceholderRole.Object)]
    [DataRow(PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.Picture)]
    public void NotesSlide_TypeWithoutAnEqualOnTheNotesMaster_HasNoParent(PlaceholderRole type)
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        _ = AddPlaceholder(notesMaster, PlaceholderRole.Body, 1);
        var notes = new NotesPage(deck.Presentation);
        VectorShape onNotes = AddPlaceholder(notes, type, 1);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onNotes, notesMaster, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void NotesSlide_UnknownType_IsNotBoundByType()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        var onMaster = new VectorShape { Placeholder = Placeholder.FromTypeToken("cameo", 1) };
        notesMaster.Shapes.Shapes.Add(onMaster);
        var notes = new NotesPage(deck.Presentation);
        var onNotes = new VectorShape { Placeholder = Placeholder.FromTypeToken("cameo", 1) };
        notes.Shapes.Shapes.Add(onNotes);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onNotes, notesMaster).Rule);
    }

    // ---- Nothing to match ----

    [TestMethod]
    public void NoCounterpartPage_GivesNoParentAndReportsNothing()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, null, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(binding.Candidates);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void ShapeThatIsNotAPlaceholder_HasNoParentAndReportsNothing()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Title);
        var plain = new VectorShape();
        deck.Slide.Shapes.Shapes.Add(plain);

        PlaceholderBinding binding = PlaceholderMatcher.Match(plain, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Match_CounterpartThatNoPlaceholderIsBasedOn_IsRejected()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);

        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, deck.Slide));
        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, new NotesPage(deck.Presentation)));
        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, new HandoutMaster(deck.Presentation)));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMatcher.Match(null!, deck.Layout));
    }

    [TestMethod]
    public void Match_WithoutAReporter_ReportsNothing()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 3);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Binding_Candidates_AreReadOnly()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Body, 1);

        IReadOnlyList<Shape> candidates = PlaceholderMatcher.Match(onSlide, deck.Layout).Candidates;

        Assert.IsTrue(((ICollection<Shape>)candidates).IsReadOnly);
    }

    // ---- Type classes (spec 07 section 6.1) ----

    [TestMethod]
    public void ClassOf_MapsEveryTypeToItsClass()
    {
        foreach (PlaceholderRole type in Enum.GetValues<PlaceholderRole>())
        {
            PlaceholderTypeClass expected = type switch
            {
                PlaceholderRole.Title or PlaceholderRole.CenteredTitle => PlaceholderTypeClass.Title,
                PlaceholderRole.DateTime => PlaceholderTypeClass.DateTime,
                PlaceholderRole.Footer => PlaceholderTypeClass.Footer,
                PlaceholderRole.SlideNumber => PlaceholderTypeClass.SlideNumber,
                PlaceholderRole.Header => PlaceholderTypeClass.Header,
                PlaceholderRole.SlideImage => PlaceholderTypeClass.SlideImage,
                _ => PlaceholderTypeClass.Body,
            };

            Assert.AreEqual(expected, PlaceholderMatcher.ClassOf(type), type.ToString());
        }

        CollectionAssert.AreEquivalent(
            s_bodyClass,
            Enum.GetValues<PlaceholderRole>().Where(static type => PlaceholderMatcher.ClassOf(type) == PlaceholderTypeClass.Body).ToArray());
    }

    // ---- The page that is searched ----

    [TestMethod]
    public void FindCounterpart_LayoutIsMatchedAgainstItsMaster_NotesSlideAgainstTheNotesMaster()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Title);
        var notes = new NotesPage(deck.Presentation);
        VectorShape onNotes = AddPlaceholder(notes, PlaceholderRole.Body, 1);

        Assert.AreSame(deck.Master, PlaceholderMatcher.FindCounterpart(onLayout));
        Assert.AreSame(notesMaster, PlaceholderMatcher.FindCounterpart(onNotes));
    }

    [TestMethod]
    public void FindCounterpart_SlideIsMatchedAgainstTheLayoutItIsBoundTo()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);
        deck.Slide.Layout = deck.Layout;

        Assert.AreSame(deck.Layout, PlaceholderMatcher.FindCounterpart(onSlide));
    }

    [TestMethod]
    public void FindCounterpart_PagesWithoutOne_GiveNull()
    {
        var deck = new Deck();
        VectorShape onSlide = AddPlaceholder(deck.Slide, PlaceholderRole.Title);
        VectorShape onMaster = AddPlaceholder(deck.Master, PlaceholderRole.Title);
        var layout = new SlideLayout(deck.Presentation);
        VectorShape onLooseLayout = AddPlaceholder(layout, PlaceholderRole.Title);
        NotesMaster notesMaster = deck.AddNotesMaster();
        VectorShape onNotesMaster = AddPlaceholder(notesMaster, PlaceholderRole.Body, 1);

        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onSlide), "The slide is not bound to a layout.");
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onMaster));
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onLooseLayout), "A layout that is not in a master has nothing to match.");
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(new VectorShape { Placeholder = new Placeholder() }));
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onNotesMaster));
    }

    [TestMethod]
    public void FindCounterpart_NotesSlideOfAPresentationWithoutANotesMaster_GivesNull()
    {
        var deck = new Deck();
        var notes = new NotesPage(deck.Presentation);
        VectorShape onNotes = AddPlaceholder(notes, PlaceholderRole.Body, 1);

        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onNotes));
        Assert.IsNull(PlaceholderMatcher.Bind(onNotes).Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics, "A missing notes master is repaired and reported elsewhere (PS0711).");
    }

    // ---- The cache (FR-DOM-105, FR-ARC-031) ----

    [TestMethod]
    public void Bind_UnmodifiedPresentation_ReturnsTheSameBindingAndReportsOnce()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);
        VectorShape orphan = AddPlaceholder(deck.Layout, PlaceholderRole.Header);

        PlaceholderBinding first = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding second = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding firstOrphan = PlaceholderMatcher.Bind(orphan);
        PlaceholderBinding secondOrphan = PlaceholderMatcher.Bind(orphan);

        Assert.AreSame(first, second);
        Assert.AreSame(firstOrphan, secondOrphan);
        Assert.AreEqual(PlaceholderBindingRule.TypeClass, first.Rule);
        Assert.AreEqual(PlaceholderBindingRule.None, firstOrphan.Rule);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Bind_AfterAChangeOfTheMaster_MatchesAgain()
    {
        var deck = new Deck();
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);

        PlaceholderBinding before = PlaceholderMatcher.Bind(onLayout);
        VectorShape body = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        PlaceholderBinding after = PlaceholderMatcher.Bind(onLayout);

        Assert.AreEqual(PlaceholderBindingRule.None, before.Rule);
        Assert.AreEqual(PlaceholderBindingRule.TypeClass, after.Rule);
        Assert.AreSame(body, after.Parent);
        Assert.AreNotSame(before, after);
    }

    [TestMethod]
    public void Bind_AfterTheMarkerOfTheShapeChanges_MatchesAgain()
    {
        var deck = new Deck();
        VectorShape title = AddPlaceholder(deck.Master, PlaceholderRole.Title);
        VectorShape date = AddPlaceholder(deck.Master, PlaceholderRole.DateTime, 2);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Title);

        Assert.AreSame(title, PlaceholderMatcher.Bind(onLayout).Parent);

        onLayout.Placeholder = new Placeholder(PlaceholderRole.DateTime, 2);

        Assert.AreSame(date, PlaceholderMatcher.Bind(onLayout).Parent);

        onLayout.Placeholder = null;

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Bind(onLayout).Rule);
    }

    [TestMethod]
    public void Bind_AfterTheMasterPlaceholdersAreReordered_FollowsTheNewZOrder()
    {
        var deck = new Deck();
        VectorShape first = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        VectorShape second = AddPlaceholder(deck.Master, PlaceholderRole.Body, 2);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Body, 1);

        Assert.AreSame(first, PlaceholderMatcher.Bind(onLayout).Parent);

        deck.Master.Shapes.Shapes.Move(1, 0);

        Assert.AreSame(second, PlaceholderMatcher.Bind(onLayout).Parent);
    }

    [TestMethod]
    public void Bind_AgreesWithMatch()
    {
        var deck = new Deck();
        VectorShape title = AddPlaceholder(deck.Master, PlaceholderRole.Title);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.CenteredTitle, 0);

        PlaceholderBinding cached = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding direct = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreEqual(direct.Rule, cached.Rule);
        Assert.AreSame(direct.Parent, cached.Parent);
        Assert.AreSame(title, cached.Parent);
        CollectionAssert.AreEqual(direct.Candidates.ToArray(), cached.Candidates.ToArray());
    }

    // ---- ExplainPlaceholderBinding (FR-DOM-110) ----

    [TestMethod]
    public void ExplainPlaceholderBinding_OnALayoutShape_NamesTheRuleTheParentAndTheCandidates()
    {
        var deck = new Deck();
        VectorShape back = AddPlaceholder(deck.Master, PlaceholderRole.Body, 1);
        VectorShape front = AddPlaceholder(deck.Master, PlaceholderRole.Body, 2);
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Subtitle, 1);

        PlaceholderBinding binding = onLayout.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(back, binding.Parent);
        Assert.AreSame(deck.Master, binding.Counterpart);
        CollectionAssert.AreEqual(new Shape[] { back, front }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_OnANotesShape_UsesTheNotesMaster()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        VectorShape body = AddPlaceholder(notesMaster, PlaceholderRole.Body, 1);
        var notes = new NotesPage(deck.Presentation);
        VectorShape onNotes = AddPlaceholder(notes, PlaceholderRole.Body, 1);

        PlaceholderBinding binding = onNotes.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.Type, binding.Rule);
        Assert.AreSame(body, binding.Parent);
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_ReportsNothingAndRecordsNothing()
    {
        var deck = new Deck();
        VectorShape onLayout = AddPlaceholder(deck.Layout, PlaceholderRole.Header);
        long version = deck.Presentation.Version;

        PlaceholderBinding binding = onLayout.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(deck.Sink.Diagnostics);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_OnAShapeThatIsNotAPlaceholder_IsNone()
    {
        PlaceholderBinding binding = new VectorShape().ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(binding.Candidates);
    }
}
