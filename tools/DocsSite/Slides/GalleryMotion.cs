// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Transitions;

namespace PowerSharp.DocsSite.Slides;

/// <summary>What moves on the slides of <see cref="GallerySlides"/>. The effects are those of PowerPoint, so they play there as well as in the page. Every slide starts by itself and goes on to the next one.</summary>
internal static class GalleryMotion
{
    /// <summary>Adds the transitions and the effects to a deck that has the slides of <see cref="GallerySlides.All"/> in their order.</summary>
    public static void AddTo(Presentation deck)
    {
        (TransitionKind Kind, TransitionOptions? Options, Action<Slide> Effects)[] slides =
        [
            (TransitionKind.Fade, null, Mountains),
            (TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), Listeners),
            (TransitionKind.Push, new SideDirectionOptions(SideDirection.Left), Cycle),
            (TransitionKind.Fade, null, Departures),
            (TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), SquareWave),
            (TransitionKind.Push, new SideDirectionOptions(SideDirection.Left), Sunburst),
            (TransitionKind.Fade, null, Glass),
            (TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), Blocks),
            (TransitionKind.Fade, null, Loud),
        ];
        for (int i = 0; i < slides.Length; i++)
        {
            Slide slide = deck.Slides[i];
            SlideTransition transition = slide.GetOrCreateTransition();
            transition.Set(slides[i].Kind, slides[i].Options);
            transition.Duration = TimeSpan.FromMilliseconds(700);
            transition.AdvanceAfter = TimeSpan.FromSeconds(6);
            slides[i].Effects(slide);
        }
    }

    // The sun rises behind the ridges, which come up one after the other.
    private static void Mountains(Slide slide)
    {
        ShapeList shapes = slide.Shapes.Shapes;
        Enter(slide, shapes[0], AnimationPreset.Fade, 400, 2200);
        Enter(slide, shapes[1], AnimationPreset.Fly, 200, 2400, AnimationVariant.Bottom);
        for (int i = 2; i < 7; i++)
        {
            Enter(slide, shapes[i], AnimationPreset.Fly, 110 * (i - 2), 900, AnimationVariant.Bottom);
        }

        Enter(slide, shapes[7], AnimationPreset.Fade, 1700, 900);
        Enter(slide, shapes[8], AnimationPreset.Fade, 2200, 900);
    }

    private static void Listeners(Slide slide)
    {
        ShapeList shapes = slide.Shapes.Shapes;
        Enter(slide, shapes[1], AnimationPreset.Fade, 200, 700);
        Enter(slide, shapes[3], AnimationPreset.Wipe, 500, 2200, AnimationVariant.Left);
        Enter(slide, shapes[2], AnimationPreset.Zoom, 2500, 400, AnimationVariant.In);
    }

    private static void Cycle(Slide slide)
    {
        _ = slide.GetOrCreateTiming().MainSequence.AddEffects(
            slide.Shapes.Shapes.OfType<DiagramShape>().First(), DiagramBuildKind.One, EffectPresets.Resolve(AnimationPreset.Zoom, AnimationVariant.In), EffectTrigger.AfterPrevious, new EffectOptions { Duration = TimeSpan.FromMilliseconds(280) });
    }

    private static void Departures(Slide slide)
    {
        Enter(slide, slide.Shapes.Shapes[2], AnimationPreset.Wipe, 300, 1800, AnimationVariant.Top);
        Enter(slide, slide.Shapes.Shapes[1], AnimationPreset.Fade, 1800, 500);
    }

    // Each sum draws itself from the left, the best one last.
    private static void SquareWave(Slide slide)
    {
        ShapeList shapes = slide.Shapes.Shapes;
        for (int i = 0; i < 4; i++)
        {
            Enter(slide, shapes[i], AnimationPreset.Wipe, 200 + (500 * i), i == 3 ? 2000 : 1300, AnimationVariant.Left);
        }

        Enter(slide, shapes[5], AnimationPreset.Fade, 2300, 900);
    }

    private static void Sunburst(Slide slide)
    {
        Enter(slide, slide.Shapes.Shapes.OfType<ChartShape>().First(), AnimationPreset.Wheel, 300, 1800);
    }

    private static void Glass(Slide slide)
    {
        Shape[] shapes = [.. slide.Shapes.Shapes];
        Shape[] bars = shapes[^12..];
        Enter(slide, shapes.OfType<ChartShape>().First(), AnimationPreset.Wheel, 300, 1500);
        for (int i = 0; i < bars.Length; i++)
        {
            Enter(slide, bars[i], AnimationPreset.Wipe, 300 + (90 * i), 600, AnimationVariant.Bottom);
        }
    }

    // The blocks fall into place from the back to the front.
    private static void Blocks(Slide slide)
    {
        Shape[] blocks = [.. slide.Shapes.Shapes.Skip(2)];
        for (int i = 0; i < blocks.Length; i++)
        {
            Enter(slide, blocks[i], AnimationPreset.Fly, 200 + (130 * ((i / 5) + (i % 5))), 550, AnimationVariant.Top);
        }
    }

    private static void Loud(Slide slide)
    {
        ShapeList shapes = slide.Shapes.Shapes;
        for (int i = 0; i < 9; i++)
        {
            Enter(slide, shapes[8 - i], AnimationPreset.Zoom, 200 + (120 * i), 700, AnimationVariant.In);
        }

        Enter(slide, shapes[9], AnimationPreset.Zoom, 500, 700, AnimationVariant.In);
    }

    // An entrance that starts by itself, some time after the slide has appeared.
    private static void Enter(Slide slide, Shape shape, AnimationPreset type, int delay, int duration, AnimationVariant subtype = AnimationVariant.None)
    {
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(
            shape,
            EffectPresets.Resolve(type, subtype, EffectClass.Entrance),
            EffectTrigger.WithPrevious,
            new EffectOptions { Delay = TimeSpan.FromMilliseconds(delay), Duration = TimeSpan.FromMilliseconds(duration) });
    }
}
