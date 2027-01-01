// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Animation.Morph;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Graphics;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of the pages below <c>docs/animation</c> (T20.30.01), and checks that the pages show exactly this code.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-091")]
public sealed class AnimationGuideSnippets
{
    private const string Folder = "docs/animation";

    [TestMethod]
    [DataRow("overview.md")]
    [DataRow("presets.md")]
    [DataRow("timing-tree.md")]
    [DataRow("transitions.md")]
    public void Page_ShowsCompiledCodeAndItsLinksExist(string page)
    {
        GuideDocument.AssertCompiled(page, "AnimationGuideSnippets.cs", Folder);
        GuideDocument.AssertLinks(page, Folder);
    }

    [TestMethod]
    public void Overview()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        VectorShape title = Add(slide, 0, "Title");
        VectorShape button = Add(slide, 1, "Button");
        VectorShape list = Add(slide, 2, "One\nTwo\nThree");
        ChartShape chart = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(5), Length.FromInches(3)));

        SlideTiming timing = slide.GetOrCreateTiming();
        AnimationEffect effect = timing.MainSequence.AddEffect(title, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
        effect.Timing.Duration = TimeSpan.FromMilliseconds(700);
        effect.Timing.Delay = TimeSpan.FromMilliseconds(200);
        InteractiveSequence clicked = timing.AddInteractiveSequence(button);
        _ = clicked.AddEffect(title, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Left, EffectClass.Exit), EffectTrigger.OnClick);
        Assert.HasCount(1, clicked.Effects);

        AnimationEffect bullets = timing.MainSequence.AddEffect(list, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
        bullets.TextBuild!.ShowByLevel();
        Assert.HasCount(5, timing.MainSequence.Effects, "one of the title, one of the filled shape and one of each paragraph");
        IReadOnlyList<AnimationEffect> parts = timing.MainSequence.AddEffects(chart, ChartBuildKind.Series, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), EffectTrigger.OnClick);
        Assert.IsGreaterThan(1, parts.Count);

        var timeline = SlideTimeline.Compile(slide);
        SlideAnimationState state = timeline.Evaluate(new TimelinePosition(Step: 1, TimeSpan.FromMilliseconds(400)));
        using var session = RenderSession.Create(presentation, new RenderOptions { AnimationState = state });
        DisplayList page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList;
        Assert.IsGreaterThan(0, page.CommandCount);
    }

    [TestMethod]
    public void Presets()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        VectorShape shape = Add(slide, 0, "Shape");
        SlideTiming timing = slide.GetOrCreateTiming();

        EffectPresetKey fade = EffectPresets.Resolve(AnimationPreset.Fade);
        EffectPresetKey fromLeft = EffectPresets.Resolve(AnimationPreset.Fly, AnimationVariant.Left);
        EffectPreset? byName = EffectPresets.FindByName("fly", EffectClass.Entrance);
        foreach (EffectSubtypeInfo option in byName!.Subtypes)
        {
            Console.WriteLine($"{option.Name}: {option.Id}");
        }

        Assert.AreEqual(EffectClass.Entrance, fade.Class);
        Assert.AreEqual(byName.Key.PresetId, fromLeft.PresetId);

        var options = new EffectOptions { Duration = TimeSpan.FromSeconds(1), AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(160, 160, 160)) };
        AnimationEffect effect = timing.MainSequence.AddEffect(shape, fromLeft, EffectTrigger.AfterPrevious, options);
        AnimationEffect moved = timing.MainSequence.AddEffect(shape, new EffectPresetKey(EffectClass.MotionRoute, 0), EffectTrigger.OnClick, new EffectOptions { Path = MotionRoute.Parse("M 0 0 L 0.25 0.1") });
        Assert.AreEqual(TimeSpan.FromSeconds(1), effect.Timing.Duration);
        Assert.AreEqual(EffectClass.MotionRoute, moved.Preset.Class);

        Model3DShape model = slide.Shapes.Shapes.AddModel3D(new MemoryStream(PowerSharp.Rendering.Tests.Models.GlbBuilder.Cube()), new Rect2D(Length.FromPoints(10), Length.FromPoints(20), Length.FromPoints(200), Length.FromPoints(200)));
        EffectPresetKey turn = EffectPresets.Resolve(AnimationPreset.Turntable, AnimationVariant.ObjectLeft);
        AnimationEffect half = timing.MainSequence.AddEffect(model, turn, EffectTrigger.OnClick, new EffectOptions { Angle = Angle.FromDegrees(180) });
        Assert.AreEqual(turn, half.Preset);

        PresetProvenance source = byName.Provenance;
        Assert.AreNotEqual(string.Empty, source.ToString());
    }

    [TestMethod]
    public void TimingTree()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        SlideTiming timing = slide.GetOrCreateTiming();
        _ = timing.MainSequence.AddEffect(Add(slide, 0, "Shape"), EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);

        AnimationEffect effect = timing.MainSequence.Effects[0];
        CommonTimeNode node = effect.Node.Timing;
        Console.WriteLine($"{node.PresetClass} {node.PresetId}, {effect.Behaviors.Count} behaviors");
        Assert.AreEqual(10, node.PresetId);
        Assert.HasCount(2, effect.Behaviors);

        CanonicalReport report = timing.GetCanonicalReport();
        if (!report.IsCanonical)
        {
            Console.WriteLine(report.Reason);
            _ = timing.Normalize();
        }

        Assert.IsTrue(report.IsCanonical);
        Assert.IsTrue(effect.MatchesTemplate);
        effect.Behaviors[0].Timing.Duration = TimeValue.FromMilliseconds(900);
        bool isPreset = effect.MatchesTemplate;
        Assert.IsFalse(isPreset);
    }

    [TestMethod]
    public void Transitions()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        Slide next = presentation.Slides.Add(presentation.Layouts[^1]);
        Add(slide, 0, string.Empty).Name = "!!box";
        Add(next, 3, string.Empty).Name = "!!box";

        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        transition.Duration = TimeSpan.FromMilliseconds(700);
        transition.AdvanceAfter = TimeSpan.FromSeconds(5);
        Assert.AreEqual(TransitionKind.Push, slide.GetEffectiveTransition().Kind);

        next.GetOrCreateTransition().Set(TransitionKind.Morph, new MorphOptions(MorphGranularity.ByObject));
        IReadOnlyList<MorphPair> pairs = MorphMatcher.Match(slide, next, MorphGranularity.ByObject);
        foreach (MorphPair pair in pairs)
        {
            Console.WriteLine($"{pair.Outgoing.Name} becomes {pair.Incoming.Name}");
        }

        Assert.ContainsSingle(static pair => pair.Outgoing.Name == "!!box" && pair.Incoming.Name == "!!box", pairs);

        using var session = RenderSession.Create(presentation, new RenderOptions());
        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
        DisplayList before = session.BuildPage(pages[0]).DisplayList;
        DisplayList after = session.BuildPage(pages[1]).DisplayList;
        DisplayList middle = TransitionComposer.Compose(next.GetEffectiveTransition(), 0.5, before, after, new TransitionComposeOptions { Morph = MorphScene.Create(session, slide, next) });
        Assert.IsGreaterThan(0, middle.CommandCount);
    }

    private static VectorShape Add(Slide slide, int place, string text)
    {
        return slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.FromInches(place), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1)), text);
    }
}
