using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using System.Text;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(90, "2A1B5E", "B63A6B", "FF7A45", "FFC56B"));

// The sun, and the light around it.
VectorShape light = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(170, -50, 940, 940));
light.Format.Fill = Fill.PathGradient(PathShadeKind.Circle, Center(),
    new GradientStop(Ratio.Zero, Light(0.8)), new GradientStop(Ratio.FromPercent(68), Light(0)), new GradientStop(Ratio.One, Light(0)));
light.Format.Line = NoLine();
VectorShape sun = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(522, 302, 236, 236));
sun.Format.Fill = Gradient(90, "FFF6D8", "FFD36E");
sun.Format.Line = NoLine();

// They rise from behind the mountains.
Rise(light);
Rise(sun);

// Each ridge is a line of peaks. Another number gives other mountains.
var random = new Random(7);
(string Top, string Foot)[] ridges = [("E2726A", "FFB277"), ("A84470", "E57C74"), ("6B2F6B", "A9507A"), ("3B2257", "5E3468"), ("1A1233", "1A1233")];
for (int i = 0; i < ridges.Length; i++)
{
    double level = 430 + (52 * i);
    var path = new StringBuilder($"M0 {level:0}");
    for (int x = 90; x <= 1280 + 90; x += 90)
    {
        path.Append($" L{Math.Min(x, 1280)} {level + random.Next(-58 + (8 * i), 30 - (3 * i))}");
    }

    path.Append(" L1280 720 L0 720 Z");
    VectorShape ridge = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    ridge.Geometry = CustomGeometry.FromSvgPathData(path.ToString(), new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    ridge.Format.Fill = Gradient(90, ridges[i].Top, ridges[i].Foot);
    ridge.Format.Line = NoLine();
    if (i < ridges.Length - 1)
    {
        Mist(i % 2 == 0 ? -260 : 420, level + 6, i % 2 == 0 ? 300 : -300);
    }
}

_ = Text(slide, Box(72, 56, 900, 210), "Nine days\nin the north", 92, "FFFFFF");
_ = Text(slide, Box(72, 640, 900, 56), "Tromsø to Bergen, by rail and by boat", 30, "FFE9C9");

deck.Save("mountains.pptx");

// A soft white cloud before a ridge, that drifts to one side and back.
void Mist(double x, double y, double drift)
{
    VectorShape mist = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x, y, 1100, 130));
    mist.Format.Fill = Fill.PathGradient(PathShadeKind.Circle, Center(), new GradientStop(Ratio.Zero, White(0.34)), new GradientStop(Ratio.FromPercent(70), White(0)), new GradientStop(Ratio.One, White(0)));
    mist.Format.Line = NoLine();
    EffectTiming timing = Move(slide, mist, 0, 9, (0, 0), (drift, 0)).Timing;
    (timing.AutoReverse, timing.Repeat) = (true, EffectRepeat.UntilEndOfSlide);
}

void Rise(VectorShape shape)
{
    EffectTiming timing = Move(slide, shape, 0, 6, (0, 230), (0, 0)).Timing;
    (timing.Accelerate, timing.Decelerate) = (Ratio.Zero, Ratio.One);
}

static ColorSpec White(double alpha) => ColorSpec.FromHex("FFF1E0").WithAlpha(Ratio.FromFraction(alpha));

static ColorSpec Light(double alpha) => ColorSpec.FromHex("FFE9A8").WithAlpha(Ratio.FromFraction(alpha));

static RelativeRect Center() => new(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50));

static LineProperties NoLine() => new() { Fill = Fill.None };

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
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

// Moves a shape along points, which are pixels away from where it stands.
static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, params (double X, double Y)[] points)
{
    MotionPathBuilder path = new MotionPathBuilder().MoveTo(new SlidePoint(points[0].X / 1280, points[0].Y / 720));
    foreach ((double x, double y) in points.Skip(1))
    {
        path = path.LineTo(new SlidePoint(x / 1280, y / 720));
    }

    return Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, kind: EffectClass.MotionRoute, options: new EffectOptions { Path = path.End().Build() });
}
