using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// What the poster says. Invite to something else.
const string Title = "Swim by\nmoonlight";
const string When = "3 July, the north pier, bring a towel";

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(60, (0, "1B1036"), (0.55, "7A2470"), (1, "FF7A59")));

VectorShape moon = Shape(slide, PresetShape.Ellipse, Box(7.6, 0.9, 4.6, 4.6), Gradient(90, (0, "FFF3C4"), (1, "FFB347")));
moon.Format.Effects = new EffectList { Glow = new Glow(Color("FFD98088"), Length.FromPoints(60)) };
VectorShape swimmer = Shape(slide, PresetShape.Ellipse, Box(6.458, 5.604, 0.417, 0.417), Fill.Solid(Color("FF4D6D")));

// The sea is the path data of SVG. It is wider than the slide, so that it can sway.
VectorShape sea = Shape(slide, PresetShape.Rectangle, Box(-0.8, 0, 1.12 * 1280 / 96, 7.5), Fill.Solid(Color("120A28")));
sea.Geometry = CustomGeometry.FromSvgPathData(
    "M0 560 C200 500 380 620 640 560 S1060 500 1280 570 L1280 720 L0 720 Z", new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });

VectorShape title = Text(slide, Box(0.7, 0.8, 7.4, 3.4), Title, 88, "FFFFFF");
_ = Text(slide, Box(0.7, 6.5, 8, 0.6), When, 24, "FFD9C2");

// The moon rises and slows down. A path is in parts of the slide, away from where the shape stands: 0.778 is most of the height.
Move(moon, 0, 4.5, "M 0 0.778 L 0 0 E").Decelerate = Ratio.One;

EffectTiming sway = Move(sea, 0, 3.5, "M -0.02 0 L 0.02 0 E");
sway.Accelerate = Ratio.FromPercent(50);
sway.Decelerate = Ratio.FromPercent(50);
sway.AutoReverse = true;
sway.Repeat = EffectRepeat.UntilEndOfSlide;

_ = Animate(slide, title, EffectPresets.Resolve(AnimationPreset.Fade), 1.8, 1.2);

// The swimmer appears outside of the slide, and follows two curves along the waves.
_ = Animate(slide, swimmer, EffectPresets.Resolve(AnimationPreset.Fade), 3, 0.02);
_ = Move(swimmer, 3, 12, "M -0.56 -0.003 C -0.385 -0.086 -0.227 0.081 0 -0.003 C 0.227 -0.086 0.367 -0.086 0.56 0.011 E");

deck.Save("poster.pptx");

// Moves a shape along a path, at an even speed.
EffectTiming Move(Shape shape, double start, double seconds, string path)
{
    EffectTiming timing = Animate(slide, shape, EffectPresets.Resolve(AnimationPreset.MotionUser), start, seconds, new EffectOptions { Path = MotionRoute.Parse(path) }).Timing;
    (timing.Accelerate, timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
    return timing;
}

// Places and sizes in inches, on a slide of 13.333 by 7.5.
static Rect2D Box(double x, double y, double width, double height) =>
    new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));

// Six digits for red, green and blue. Two more, as in CSS, say how opaque the color is: 80 is half.
static ColorSpec Color(string hex)
{
    var color = ColorSpec.FromHex(hex[..6]);
    return hex.Length == 6 ? color : color.WithAlpha(Ratio.FromFraction(Convert.ToByte(hex[6..], 16) / 255.0));
}

static Fill Gradient(double degrees, params (double Position, string Color)[] stops) => Fill.LinearGradient(
    Angle.FromDegrees(degrees), [.. stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), Color(stop.Color)))]);

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, Fill fill)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = fill;
    shape.Format.Line = new LineProperties { Fill = Fill.None };
    return shape;
}

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Length.FromPoints(points);
            run.Properties.Bold = points > 40;
            run.Properties.Fill = Fill.Solid(Color(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, EffectPresetKey effect, double start, double seconds, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, effect, EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
