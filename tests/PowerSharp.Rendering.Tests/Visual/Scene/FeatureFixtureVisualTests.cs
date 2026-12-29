// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Visual.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>Text in every warp preset, each kind of effect on three outlines and every preset shadow (T24.26.03).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-008")]
[Requirement("TR-SCN-009")]
public sealed class FeatureFixtureVisualTests
{
    /// <summary>A font that Windows and macOS have.</summary>
    private const string Font = "Arial";

    internal static readonly VisualFixture Warps = new("warps", "Scene", CreateWarps, 0.90) { Scope = ScoreScope.Shape, Margin = 10, HasExpectedPictures = false };

    internal static readonly VisualFixture Effects = new("scene-effects", "Scene", CreateEffects, 0.95) { Scope = ScoreScope.Shape, Margin = 24, HasExpectedPictures = false };

    internal static readonly VisualFixture PresetShadows = new("preset-shadows", "Scene", CreatePresetShadows, 0.95) { Scope = ScoreScope.Shape, Margin = 40, HasExpectedPictures = false };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Warps_LookAsInPowerPoint()
    {
        Warps.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Effects_LookAsInPowerPoint()
    {
        Effects.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PresetShadows_LookAsInPowerPoint()
    {
        PresetShadows.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    public void TheDecks_HaveEveryPreset()
    {
        using Presentation warps = Warps.Load();
        using Presentation shadows = PresetShadows.Load();

        Assert.HasCount(Presets().Count(), Names(warps));
        Assert.HasCount(20, Names(shadows));

        static IReadOnlyList<string> Names(Presentation deck)
        {
            return [.. Enumerable.Range(1, deck.Slides.Count).SelectMany(page => VisualFixture.Shapes(deck, page)).Select(static shape => shape.Name).Distinct()];
        }
    }

    private static IEnumerable<TextWarpPreset> Presets()
    {
        return Enum.GetValues<TextWarpPreset>().Where(static preset => preset is not (TextWarpPreset.Unknown or TextWarpPreset.NoShape));
    }

    private static Presentation CreateWarps()
    {
        var deck = Presentation.Create();
        Slide? slide = null;
        int index = 0;
        foreach (TextWarpPreset preset in Presets())
        {
            if (index % 12 == 0)
            {
                slide = AddSlide(deck);
            }

            double x = 30 + (index % 4 * 232);
            double y = 24 + (index % 12 / 4 * 176);
            index++;
            AddLabel(slide!, x, y - 14, 200, preset.ToString());

            // Presets that follow a ring or an arch lay out one line; the button has three.
            string text = preset is TextWarpPreset.Button or TextWarpPreset.ButtonPour ? "Upper\nMiddle\nLower" : "Warped text";
            VectorShape shape = AddText(slide!, preset.ToString(), x, y + 6, 196, 130, text, 32, frame: false);
            SetText(shape.TextBody!, 32, Blue);
            foreach (Run run in shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
            {
                run.Properties.Bold = true;
                run.Properties.Latin = new TextFont(Font);
            }

            shape.TextBody.Properties.Warp = new TextWarp(preset);
        }

        return deck;
    }

    private static Presentation CreateEffects()
    {
        var deck = Presentation.Create();
        ColorSpec dark = Rgb(0x18, 0x20, 0x40).WithAlpha(Ratio.FromPercent(65));
        OuterShadow outer = new(dark, Length.FromPoints(6), Length.FromPoints(7), Angle.FromDegrees(60), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, false);
        (string Name, EffectList List)[] effects =
        [
            ("outer shadow", new EffectList(OuterShadow: outer)),
            ("inner shadow", new EffectList(InnerShadow: new InnerShadow(dark, Length.FromPoints(6), Length.FromPoints(6), Angle.FromDegrees(225)))),
            ("glow", new EffectList(Glow: new Glow(Rgb(0x30, 0xB0, 0x60).WithAlpha(Ratio.FromPercent(60)), Length.FromPoints(10)))),
            ("soft edge", new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(6)))),
            ("blur", new EffectList(Blur: new Blur(Length.FromPoints(4)))),
            ("fill overlay", new EffectList(FillOverlay: new FillOverlay(Fill.Solid(Rgb(0x40, 0xC0, 0xF0)), BlendMode.Multiply))),
            ("reflection", new EffectList(Reflection: Reflection.Default with
            {
                StartOpacity = Ratio.FromPercent(50),
                EndOpacity = Ratio.Zero,
                EndPosition = Ratio.FromPercent(60),
                Distance = Length.FromPoints(2),
                Direction = Angle.FromDegrees(90),
                ScaleY = Ratio.FromPercent(-100),
                Alignment = RectAlignment.BottomLeft,
                RotateWithShape = false,
            })),
        ];
        FormattingReferenceDecks.Tiles? tiles = null;
        int count = 0;
        foreach ((string name, EffectList list) in effects)
        {
            foreach (PresetShape outline in new[] { PresetShape.Star5, PresetShape.Donut, PresetShape.RightArrow })
            {
                tiles = count++ % 12 == 0 ? new FormattingReferenceDecks.Tiles(deck, 4, 3) : tiles;
                VectorShape shape = tiles!.Add($"{name} {outline}", outline, 90, 78);
                shape.Format.Fill = Fill.Solid(Orange);
                shape.Format.Line = Line(1.5);
                shape.Format.Effects = list;
            }
        }

        return deck;
    }

    private static Presentation CreatePresetShadows()
    {
        var deck = Presentation.Create();
        FormattingReferenceDecks.Tiles tiles = new(deck, 5, 2);
        foreach (PresetShadowKind kind in Enum.GetValues<PresetShadowKind>().Where(static kind => kind != PresetShadowKind.Unknown))
        {
            VectorShape shape = tiles.Add(kind.ToString(), PresetShape.RoundRectangle, 92, 84);
            shape.Format.Fill = Fill.Solid(Blue);
            shape.Format.Effects = new EffectList(PresetShadow: new PresetShadow(kind, Rgb(0x60, 0x60, 0x68), Length.FromPoints(8), Angle.FromDegrees(45)));
        }

        return deck;
    }
}
