using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(45, "D3F5E4", "A9E5D2"));

// The diagram takes its colors from the theme of the slide.
slide.ThemeOverride = new ThemeOverride();
slide.ThemeOverride.InitializeFromInherited(ThemeComponents.Colors);
slide.ThemeOverride.Colors!.Accent1 = ColorSpec.FromHex("0C5B50");

_ = Text(slide, Box(72, 60, 520, 330), "Ship it,\nthen do it\nagain", 84, "08372F");
_ = Text(slide, Box(72, 606, 480, 60), "One turn takes a week", 30, "1F5A4E");

// The work goes around, behind the steps. A turn takes five seconds here.
VectorShape work = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(879, 112, 42, 42));
work.Format.Fill = Fill.Solid(ColorSpec.FromHex("FF6B35"));
work.Format.Line = new LineProperties { Fill = Fill.None };
MotionRoute circle = new MotionPathBuilder().MoveTo(SlidePoint.Zero).ArcTo(new SlidePoint(0, 238 / 720.0), 238 / 1280.0, 238 / 720.0, Angle.FromDegrees(-90), Angle.FromDegrees(360)).End().Build();
_ = Animate(slide, work, AnimationPreset.Fade, 2.2, 0.1);
EffectTiming turn = Animate(slide, work, AnimationPreset.MotionUser, 2.2, 5, kind: EffectClass.MotionRoute, options: new EffectOptions { Path = circle }).Timing;
(turn.Accelerate, turn.Decelerate, turn.Repeat) = (Ratio.Zero, Ratio.Zero, EffectRepeat.UntilEndOfSlide);

// Add a step, or try SmartArtLayout.BasicChevronProcess.
string[] steps = ["Sketch", "Build", "Test", "Ship", "Learn"];
DiagramShape diagram = slide.Shapes.Shapes.AddSmartArt(Box(560, 40, 680, 640), SmartArtLayout.BasicCycle, new SmartArtCreateOptions
{
    Nodes = [.. steps.Select(step => new SmartArtNodeSpec(step))],
});
_ = Animate(slide, diagram, AnimationPreset.Wheel, 0.3, 2, AnimationVariant.Wheel1);

deck.Save("cycle.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(86));
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Pixels(size);
            run.Properties.Bold = size > 40;
            run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, AnimationVariant from = AnimationVariant.None, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, from, kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
