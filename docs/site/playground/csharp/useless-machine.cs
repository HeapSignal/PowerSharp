using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// What the machine says when you ask again.
const string Sign = "Stop it.";

using var deck = Presentation.Create();
Slide slide = Blank(deck, "F3E7D3");
_ = Shape(slide, PresetShape.Rectangle, Box(0, 620, 1280, 100), Solid("E2CDA9"));
_ = Text(slide, Box(0, 48, 1280, 70), "Please do not switch it on", 48, "3D2B1F", alignment: ParagraphAlignment.Center);

// A shape turns around the middle of its frame. So the frame of the arm is twice as long as the arm, and the middle is the shoulder.
VectorShape sign = Rounded(slide, Box(400, 400, 210, 90), 10, Solid("FFFFFF"), Line("3D2B1F", 5));
sign.TextBody!.SetText(Sign);
Run words = sign.TextBody.Paragraphs[0].Runs.First();
(words.Properties.Size, words.Properties.Bold, words.Properties.Fill, words.Properties.Latin) = (Pixels(34), true, Solid("D62839"), new TextFont("Archivo"));
VectorShape arm = Draw(slide, Box(370, 210, 540, 540), "M270 270 L52 328", Fill.None, Line("F7F3EA", 34));
VectorShape hand = Draw(slide, Box(370, 210, 540, 540), "M52 300 Q10 300 12 336 Q14 366 52 362 Q78 358 80 330 Q78 304 52 300 Z", Solid("FFFFFF"), Line("3D2B1F", 5));
VectorShape lid = Draw(slide, Box(40, 366, 720, 28), "M360 0 L720 0 L720 28 L360 28 Z", Solid("A84318"));
VectorShape lever = Draw(slide, Box(740, 280, 200, 200), "M100 100 L138 18", Fill.None, Line("3D2B1F", 16));
VectorShape knob = Draw(slide, Box(740, 280, 200, 200), "M138 -8 C174 -8 174 44 138 44 C102 44 102 -8 138 -8 Z", Solid("D62839"));
VectorShape box = Rounded(slide, Box(340, 380, 600, 270), 24, Gradient(90, "E8743A", "C95522"));
_ = Text(slide, Box(340, 540, 600, 60), "ON  /  OFF", 34, "FFE2CC", "JetBrains Mono", ParagraphAlignment.Center);
VectorShape dark = Shape(slide, PresetShape.Ellipse, Box(812, 430, 56, 56), Solid("6B2A0D"));
VectorShape lamp = Shape(slide, PresetShape.Ellipse, Box(812, 430, 56, 56), Solid("5BD16A"));
lamp.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("5BD16A").WithAlpha(Ratio.FromPercent(60)), Pixels(26)));

// It shows once by itself what it does. Then every click on the machine starts it, and each time it is in a worse mood.
SlideTiming timing = slide.GetOrCreateTiming();
Run(timing.MainSequence, EffectTrigger.WithPrevious, 1.5, wait: 0.5, speed: 1);
foreach (VectorShape button in (VectorShape[])[box, knob])
{
    InteractiveSequence clicks = timing.AddInteractiveSequence(button);
    Run(clicks, EffectTrigger.OnClick, 0, wait: 0.5, speed: 1);
    Run(clicks, EffectTrigger.OnClick, 0, wait: 1.4, speed: 2.2);
    double end = Run(clicks, EffectTrigger.OnClick, 0, wait: 0.1, speed: 3);
    Add(clicks, sign, AnimationPreset.MotionUser, EffectClass.MotionRoute, end, 0.5, path: (0, -124));
    Add(clicks, sign, AnimationPreset.MotionUser, EffectClass.MotionRoute, end + 2.4, 0.4, path: (0, 0), from: (0, -124));
}

deck.Save("useless-machine.pptx");

double Run(AnimationSequence sequence, EffectTrigger trigger, double start, double wait, double speed)
{
    foreach (VectorShape part in (VectorShape[])[lever, knob])
    {
        Add(sequence, part, AnimationPreset.Spin, EffectClass.Emphasis, start, 0.15, -50, trigger: trigger);
        trigger = EffectTrigger.WithPrevious;
    }

    Add(sequence, lamp, AnimationPreset.Appear, EffectClass.Entrance, start + 0.1, 0.01);
    double open = start + 0.15 + wait;
    double swing = 0.5 / speed;
    Add(sequence, lid, AnimationPreset.Spin, EffectClass.Emphasis, open, 0.2, -105);
    double hit = open + 0.15 + swing;
    foreach (VectorShape part in (VectorShape[])[arm, hand])
    {
        Add(sequence, part, AnimationPreset.Spin, EffectClass.Emphasis, open + 0.15, swing, 147);
        Add(sequence, part, AnimationPreset.Spin, EffectClass.Emphasis, hit + 0.12, swing, -147);
    }

    foreach (VectorShape part in (VectorShape[])[lever, knob])
    {
        Add(sequence, part, AnimationPreset.Spin, EffectClass.Emphasis, hit, 0.1, 50);
    }

    Add(sequence, lamp, AnimationPreset.Appear, EffectClass.Exit, hit + 0.05, 0.01);
    double close = hit + 0.12 + swing;
    Add(sequence, lid, AnimationPreset.Spin, EffectClass.Emphasis, close, 0.12, 105);
    return close + 0.2;
}

static void Add(AnimationSequence sequence, Shape shape, AnimationPreset type, EffectClass kind, double start, double seconds, double degrees = 0, (double X, double Y)? path = null, (double X, double Y) from = default, EffectTrigger? trigger = null)
{
    var options = new EffectOptions { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) };
    if (path is { } to)
    {
        options = options with { Path = new MotionPathBuilder().MoveTo(new SlidePoint(from.X / 1280, from.Y / 720)).LineTo(new SlidePoint(to.X / 1280, to.Y / 720)).End().Build() };
    }
    else if (degrees != 0)
    {
        options = options with { Angle = Angle.FromDegrees(degrees) };
    }

    _ = sequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), trigger ?? EffectTrigger.WithPrevious, options);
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
