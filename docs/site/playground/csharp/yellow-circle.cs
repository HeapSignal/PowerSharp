using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// The one thing that stays the same. Make it red, and think of another day.
const string Yellow = "FFC928";

using var deck = Presentation.Create();

Slide sunrise = Scene("06:12", "6C7BD1", "FF9A76", "FFD9A0");
Circle(sunrise, 60);
foreach ((double x, double y) in ((double, double)[])[(250, 470), (840, 250)])
{
    VectorShape cloud = Draw(sunrise, Box(x, y, 260, 100), "M40 90 Q0 90 10 60 Q20 36 60 44 Q80 0 130 10 Q170 14 180 44 Q240 40 244 70 Q240 90 210 90 Z", Solid("FFFFFF", 0.85));
    Forever(Move(sunrise, cloud, 0, 2.6, (70, 0)));
}

Slide egg = Scene("07:05", "8ECAE6", "8ECAE6");
_ = Rounded(egg, Box(900, 292, 420, 76), 38, Solid("14181C"));
_ = Shape(egg, PresetShape.Ellipse, Box(340, 30, 600, 600), Solid("23272B"));
_ = Draw(egg, Box(420, 110, 440, 440), "M220 20 C330 0 420 90 400 190 C440 280 350 420 250 400 C160 450 20 380 40 270 C-10 150 90 10 220 20 Z", Solid("FFFDF5"));
Circle(egg, 0);
for (int i = 0; i < 9; i++)
{
    double angle = i * 0.7;
    VectorShape bubble = Shape(egg, PresetShape.Ellipse, Box(630 + (262 * Math.Cos(angle)), 320 + (262 * Math.Sin(angle)), 20, 20), Solid("F6E7B4", 0.7));
    Forever(Animate(egg, bubble, AnimationPreset.GrowShrink, i * 0.1, 0.3, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(30) }));
}

Slide light = Scene("08:20", "BFD7EA", "E9F1F7");
_ = Shape(light, PresetShape.Rectangle, Box(615, 600, 50, 120), Solid("3A4248"));
_ = Rounded(light, Box(480, -120, 320, 900), 90, Solid("1E2428"));
_ = Shape(light, PresetShape.Ellipse, Box(520, -90, 240, 240), Solid("4A1719"));
_ = Shape(light, PresetShape.Ellipse, Box(520, 510, 240, 240), Solid("12382A"));
Circle(light, 45);
_ = Text(light, Box(900, 280, 300, 90), "Late.", 64, "1E2428");

Slide lemon = Scene("12:30", "F7B2BD", "FBD3D9");
_ = Shape(lemon, PresetShape.Ellipse, Box(490, 180, 300, 300), Solid("F4A900"));
_ = Shape(lemon, PresetShape.Ellipse, Box(502, 192, 276, 276), Solid("FFF8D6"));
Circle(lemon, 0);
VectorShape lines = Draw(lemon, Box(520, 210, 240, 240), string.Concat(Enumerable.Range(0, 8).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M120 120 L{120 + (118 * Math.Cos(i * Math.PI / 4)):0} {120 + (118 * Math.Sin(i * Math.PI / 4)):0} "))), Fill.None, Line("FFF8D6", 9));
Forever(Animate(lemon, lines, AnimationPreset.Spin, 0, 2, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(90) }));
_ = Animate(lemon, Text(lemon, Box(880, 280, 340, 90), "Lunch.", 64, "9C3848"), AnimationPreset.Fade, 0.8, 0.4);

Slide ball = Scene("17:45", "7CCB69", "4F9E46");
Circle(ball, 0);
_ = Draw(ball, Box(520, 210, 240, 240), "M40 32 Q110 120 40 208 M200 32 Q130 120 200 208", Fill.None, Line("FFFFFF", 9));
VectorShape[] dog =
[
    Draw(ball, Box(440, 720, 400, 220), "M40 40 Q0 120 30 200 L370 200 Q400 120 360 40 Q330 0 300 40 Q200 0 100 40 Q70 0 40 40 Z", Solid("8D5A3B")),
    Shape(ball, PresetShape.Ellipse, Box(530, 790, 42, 42), Solid("14110F")), Shape(ball, PresetShape.Ellipse, Box(708, 790, 42, 42), Solid("14110F")),
    Shape(ball, PresetShape.Ellipse, Box(600, 840, 80, 54), Solid("14110F")),
];
foreach (VectorShape part in dog)
{
    _ = Move(ball, part, 0.9, 0.5, (0, -190));
}

Slide moon = Scene("22:50", "101B3B", "1E2C5E");
Circle(moon, 70);
foreach ((double x, double y, double size) in ((double, double, double)[])[(570, 270, 50), (660, 340, 64), (650, 245, 28)])
{
    _ = Shape(moon, PresetShape.Ellipse, Box(x, y, size, size), Solid("D9A400", 0.5));
}

_ = Draw(moon, Box(0, 500, 1280, 220), "M0 90 L160 0 L320 90 L320 60 L520 60 L520 110 L760 110 L900 20 L1040 110 L1280 110 L1280 220 L0 220 Z", Solid("070D20"));
_ = Draw(moon, Box(560, 516, 110, 96), "M20 94 Q14 50 34 40 L30 10 L46 24 L62 24 L78 10 L74 42 Q96 60 92 94 Z", Solid("070D20"));
Forever(Animate(moon, Draw(moon, Box(584, 540, 140, 140), "M70 70 Q110 76 112 40", Fill.None, Line("070D20", 9)), AnimationPreset.Spin, 0, 1, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(-24) }));

Slide again = Scene("06:12", "6C7BD1", "FF9A76", "FFD9A0");
Circle(again, 60);
_ = Animate(again, Text(again, Box(0, 520, 1280, 90), "Again.", 64, "FFFFFF", alignment: ParagraphAlignment.Center), AnimationPreset.Fade, 0.6, 0.5);

deck.Save("yellow-circle.pptx");

Slide Scene(string time, params string[] sky)
{
    Slide slide = Blank(deck, sky[0]);
    slide.Background.SetFill(Gradient(90, sky));
    Next(slide, TransitionKind.Fade, 0.9, 2.6);
    _ = Text(slide, Box(48, 636, 200, 48), time, 30, sky[0] is "101B3B" ? "FFFFFF" : "14110F", "JetBrains Mono");
    return slide;
}

// Always in the same place, so the world changes and the circle does not.
static void Circle(Slide slide, double glow)
{
    VectorShape circle = Shape(slide, PresetShape.Ellipse, Box(520, 210, 240, 240), Solid(Yellow));
    if (glow > 0)
    {
        circle.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex(Yellow).WithAlpha(Ratio.FromPercent(45)), Pixels(glow)));
    }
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

static VectorShape Rounded(Slide slide, Rect2D place, double radius, Fill fill, LineProperties? line = null)
{
    VectorShape shape = Shape(slide, PresetShape.RoundRectangle, place, fill, line);
    double side = Math.Min(place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(100_000 * radius / side));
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
