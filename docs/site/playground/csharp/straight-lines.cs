using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Try 3, 6 or 12.
const int Dots = 8;

using var deck = Presentation.Create();
Slide slide = Blank(deck, "FBF3E4");
_ = Shape(slide, PresetShape.Ellipse, Box(500, 60, 600, 600), Solid("22223B"));
string[] colors = ["FF595E", "FF924C", "FFCA3A", "8AC926", "1FC2B0", "1982C4", "6A4CF2", "F15BB5"];

const double Radius = 270;
for (int i = 0; i < Dots; i++)
{
    double angle = Math.PI * i / Dots;
    (double x, double y) = (Radius * Math.Cos(angle), Radius * Math.Sin(angle));
    VectorShape way = Draw(slide, Box(500, 60, 600, 600), $"M{300 - x:0.#} {300 - y:0.#} L{300 + x:0.#} {300 + y:0.#}", Fill.None, Line("6C6D94", 2));

    VectorShape dot = Shape(slide, PresetShape.Ellipse, Box(800 - x - 22, 360 - y - 22, 44, 44), Solid(colors[i % colors.Length]));

    // There and back on a straight line. Every dot begins a little later than the one before it.
    const double Seconds = 2;
    double start = 0.5 + (Seconds * i / Dots);
    AnimationEffect run = Move(slide, dot, start, Seconds, (2 * x, 2 * y));
    run.Timing.Accelerate = Ratio.FromPercent(50);
    run.Timing.Decelerate = Ratio.FromPercent(50);
    Forever(run);
    if (i > 0)
    {
        _ = Animate(slide, dot, AnimationPreset.Fade, start, 0.3);
        _ = Animate(slide, way, AnimationPreset.Fade, start, 0.6);
    }
}

_ = Text(slide, Box(64, 70, 420, 240), "Nobody\ngoes in\na circle", 72, "22223B");
_ = Text(slide, Box(68, 580, 400, 80), "Follow one dot. It only knows\none straight line.", 24, "6B6A7D");

deck.Save("straight-lines.pptx");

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

// A shape from the path data of SVG. The numbers of the path are pixels in the frame of the shape.
static VectorShape Draw(Slide slide, Rect2D place, string path, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, place);
    var frame = new SvgViewBox(0, 0, place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = frame });
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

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
