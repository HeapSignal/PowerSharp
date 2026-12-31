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
slide.Background.SetFill(Gradient(90, "0B0221", "3A0B5E", "B0186F", "FF6B5E"));
var random = new Random(4);
for (int i = 0; i < 70; i++)
{
    _ = Dot(slide, random.Next(1280), random.Next(300), 0.8 + (random.NextDouble() * 1.6), Fill.Solid(ColorSpec.FromHex("FFFFFF")));
}

// The sun is cut into bands, thinner and thinner. They rise together.
const double Radius = 190;
for (double y = -Radius, band = 74; y < Radius - 40; y += band + 9, band = Math.Max(9, band * 0.72))
{
    double end = Math.Min(y + band, Radius);
    var edge = Enumerable.Range(0, 13).Select(i => y + ((end - y) * i / 12)).ToList();
    IEnumerable<string> right = edge.Select(v => $"{640 + Math.Sqrt((Radius * Radius) - (v * v)):0.#} {300 + v:0.#}");
    IEnumerable<string> left = edge.AsEnumerable().Reverse().Select(v => $"{640 - Math.Sqrt((Radius * Radius) - (v * v)):0.#} {300 + v:0.#}");
    VectorShape part = Draw(slide, "M" + string.Join(" L", right.Concat(left)) + " Z", Fill.Solid(ColorSpec.FromHex(Mix("FFE45E", "FF2A7F", (y + Radius) / 330))));
    EffectTiming rise = Move(slide, part, 0, 3.4, (0, 420), (0, 0)).Timing;
    (rise.Accelerate, rise.Decelerate) = (Ratio.Zero, Ratio.One);
}

_ = Draw(slide, "M0 440 L70 392 L130 420 L240 330 L330 404 L390 380 L470 440 Z", Gradient(90, "4B1678", "14052E"));
_ = Draw(slide, "M810 440 L900 376 L960 410 L1070 318 L1160 398 L1220 366 L1280 410 L1280 440 Z", Gradient(90, "4B1678", "14052E"));

// The ground, and lines that run to one point.
_ = Draw(slide, "M0 440 L1280 440 L1280 720 L0 720 Z", Gradient(90, "1D0638", "05010F"));
var grid = new System.Text.StringBuilder();
for (int i = -16; i <= 16; i++)
{
    grid.Append($"M{640 + (i * 22)} 440 L{640 + (i * 150)} 720 ");
}

_ = Neon(grid.ToString());

// The drive: each line across moves to the place of the next one, again and again.
const double Seconds = 0.35;
for (int i = 0; i < 11; i++)
{
    VectorShape line = Neon($"M0 {Down(i):0.#} L1280 {Down(i):0.#}");
    EffectTiming ride = Move(slide, line, 0, Seconds, (0, 0), (0, Down(i + 1) - Down(i))).Timing;
    (ride.Accelerate, ride.Decelerate, ride.Repeat) = (Ratio.Zero, Ratio.Zero, EffectRepeat.UntilEndOfSlide);
}

VectorShape title = Text(slide, Box(0, 176, 1280, 170), "MIDNIGHT", 176, "FFFFFF");
title.TextBody!.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Center;
foreach (Run run in title.TextBody.Paragraphs[0].Runs)
{
    run.Properties.Italic = true;
    run.Properties.Fill = Gradient(90, "FFFFFF", "9BF3FF", "6A3FC4", "FF9BE8");
}

_ = Animate(slide, title, AnimationPreset.Wipe, 1.6, 1.2, AnimationVariant.Left);

deck.Save("midnight.pptx");

static double Down(int line) => 440 + (280 * Math.Pow(line / 10.5, 2));

VectorShape Neon(string path)
{
    VectorShape shape = Draw(slide, path, Fill.None, LineProperties.Solid(ColorSpec.FromHex("19E3FF"), Length.FromPoints(1.6)));
    shape.Format.Effects = new EffectList { Glow = new Glow(ColorSpec.FromHex("19E3FF").WithAlpha(Ratio.FromPercent(35)), Length.FromPoints(6)) };
    return shape;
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
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, AnimationVariant from = AnimationVariant.None, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, from, kind), EffectTrigger.WithPrevious,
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
