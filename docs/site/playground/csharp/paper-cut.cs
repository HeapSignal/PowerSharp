using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Sheets of paper from the back to the front: the color, the hole as the path data of SVG, and how much the sheet grows when you come closer. Try other colors.
(string Color, string Hole, double Growth)[] sheets =
[
    ("F28F5B", "H430 C330 90 410 190 340 300 S420 470 520 520 S760 500 850 540 S960 400 900 300 S960 110 860 0", 106),
    ("C8553D", "H310 C220 120 320 230 230 350 S330 540 470 580 S800 560 930 600 S1090 430 1010 320 S1080 130 990 0", 116),
    ("6B2737", "H190 C110 140 210 260 120 400 S250 610 430 640 S840 620 1010 660 S1210 470 1130 340 S1190 150 1110 0", 130),
];

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(90, (0, "FFF0CF"), (1, "FFC68A")));

VectorShape sun = Paper(PresetShape.Ellipse, Box(5.35, 0.75, 2.5, 2.5), "FFFFFF");
_ = Animate(slide, sun, EffectPresets.Resolve(AnimationPreset.Ascend), 0.9, 0.9);

for (int i = 0; i < sheets.Length; i++)
{
    // The path goes along the edge of the slide and around the hole. It is drawn on 1280 by 720.
    VectorShape sheet = Paper(PresetShape.Rectangle, Box(0, 0, 1280 / 96.0, 7.5), sheets[i].Color);
    sheet.Geometry = CustomGeometry.FromSvgPathData($"M0 0 {sheets[i].Hole} H1280 V720 H0 Z", new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });

    // Each sheet falls into its place, and then the front ones grow more than those behind, as if you walked in.
    _ = Animate(slide, sheet, EffectPresets.Resolve(AnimationPreset.Zoom, AnimationVariant.Out), 0.25 * i, 0.9);
    AnimationEffect closer = Animate(slide, sheet, EffectPresets.Resolve(AnimationPreset.GrowShrink), 2.2, 4, new EffectOptions { Amount = Ratio.FromPercent(sheets[i].Growth) });
    closer.Timing.AutoReverse = true;
    closer.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}

VectorShape title = Text(slide, Box(3.9, 3.2, 5.5, 1.6), "Step inside", 66, "6B2737");
title.TextBody!.Properties.Anchor = TextAnchor.Center;
_ = Animate(slide, title, EffectPresets.Resolve(AnimationPreset.Fade), 1.4, 0.7);

deck.Save("paper-cut.pptx");

// What makes it look like paper is the shadow on the sheet behind.
VectorShape Paper(PresetShape form, Rect2D place, string color)
{
    VectorShape paper = slide.Shapes.Shapes.AddGeometry(form, place);
    paper.Format.Fill = Fill.Solid(ColorSpec.FromHex(color));
    paper.Format.Line = new LineProperties { Fill = Fill.None };
    ColorSpec shadow = ColorSpec.FromHex("3A0F1C").WithAlpha(Ratio.FromPercent(60));
    paper.Format.Effects = new EffectList
    {
        OuterShadow = OuterShadow.Default(shadow) with { BlurRadius = Length.FromPoints(16), Distance = Length.FromPoints(5), Direction = Angle.FromDegrees(90) },
    };
    return paper;
}

// Places and sizes in inches, on a slide of 13.333 by 7.5.
static Rect2D Box(double x, double y, double width, double height) =>
    new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));

static Fill Gradient(double degrees, params (double Position, string Color)[] stops) => Fill.LinearGradient(
    Angle.FromDegrees(degrees), [.. stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), ColorSpec.FromHex(stop.Color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.Alignment = ParagraphAlignment.Center;
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Length.FromPoints(points);
            run.Properties.Bold = true;
            run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, EffectPresetKey effect, double start, double seconds, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, effect, EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
