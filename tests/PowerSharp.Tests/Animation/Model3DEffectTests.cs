// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Media.Models;

namespace PowerSharp.Tests.Animation;

/// <summary>The effects that PowerPoint offers for 3D models only: Arrive, Leave, Turntable, Swing and Jump and Turn (T20.15.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-182")]
[Requirement("SR-ANI-218")]
public sealed class Model3DEffectTests
{
    public static IEnumerable<object[]> Presets => EffectPresets.All.Where(static preset => preset.IsFor3DModel)
        .SelectMany(static preset => preset.Subtypes.Select(subtype => new object[] { preset.Key.Class, preset.Key.PresetId, subtype.Id }));

    [TestMethod]
    public void TheCatalog_HasFivePresetsForModels_WithTwelveOptionsEach()
    {
        EffectPreset[] presets = [.. EffectPresets.All.Where(static preset => preset.IsFor3DModel)];

        Assert.AreEqual(
            "Entrance arrive 60/128, Exit leave 60/128, Emphasis turntable 37/128, Emphasis swing 38/128, Emphasis jumpAndTurn 39/2",
            string.Join(", ", presets.OrderBy(static preset => preset.Key.Class == EffectClass.Entrance ? 0 : preset.Key.Class == EffectClass.Exit ? 1 : 2).ThenBy(static preset => preset.Key.PresetId)
                .Select(static preset => string.Create(CultureInfo.InvariantCulture, $"{preset.Key.Class} {preset.Name} {preset.Key.PresetId}/{preset.Key.Subtype}"))));
        Assert.IsTrue(presets.All(static preset => preset.Subtypes.Count == 12 && preset.Subtypes.All(static subtype => subtype.HasTemplate)));
    }

    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void AnEffect_IsReadBackAsItsPreset(EffectClass effectClass, int preset, int subtype)
    {
        var key = new EffectPresetKey(effectClass, preset, subtype);
        using Presentation presentation = Deck(key, null);
        using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(presentation));
        using Presentation strict = AnimationDeck.Load(AnimationDeck.Save(presentation, new SaveOptions { Pptx = new PowerSharp.Formats.Pptx.PptxSaveOptions { Conformance = PowerSharp.Formats.Pptx.OoxmlConformance.Strict } }));

        foreach (Presentation each in new[] { presentation, loaded, strict })
        {
            AnimationEffect effect = EffectOf(each);
            Assert.AreEqual(key, effect.Preset);
            Assert.AreEqual(effectClass, effect.Preset.Class);
            Assert.IsTrue(effect.MatchesTemplate);
            Assert.IsEmpty(each.Slides[0].Timing!.Builds);
        }
    }

    // The model turns in its frame. The frame itself neither turns nor moves, and the state says what happens to the model (FR-ANI-425, RR-ANI-016).
    [TestMethod]
    [DataRow(AnimationPreset.Turntable, AnimationVariant.Right, 0.5, "3d.view.rotation.y=180")]
    [DataRow(AnimationPreset.Turntable, AnimationVariant.ObjectLeft, 0.25, "3d.object.rotation.y=")]
    [DataRow(AnimationPreset.Arrive, AnimationVariant.Right, 0, "3d.object.scale.x=0.8 3d.object.scale.y=0.8 3d.object.scale.z=0.8 3d.view.rotation.y=")]
    [DataRow(AnimationPreset.Leave, AnimationVariant.Right, 0.5, "3d.object.scale.x=0. 3d.object.scale.y=0. 3d.object.scale.z=0. 3d.view.rotation.y=")]
    [DataRow(AnimationPreset.Swing, AnimationVariant.Up, 0.3, "3d.view.rotation.x=")]
    [DataRow(AnimationPreset.JumpAndTurn, AnimationVariant.ObjectLeft, 0.5, "3d.object.rotation.y= 3d.object.scale.x= 3d.object.scale.y= 3d.object.scale.z= 3d.object.translation.y=")]
    public void TheTimeline_ChangesTheModelAndNotItsFrame(AnimationPreset type, AnimationVariant option, double progress, string expected)
    {
        using Presentation presentation = Deck(EffectPresets.Resolve(type, option), null);
        Slide slide = presentation.Slides[0];
        TimeSpan duration = EffectOf(presentation).Timing.Duration!.Value;

        TargetAnimationState state = SlideTimeline.Compile(slide).Evaluate(new TimelinePosition(1, duration * progress)).Shapes.Values.Single();

        string[] found = [.. state.OtherAttributes.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={Math.Round(pair.Value.Number!.Value, 3)}"))];
        string[] parts = expected.Split(' ');
        Assert.HasCount(parts.Length, found, string.Join(' ', found));
        for (int i = 0; i < parts.Length; i++)
        {
            Assert.StartsWith(parts[i], found[i]);
        }

        Assert.AreEqual((Angle.Zero, 1d, 1d, SlidePoint.Zero), (state.Rotation, state.ScaleX, state.ScaleY, state.Offset));
    }

    // The three intensities and the two amounts of PowerPoint, and an angle that it does not offer.
    [TestMethod]
    [DataRow(AnimationPreset.Arrive, "10 20 40 33.3")]
    [DataRow(AnimationPreset.Leave, "10 20 40 90")]
    [DataRow(AnimationPreset.Swing, "10 20 40 5.5")]
    [DataRow(AnimationPreset.Turntable, "180 360 720 -90")]
    public void AnEffectWithAnotherAngle_IsStillItsPreset(AnimationPreset type, string angles)
    {
        foreach (string angle in angles.Split(' '))
        {
            double degrees = double.Parse(angle, CultureInfo.InvariantCulture);
            using Presentation presentation = Deck(EffectPresets.Resolve(type), new EffectOptions { Angle = Angle.FromDegrees(degrees), Duration = TimeSpan.FromSeconds(3) });
            using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(presentation));
            AnimationEffect effect = EffectOf(loaded);

            Assert.IsTrue(effect.MatchesTemplate, angle);
            double largest = effect.Behaviors.OfType<AnimateRotationBehavior>().SingleOrDefault()?.By?.Degrees
                ?? effect.Behaviors.OfType<AnimateBehavior>().First().Keyframes.Max(static frame => Math.Abs(((FloatVariant)frame.Value!).Value));
            Assert.AreEqual(degrees, largest, 0.05);
        }
    }

    // PowerPoint cuts the values off after four decimals: 20 degrees times 0.951498 is 19.02996.
    [TestMethod]
    public void AKeyframe_IsCutOffAsPowerPointDoes()
    {
        using Presentation presentation = Deck(EffectPresets.Resolve(AnimationPreset.Arrive), null);
        AnimateBehavior turn = EffectOf(presentation).Behaviors.OfType<AnimateBehavior>().First();

        Assert.AreEqual("3d.view.rotation.y", turn.AttributeNames.Single().ToString());
        Assert.AreEqual(BehaviorAdditive.Sum, turn.Additive);
        Assert.AreEqual(31, turn.Keyframes.Count);
        Assert.AreEqual(-20f, ((FloatVariant)turn.Keyframes[0].Value!).Value);
        Assert.AreEqual(-19.0299f, ((FloatVariant)turn.Keyframes[4].Value!).Value);
    }

    [TestMethod]
    [DataRow(50, 0.25f)]
    [DataRow(100, 0.5f)]
    [DataRow(200, 1f)]
    public void AJump_HasItsOwnCurvesForEachAmount(int percent, float height)
    {
        using Presentation presentation = Deck(EffectPresets.Resolve(AnimationPreset.JumpAndTurn, AnimationVariant.Right), new EffectOptions { Amount = Ratio.FromPercent(percent) });
        AnimationEffect effect = EffectOf(presentation);
        AnimateBehavior[] behaviors = [.. effect.Behaviors.Cast<AnimateBehavior>()];

        Assert.AreEqual(
            "3d.view.rotation.y 3d.view.translation.y 3d.view.scale.x 3d.view.scale.y 3d.view.scale.z",
            string.Join(' ', behaviors.Select(static behavior => behavior.AttributeNames.Single())));
        Assert.AreEqual(height, behaviors[1].Keyframes.Max(static frame => ((FloatVariant)frame.Value!).Value), 0.001f);
        Assert.IsTrue(effect.MatchesTemplate);

        behaviors[1].Keyframes.Replace(40, behaviors[1].Keyframes[40] with { Value = new FloatVariant(3) });
        Assert.IsFalse(effect.MatchesTemplate, "An edited jump is no longer the preset.");
    }

    [TestMethod]
    public void AnAmountWithoutCurves_AndAnAngleOfAJump_AreRefused()
    {
        EffectPresetKey jump = EffectPresets.Resolve(AnimationPreset.JumpAndTurn);

        StringAssert.Contains(Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Deck(jump, new EffectOptions { Amount = Ratio.FromPercent(75) })).Message, "50%, 100%, 200%");
        _ = Assert.ThrowsExactly<ArgumentException>(() => Deck(jump, new EffectOptions { Angle = Angle.FromDegrees(20) }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Deck(EffectPresets.Resolve(AnimationPreset.Swing), new EffectOptions { Amount = Ratio.FromPercent(50) }));
    }

    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void AnotherShape_TakesNone(EffectClass effectClass, int preset, int subtype)
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(slide.Shapes.FindById(2)!, new EffectPresetKey(effectClass, preset, subtype), EffectTrigger.OnClick));
        StringAssert.Contains(error.Message, "3D model");
        Assert.IsEmpty(sequence.Effects);
    }

    [TestMethod]
    public void AModel_TakesTheOtherEffectsToo()
    {
        using Presentation presentation = Deck(EffectPresets.Resolve(AnimationPreset.Fade, effectClass: EffectClass.Entrance), null);
        Assert.IsTrue(EffectOf(presentation).MatchesTemplate);
    }

    // The mirrored effect is the one that the catalog makes for the other direction, with the angle and the amount that it had.
    [TestMethod]
    [DataRow(AnimationPreset.Arrive, AnimationVariant.Right, MirrorAxis.Horizontal, AnimationVariant.Left)]
    [DataRow(AnimationPreset.Arrive, AnimationVariant.Right, MirrorAxis.Vertical, AnimationVariant.Right)]
    [DataRow(AnimationPreset.Leave, AnimationVariant.Up, MirrorAxis.Vertical, AnimationVariant.Down)]
    [DataRow(AnimationPreset.Swing, AnimationVariant.Clockwise, MirrorAxis.Vertical, AnimationVariant.Counterclockwise)]
    [DataRow(AnimationPreset.Turntable, AnimationVariant.ObjectLeft, MirrorAxis.Horizontal, AnimationVariant.ObjectRight)]
    [DataRow(AnimationPreset.Turntable, AnimationVariant.ObjectBack, MirrorAxis.Vertical, AnimationVariant.ObjectFront)]
    [DataRow(AnimationPreset.JumpAndTurn, AnimationVariant.ObjectClockwise, MirrorAxis.Horizontal, AnimationVariant.ObjectCounterclockwise)]
    [Requirement("FR-ANI-237")]
    public void AMirroredEffect_TurnsTheOtherWay(AnimationPreset type, AnimationVariant before, MirrorAxis axis, AnimationVariant after)
    {
        EffectOptions options = type == AnimationPreset.JumpAndTurn ? new EffectOptions { Amount = Ratio.FromPercent(200) } : new EffectOptions { Angle = Angle.FromDegrees(40) };
        using Presentation presentation = Deck(EffectPresets.Resolve(type, before), options);
        using Presentation expected = Deck(EffectPresets.Resolve(type, after), options);
        string original = Timing(presentation);

        presentation.Slides[0].Timing!.Mirror(axis);
        Assert.AreEqual(Timing(expected), Timing(presentation));

        presentation.Slides[0].Timing!.Mirror(axis);
        Assert.AreEqual(original, Timing(presentation));
    }

    private static Presentation Deck(EffectPresetKey preset, EffectOptions? options)
    {
        Presentation presentation = AnimationDeck.Create();
        Slide slide = presentation.Slides[0];
        Model3DShape model = slide.Shapes.Shapes.AddModel3D(new MemoryStream(AddModel3DTests.Glb("-1,-1,-1", "1,1,1")), new Rect2D(new Length(914_400), new Length(914_400), new Length(1_828_800), new Length(1_828_800)));
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(model, preset, EffectTrigger.OnClick, options);
        return presentation;
    }

    private static AnimationEffect EffectOf(Presentation presentation)
    {
        return presentation.Slides[0].Timing!.MainSequence.Effects.Single();
    }

    private static string Timing(Presentation presentation)
    {
        string text = AnimationDeck.Text(AnimationDeck.Save(presentation), "ppt/slides/slide1.xml");
        return text[text.IndexOf("<p:timing", StringComparison.Ordinal)..];
    }
}
