using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// The colors behind the square. Red to green lies too.
string[] sky = ["0B0B0F", "FFFFFF"];

using var deck = Presentation.Create();
Slide slide = Blank(deck, "1F6F78");
VectorShape lie = Shape(slide, PresetShape.Rectangle, Box(0, 0, 1280, 720), Gradient(0, sky));

// All three have the same gray.
VectorShape left = Shape(slide, PresetShape.Rectangle, Box(90, 110, 90, 90), Solid("808080"));
VectorShape right = Shape(slide, PresetShape.Rectangle, Box(1100, 110, 90, 90), Solid("808080"));
VectorShape square = Shape(slide, PresetShape.Rectangle, Box(90, 285, 150, 150), Solid("808080"));
AnimationEffect run = Move(slide, square, 0.5, 5, (950, 0));
run.Timing.Accelerate = Ratio.FromPercent(30);
run.Timing.Decelerate = Ratio.FromPercent(30);
Forever(run);

VectorShape pill = Rounded(slide, Box(290, 540, 700, 104), 52, Solid("FFFFFF"));
VectorShape text = Text(slide, Box(290, 556, 700, 44), "This square never changes its color.", 32, "14213D", alignment: ParagraphAlignment.Center);
VectorShape hint = Text(slide, Box(290, 598, 700, 36), "Click here if you do not believe it", 20, "E4572E", alignment: ParagraphAlignment.Center);

// A click on the text takes the gradient away, and the next one brings it back.
foreach (VectorShape button in (VectorShape[])[pill, text, hint])
{
    InteractiveSequence clicks = slide.GetOrCreateTiming().AddInteractiveSequence(button);
    _ = clicks.AddEffect(lie, EffectPresets.Resolve(AnimationPreset.Fade, effectClass: EffectClass.Exit), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(1) });
    _ = clicks.AddEffect(lie, EffectPresets.Resolve(AnimationPreset.Fade, effectClass: EffectClass.Entrance), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(1) });
}

deck.Save("gray.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static Slide Blank(Presentation deck, string color)
{
    Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
    slide.Background.SetFill(Solid(color));
    return slide;
}

static Fill Solid(string color, double opacity = 1) => Fill.Solid(ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)));

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color, string font = "Archivo", ParagraphAlignment alignment = ParagraphAlignment.Left)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.Alignment = alignment;
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Pixels(size);
            run.Properties.Bold = size > 40;
            run.Properties.Fill = Solid(color);
            run.Properties.Latin = new TextFont(font);
        }
    }

    return box;
}

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

static VectorShape Rounded(Slide slide, Rect2D place, double radius, Fill fill, LineProperties? line = null)
{
    VectorShape shape = Shape(slide, PresetShape.RoundRectangle, place, fill, line);
    double side = Math.Min(place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(100_000 * radius / side));
    return shape;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

// Moves a shape along points, which are pixels away from where it stands.
static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, params (double X, double Y)[] points)
{
    var path = new MotionPathBuilder().MoveTo(SlidePoint.Zero);
    foreach ((double x, double y) in points)
    {
        path = path.LineTo(new SlidePoint(x / 1280, y / 720));
    }

    return Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions { Path = path.End().Build() });
}

// Goes on until the slide ends, there and back.
static void Forever(AnimationEffect effect, bool back = true)
{
    effect.Timing.AutoReverse = back;
    effect.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}
