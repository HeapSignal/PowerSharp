using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Your name makes a monster, and always the same one.
string name = "Ada";

uint seed = name.Aggregate(2166136261u, (hash, letter) => (hash ^ char.ToUpperInvariant(letter)) * 16777619u);
var random = new Random((int)(seed & int.MaxValue));
(string Skin, string Dark, string Sky)[] looks = [("FF6B6B", "B23A48", "FFE8D6"), ("2EC4B6", "14766D", "FFF1C9"), ("9B5DE5", "5A2E96", "E2F7D5"), ("F9A03F", "B5651D", "CDE7F5"), ("5BA8FF", "2A5C9A", "FFE3EC"), ("7BC950", "3F7D20", "FDE2FF")];
(string skin, string dark, string sky) = looks[random.Next(looks.Length)];
string[] meals = ["Tuesdays", "odd socks", "the last cookie", "meeting invitations", "umbrellas", "loud opinions", "chargers", "commas"];

using var deck = Presentation.Create();
Slide slide = Blank(deck, sky);
_ = Shape(slide, PresetShape.Ellipse, Box(420, 590, 440, 56), Solid(dark, 0.25));

// The body is a closed curve through points around a middle, each at a distance of its own.
int corners = random.Next(7, 13);
(double X, double Y)[] body = [.. Enumerable.Range(0, corners).Select(i =>
{
    double turn = 2 * Math.PI * i / corners;
    double radius = 175 + random.Next(75);
    return (300 + (radius * Math.Cos(turn)), 290 + (radius * 0.95 * Math.Sin(turn)));
})];
string outline = "M" + Middle(corners - 1) + string.Concat(Enumerable.Range(0, corners).Select(i => $" Q{body[i].X:0.#} {body[i].Y:0.#} {Middle(i)}")) + " Z";

var parts = new List<Shape>();
int horns = random.Next(4);
for (int i = 0; i < horns; i++)
{
    double x = 640 + ((i - ((horns - 1) / 2.0)) * 120);
    parts.Add(Draw(slide, Box(x - 34, 92, 68, 120), "M0 120 Q10 40 34 0 Q58 40 68 120 Z", Solid(dark)));
}

for (int i = 0; i < 2; i++)
{
    parts.Add(Shape(slide, PresetShape.RoundRectangle, Box(560 + (i * 110), 520, 44, 98), Solid(dark)));
}

parts.Add(Draw(slide, Box(340, 60, 600, 580), outline, Gradient(80, skin, dark)));
for (int i = 0; i < random.Next(3, 8); i++)
{
    double size = random.Next(14, 40);
    parts.Add(Shape(slide, PresetShape.Ellipse, Box(520 + random.Next(220), 430 + random.Next(60), size, size), Solid(dark, 0.45)));
}

parts.Add(Draw(slide, Box(540, 372, 200, 80), "M0 0 Q100 24 200 0 Q170 80 100 80 Q30 80 0 0 Z", Solid("3A0F1C")));
int teeth = random.Next(2, 6);
for (int i = 0; i < teeth; i++)
{
    parts.Add(Shape(slide, PresetShape.FlowChartMerge, Box(568 + (i * 144.0 / teeth), 380, 26, 30), Solid("FFFFFF")));
}

parts.ForEach(part => Animate(slide, part, AnimationPreset.Zoom, 0.2, 0.5));

int eyes = random.Next(1, 6);
for (int i = 0; i < eyes; i++)
{
    double size = eyes < 3 ? 104 : 74;
    double x = 640 + ((i - ((eyes - 1) / 2.0)) * (size + 6));
    double y = 262 + (i % 2 * 26);
    _ = Draw(slide, Box(x - (size / 2), y, size, size / 2), $"M4 4 Q{size / 2:0} {size / 2.5:0} {size - 4:0} 4", Fill.None, Line(dark, 5));
    VectorShape white = Shape(slide, PresetShape.Ellipse, Box(x - (size / 2), y - (size / 2), size, size), Solid("FFFFFF"));
    VectorShape pupil = Shape(slide, PresetShape.Ellipse, Box(x - (size / 5) - (size / 6), y - (size / 5), size * 0.4, size * 0.4), Solid("14110F"));
    _ = Animate(slide, white, AnimationPreset.Zoom, 0.8 + (i * 0.12), 0.25);
    _ = Animate(slide, pupil, AnimationPreset.Zoom, 0.9 + (i * 0.12), 0.25);
    Forever(Move(slide, pupil, 1.6, 1.4, (0, 0), (size / 3, 0), (size / 3, 4)));

    // Closed for a moment. Behind the eye is the line of the lid.
    foreach (VectorShape part in (VectorShape[])[white, pupil])
    {
        _ = Animate(slide, part, AnimationPreset.Appear, 3, 0.01, EffectClass.Exit);
        _ = Animate(slide, part, AnimationPreset.Appear, 3.16, 0.01);
    }
}

_ = Text(slide, Box(56, 44, 500, 100), name, 76, dark);
_ = Text(slide, Box(60, 140, 420, 40), $"Eats {meals[random.Next(meals.Length)]}", 28, dark);

deck.Save("monster.pptx");

string Middle(int i)
{
    ((double x1, double y1), (double x2, double y2)) = (body[i], body[(i + 1) % corners]);
    return $"{(x1 + x2) / 2:0.#} {(y1 + y2) / 2:0.#}";
}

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
