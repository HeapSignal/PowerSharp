using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;
using System.Globalization;

// How high the table is, in meters. A table of 3 m would save the breakfast. Try it.
const double tableHeight = 0.75;
const double omega = 460; // The toast turns this many degrees in a second.

double time = Math.Sqrt(2 * tableHeight / 9.81);
double angle = omega * time;
bool isDown = angle % 360 is > 90 and < 270;

using var deck = Presentation.Create();
Slide slide = Blank(deck, "8FD9D1");
const double Floor = 640, Slow = 8;
double meter = Math.Min(560, 440 / tableHeight), top = Floor - (tableHeight * meter);
Next(slide, TransitionKind.Fade, 0.5, 1 + (time * Slow) + 3.6);
_ = Shape(slide, PresetShape.Rectangle, Box(0, Floor, 1280, 80), Solid("F6EDDC"));
_ = Text(slide, Box(56, 36, 1100, 90), "Why toast lands on the butter", 64, "12343B");

// Real equations, written in LaTeX. PowerPoint can edit them.
Equation(170, string.Create(CultureInfo.InvariantCulture, $@"t = \sqrt{{\frac{{2h}}{{g}}}} = {time:0.00} \text{{ s}}"), 0.3);
Equation(330, string.Create(CultureInfo.InvariantCulture, $@"\text{{turn}} = {omega} \times {time:0.00} = {angle:0} °"), 0.6);

// The table, and in the same scale a mug of 11 cm and a cat of 27 cm.
_ = Rounded(slide, Box(740, top, 260, 16), 6, Solid("12343B"));
_ = Shape(slide, PresetShape.Rectangle, Box(770, top + 16, 14, Floor - top - 16), Solid("12343B"));
_ = Shape(slide, PresetShape.Rectangle, Box(956, top + 16, 14, Floor - top - 16), Solid("12343B"));
Picture(Box(790, top - (0.11 * meter), 0.16 * meter, 0.11 * meter), 90, 64, "FFFFFF", "M8 0 L62 0 L58 60 Q56 64 50 64 L20 64 Q14 64 12 60 Z M61 12 C96 8 94 46 59 44 L59 36 C82 38 84 18 60 20 Z");
double cat = 0.27 * meter;
Picture(Box(1146, Floor - cat, cat * 0.8, cat), 80, 100, "F28F3B", "M12 100 C2 70 14 52 22 46 C10 36 10 20 12 2 L28 14 C34 12 44 12 50 14 L66 2 C68 20 68 36 56 46 C66 52 80 74 70 100 Z");
for (int i = 0; i < 2; i++)
{
    VectorShape eye = Shape(slide, PresetShape.Ellipse, Box(1146 + (cat * (0.2 + (i * 0.22))), Floor - (cat * 0.82), cat * 0.12, cat * 0.12), Solid("12343B"));
    Ease(Move(slide, eye, 1, time * Slow, (0, cat * 0.12)));
}

// The toast is larger, so that you see its butter. It shows at equal steps of time, like in a photo with a flash. The first one falls and turns through all of them.
double width = Math.Max(90, 0.22 * meter), thick = width * 0.18, x = 1000 + (width * 0.46);
double way = Floor - top - (isDown ? thick * 0.45 : 0);
for (int i = 5; i >= 0; i--)
{
    double part = i / 6.0;
    VectorShape[] toast = Toast(top - (thick / 2) + (part * part * way), i > 0);
    foreach (VectorShape layer in toast)
    {
        if (i > 0)
        {
            layer.Transform = layer.Transform! with { Rotation = Angle.FromDegrees(part * angle) };
            _ = Animate(slide, layer, AnimationPreset.Fade, 1 + (part * time * Slow), 0.1);
        }
        else
        {
            Ease(Move(slide, layer, 1, time * Slow, (0, way)));
            AnimationEffect turn = Animate(slide, layer, AnimationPreset.Spin, 1, time * Slow, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(angle) });
            (turn.Timing.Accelerate, turn.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);

            // On the floor it tips over to the side that is nearer.
            _ = Animate(slide, layer, AnimationPreset.Spin, 1 + (time * Slow), 0.2, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees((Math.Round(angle / 180) * 180) - angle) });
        }
    }
}

VectorShape verdict = Text(slide, Box(56, 490, 690, 130), isDown ? "Butter side down." : "Butter side up!", 76, isDown ? "D62828" : "12343B");
_ = Animate(slide, verdict, AnimationPreset.Fly, 1.1 + (time * Slow), 0.4);

deck.Save("butter-side-down.pptx");

// A drawing whose path has its own pixels, in a frame of any size.
void Picture(Rect2D place, double width, double height, string color, string path)
{
    VectorShape shape = Shape(slide, PresetShape.Rectangle, place, Solid(color));
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, width, height) });
}

// Bread with butter on it. Both layers have the same frame, so they turn around the same middle.
VectorShape[] Toast(double y, bool isGhost)
{
    Rect2D frame = Box(x - (width / 2), y - (width / 2), width, width);
    double t = thick, m = width / 2;
    return
    [
        Draw(slide, frame, string.Create(CultureInfo.InvariantCulture, $"M0 {m - (t / 2)} L{width} {m - (t / 2)} L{width} {m + (t / 2)} L0 {m + (t / 2)} Z"), isGhost ? Solid("FFFFFF", 0.6) : Solid("9C5A2B")),
        Draw(slide, frame, string.Create(CultureInfo.InvariantCulture, $"M4 {m - (t / 2) - (t * 0.45)} L{width - 4} {m - (t / 2) - (t * 0.45)} L{width - 4} {m - (t / 2)} L4 {m - (t / 2)} Z"), Solid("FFC800", isGhost ? 0.8 : 1)),
    ];
}

void Equation(double y, string latex, double start)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(56, y, 640, 150), "");
    EquationItem equation = EquationItem.FromLatex(latex);
    equation.ApplyFormat(run => (run.Size, run.Fill) = (Pixels(56), Solid("12343B")));
    box.TextBody!.Paragraphs[0].InsertItem(0, equation);
    _ = Animate(slide, box, AnimationPreset.Fade, start, 0.4);
}

// Gravity: the whole way it gets faster.
static void Ease(AnimationEffect effect) => (effect.Timing.Decelerate, effect.Timing.Accelerate) = (Ratio.Zero, Ratio.One);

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
