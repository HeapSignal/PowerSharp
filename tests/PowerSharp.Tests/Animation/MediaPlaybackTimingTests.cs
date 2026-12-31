// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Animation;

/// <summary>The playback of media in the timing of the page (T20.06.05). What PowerPoint writes for each setting is in corpus/animation/timing/README.md.</summary>
[TestClass]
[Requirement("FR-ANI-113")]
[Requirement("FR-MED-040")]
public sealed class MediaPlaybackTimingTests
{
    public static IEnumerable<object[]> Settings()
    {
        foreach (bool video in new[] { false, true })
        {
            foreach (MediaStart start in new[] { MediaStart.InClickSequence, MediaStart.Automatically, MediaStart.WhenClicked })
            {
                yield return [video, MediaPlayback.Default with { Start = start }];
            }

            yield return [video, MediaPlayback.Default with { Loop = true, Rewind = true, HideWhenNotPlaying = true, PlayAcrossSlides = int.MaxValue }];
            yield return [video, MediaPlayback.Default with { Volume = new MediaVolume(Ratio.FromPercent(12.5), true), PlayAcrossSlides = 4 }];
        }

        yield return [true, MediaPlayback.Default with { FullScreen = true }];
    }

    [TestMethod]
    [DynamicData(nameof(Settings))]
    public void WhatIsSet_ComesBack_AlsoFromTheFile(bool video, MediaPlayback playback)
    {
        using Presentation presentation = MediaOps.Deck();
        Frame(presentation, video).Playback = playback;
        Assert.AreEqual(playback, Frame(presentation, video).Playback);
        SlideTiming timing = Frame(presentation, video).FindAncestor<Slide>()!.Timing!;
        Assert.IsTrue(timing.IsCanonical);

        byte[] saved = AnimationDeck.Save(presentation);
        var codes = new List<string>();
        using Presentation again = AnimationDeck.Load(saved, codes);
        Assert.AreEqual(playback, Frame(again, video).Playback);
        Assert.IsEmpty(codes.Where(static code => code.StartsWith("PS20", StringComparison.Ordinal)));
        string xml = AnimationDeck.Tail(saved, RepairDeck.Slide1);
        Assert.IsEmpty(TimingSchema.Validate(TimingFixtures.Parse(xml[xml.IndexOf("<p:timing", StringComparison.Ordinal)..])));

        long version = again.Version;
        Frame(again, video).Playback = playback;
        Assert.AreEqual(version, again.Version, "The values are there.");
        Frame(again, video).Playback = playback with { Loop = !playback.Loop };
        Assert.AreEqual(version + 1, again.Version);
    }

    // The volume, the loop and the like are settings of the media; only the start is an effect, which stays with the original unless the animations are copied. A click on the media starts it then.
    [TestMethod]
    [DataRow(MediaStart.InClickSequence)]
    [DataRow(MediaStart.Automatically)]
    [DataRow(MediaStart.WhenClicked)]
    public void ACopy_AGroup_AndAnotherSlide_KeepTheSettings(MediaStart start)
    {
        using Presentation presentation = MediaOps.Deck();
        MediaShape film = MediaOps.Film(presentation);
        MediaPlayback playback = MediaPlayback.Default with { Start = start, Loop = true, Volume = MediaVolume.Low, HideWhenNotPlaying = true };
        film.Playback = playback;
        Slide home = film.FindAncestor<Slide>()!;
        Slide other = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var target = Presentation.Create();
        Slide far = target.Slides.Add(target.Masters[0].Layouts[0]);

        AssertSettings(other.Shapes.Shapes.InsertCopy(0, film));
        AssertSettings(far.Shapes.Shapes.InsertCopy(0, film));
        Assert.HasCount(1, EffectNodes.Of(other.Timing!));
        MediaShape animated = other.Shapes.Shapes.InsertCopy(0, film, null, new ShapeCopyOptions { IncludeAnimations = true });
        Assert.AreEqual(playback, animated.Playback);

        ShapeGroup group = home.Shapes.Group([film, home.Shapes.Shapes.AddTextBox(film.GetEffectiveFrame().Value.Bounds, "x")]);
        AssertSettings(film);
        _ = home.Shapes.Ungroup(group);
        AssertSettings(film);
        film.MoveTo(other.Shapes.Shapes, 0);
        AssertSettings(film);

        void AssertSettings(MediaShape frame)
        {
            Assert.AreEqual(playback with { Start = MediaStart.WhenClicked }, frame.Playback);
        }
    }

    [TestMethod]
    public void TheStart_CanChange_AndLeavesNothingBehind()
    {
        using Presentation presentation = MediaOps.Deck();
        MediaShape film = MediaOps.Film(presentation);
        SlideTiming? timing = null;
        foreach (MediaStart start in new[] { MediaStart.InClickSequence, MediaStart.Automatically, MediaStart.WhenClicked, MediaStart.InClickSequence, MediaStart.WhenClicked })
        {
            film.Playback = film.Playback with { Start = start };
            timing = film.FindAncestor<Slide>()!.Timing!;

            Assert.AreEqual(start, film.Playback.Start);
            Assert.IsTrue(timing.IsCanonical);
            Assert.HasCount(start == MediaStart.WhenClicked ? 1 : 2, EffectNodes.Of(timing));
        }

        Assert.IsNull(CanonicalNodes.FindMainSequence(timing!));
        Assert.HasCount(1, EffectNodes.NodesOf(timing!.Root).OfType<MediaTimeNode>());
    }

    [TestMethod]
    public void AFrame_WithoutTiming_HasTheDefault()
    {
        using Presentation presentation = MediaOps.Deck();

        Assert.AreEqual(MediaPlayback.Default, MediaOps.Sound(presentation).Playback);
        Assert.IsFalse(MediaOps.Sound(presentation).IsNarration);
        Assert.IsNull(MediaOps.Sound(presentation).FindAncestor<Slide>()!.Timing);
    }

    private static MediaShape Frame(Presentation presentation, bool video)
    {
        return video ? MediaOps.Film(presentation) : MediaOps.Sound(presentation);
    }
}
