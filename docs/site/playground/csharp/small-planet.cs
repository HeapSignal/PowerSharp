using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(35, "071A2B", "123B4A", "2B1B4D"));
var random = new Random(23);
for (int i = 0; i < 90; i++)
{
    VectorShape star = Dot(slide, random.Next(1280), random.Next(720), 0.8 + (random.NextDouble() * 1.7), Fill.Solid(ColorSpec.FromHex("CFE8FF")));
    if (i % 4 == 0)
    {
        // It twinkles.
        AnimationEffect dim = Animate(slide, star, AnimationPreset.Transparency, i / 45.0, 0.9, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(90) });
        (dim.Timing.AutoReverse, dim.Timing.Repeat) = (true, EffectRepeat.UntilEndOfSlide);
    }
}

// Points on a ball, each a little out of its place.
const int Rows = 9;
const int Columns = 14;
const double Radius = 235;
var points = new (double X, double Y, double Z)[Rows + 1, Columns + 1];
for (int row = 0; row <= Rows; row++)
{
    for (int column = 0; column <= Columns; column++)
    {
        bool inside = row > 0 && row < Rows && column > 0 && column < Columns;
        double up = Math.PI * (row + (inside ? random.NextDouble() - 0.5 : 0) * 0.6) / Rows;
        double around = Math.PI * (column + (inside ? random.NextDouble() - 0.5 : 0) * 0.6) / Columns;
        points[row, column] = (-Math.Sin(up) * Math.Cos(around), -Math.Cos(up), Math.Sin(up) * Math.Sin(around));
    }
}

// The far half of the ring is behind the planet, the near half before it. The moon takes the same way, so there are two of it.
Ring("M470 402 A400 92 -14 0 1 1246 208");
VectorShape farMoon = Moon();
for (int row = 0; row < Rows; row++)
{
    for (int column = 0; column < Columns; column++)
    {
        Facet(points[row, column], points[row, column + 1], points[row + 1, column]);
        Facet(points[row, column + 1], points[row + 1, column + 1], points[row + 1, column]);
    }
}

Ring("M470 402 A400 92 -14 0 0 1246 208");
VectorShape nearMoon = Moon();
const double HalfTurn = 3;
for (double start = 0; start < 30; start += 2 * HalfTurn)
{
    Fly(nearMoon, start, 180, 0);
    Fly(farMoon, start + HalfTurn, 0, -180);
}

_ = Text(slide, Box(64, 84, 520, 300), "Small\nplanets\nneed names", 74, "FFFFFF");
_ = Text(slide, Box(68, 620, 480, 50), "Send yours before Friday", 28, "FFB46B");

deck.Save("planet.pptx");

VectorShape Moon() => Dot(slide, 470, 402, 17, Gradient(45, "FFF6DC", "8E6BA8"));

// Shows a moon on one half of the ring, from one angle to another, and hides it again.
void Fly(VectorShape moon, double start, double from, double to)
{
    var path = new MotionPathBuilder().MoveTo(Place(from));
    for (int i = 1; i <= 30; i++)
    {
        path = path.LineTo(Place(from + ((to - from) * i / 30)));
    }

    _ = Animate(slide, moon, AnimationPreset.Fade, start, 0.02);
    EffectTiming flight = Animate(slide, moon, AnimationPreset.MotionUser, start, HalfTurn, EffectClass.MotionRoute, new EffectOptions { Path = path.End().Build() }).Timing;
    flight.Accelerate = flight.Decelerate = Ratio.Zero;
    _ = Animate(slide, moon, AnimationPreset.Fade, start + HalfTurn, 0.02, EffectClass.Exit);
}

// A place on the ring, as a part of the slide away from where the moons stand.
static SlidePoint Place(double degrees)
{
    double turn = degrees * Math.PI / 180;
    double tilt = -14 * Math.PI / 180;
    (double x, double y) = (400 * Math.Cos(turn), 92 * Math.Sin(turn));
    return new SlidePoint((858 + (x * Math.Cos(tilt)) - (y * Math.Sin(tilt)) - 470) / 1280, (305 + (x * Math.Sin(tilt)) + (y * Math.Cos(tilt)) - 402) / 720);
}

void Facet((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c)
{
    // The light comes from the upper left. The middle of a facet says how much of it the facet gets.
    double x = (a.X + b.X + c.X) / 3;
    double y = (a.Y + b.Y + c.Y) / 3;
    double z = (a.Z + b.Z + c.Z) / 3;
    double light = Math.Clamp(((-0.6 * x) - (0.55 * y) + (0.58 * z)) * 1.05, 0, 1) + ((random.NextDouble() - 0.5) * 0.12);
    Fill fill = Fill.Solid(ColorSpec.FromHex(light < 0.5 ? Mix("3B0F3F", "E8505B", light * 2) : Mix("E8505B", "FFD08A", (light - 0.5) * 2)));
    string path = $"M{P(a)} L{P(b)} L{P(c)} Z";
    LineProperties seam = new() { Fill = fill, Width = Length.FromPoints(0.5) };
    _ = Draw(slide, path, fill, seam);
}

static string P((double X, double Y, double Z) point) => $"{858 + (Radius * point.X):0.#} {330 + (Radius * point.Y):0.#}";

void Ring(string path)
{
    _ = Draw(slide, path, Fill.None, LineProperties.Solid(ColorSpec.FromHex("FFE3B8").WithAlpha(Ratio.FromPercent(90)), Pixels(16)));
    _ = Draw(slide, path, Fill.None, LineProperties.Solid(ColorSpec.FromHex("D9774F"), Pixels(4)));
}

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

static VectorShape Dot(Slide slide, double x, double y, double radius, Fill fill)
{
    VectorShape dot = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
    dot.Format.Fill = fill;
    dot.Format.Line = new LineProperties { Fill = Fill.None };
    return dot;
}

// A shape from the path data of SVG, over the whole slide.
static VectorShape Draw(Slide slide, string path, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

// The color between two others.
static string Mix(string from, string to, double part) => string.Concat(Enumerable.Range(0, 3).Select(i =>
{
    int a = Convert.ToInt32(from.Substring(2 * i, 2), 16);
    int b = Convert.ToInt32(to.Substring(2 * i, 2), 16);
    return ((int)(a + ((b - a) * Math.Clamp(part, 0, 1)))).ToString("X2");
}));

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color, string font = "Archivo")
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
            run.Properties.Latin = new TextFont(font);
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
