using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rehearsal;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// How fast you talk. Try 90 when you are calm, and 190 when you are nervous.
const int WordsPerMinute = 130;

// The talk: a slide whose speaker notes say one thing, many times.
const string Sentence = "Let me say that again, because it is important. ";
using var talk = Presentation.Create();
Slide speech = talk.Slides.Add(talk.Layouts[0]);
speech.EnsureNotes().Text = string.Concat(Enumerable.Repeat(Sentence, 87));

// The estimate counts the words of the notes. A talk with animations or videos takes longer.
SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(speech, new RehearsalOptions { WordsPerMinute = WordsPerMinute });
double minutes = estimate.Total.TotalMinutes;
(string Verdict, string Advice) egg = minutes switch
{
    < 5 => ("Runny.", "Talk longer, or bring a spoon."),
    <= 7 => ("Perfect.", "Stop talking and eat."),
    <= 9 => ("Firm.", "Good for a sandwich."),
    _ => ("Rubber.", "It bounces. Say less."),
};
Console.WriteLine($"{estimate.Total.TotalSeconds:0} seconds. {egg.Verdict} {egg.Advice}");

using var deck = Presentation.Create();
Slide pot = Blank(deck, "FFD60A");
_ = Text(pot, Box(64, 110, 520, 480), "Boil it\nwhile\nyou talk.", 112, "003566");
_ = Shape(pot, PresetShape.Rectangle, Box(600, 664, 620, 14), Solid("001D3D"));
for (int i = 0; i < 6; i++)
{
    VectorShape flame = Draw(pot, Box(690 + (i * 74), 616, 60, 96), "M30 0 Q56 26 50 44 L10 44 Q4 26 30 0 Z", Solid(i % 2 == 0 ? "FB5607" : "FF9E00"));
    Forever(Animate(pot, flame, AnimationPreset.GrowShrink, i * 0.07, 0.2, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(130) }));
}

_ = Rounded(pot, Box(556, 430, 120, 44), 22, Solid("001D3D"));
_ = Rounded(pot, Box(1144, 430, 120, 44), 22, Solid("001D3D"));
_ = Shape(pot, PresetShape.Ellipse, Box(620, 340, 580, 116), Solid("001D3D"));
_ = Shape(pot, PresetShape.Ellipse, Box(642, 354, 536, 96), Solid("48CAE4"));
var random = new Random(6);
for (int i = 0; i < 12; i++)
{
    double angle = i * 2.4;
    double size = random.Next(18, 44);
    VectorShape bubble = Shape(pot, PresetShape.Ellipse, Box(910 + (Math.Cos(angle) * 210) - (size / 2), 398 + (Math.Sin(angle) * 26) - (size / 2), size, size), Solid("CAF0F8"));
    Forever(Animate(pot, bubble, AnimationPreset.Zoom, random.NextDouble() * 0.6, 0.5 + (random.NextDouble() * 0.4)), back: false);
}

VectorShape raw = Draw(pot, Box(820, 60, 180, 230), EggPath(180, 230), Gradient(60, "FFFFFF", "F3DCC2"));
_ = Draw(pot, Box(620, 398, 580, 232), "M0 0 A290 58 0 0 0 580 0 L580 160 Q580 232 500 232 L80 232 Q0 232 0 160 Z", Gradient(0, "003566", "0A5A9C", "003566"));
_ = Move(pot, raw, 1.2, 0.45, (0, 340));
foreach (double side in (double[])[-190, -110, -40, 50, 120, 200])
{
    VectorShape drop = Shape(pot, PresetShape.Teardrop, Box(900 + (side / 3), 386, 26, 26), Solid("48CAE4"));
    _ = Animate(pot, drop, AnimationPreset.Appear, 1.55, 0.01);
    _ = Move(pot, drop, 1.55, 0.5, (side * 0.6, -170 + Math.Abs(side / 2)), (side * 1.2, 60));
    _ = Animate(pot, drop, AnimationPreset.Fade, 1.95, 0.1, EffectClass.Exit);
}

Next(pot, TransitionKind.Fade, 0.5, 3.2);

// The clock has twelve minutes, and its hand goes to the estimate.
Slide clock = Blank(deck, "FFD60A");
_ = Shape(clock, PresetShape.Ellipse, Box(84, 60, 600, 600), Solid("003566"));
_ = Shape(clock, PresetShape.Ellipse, Box(108, 84, 552, 552), Solid("FFFFFF"));
Zone(0, 5, "90E0EF");
Zone(5, 7, "70E000");
Zone(7, 9, "FFB703");
Zone(9, 12, "ADB5BD");
for (int i = 1; i <= 12; i++)
{
    double angle = i * Math.PI / 6;
    _ = Text(clock, Box(384 + (166 * Math.Sin(angle)) - 40, 360 - (166 * Math.Cos(angle)) - 28, 80, 56), $"{i}", 34, "003566", alignment: ParagraphAlignment.Center);
}

VectorShape hand = Draw(clock, Box(134, 110, 500, 500), "M250 34 L268 250 Q268 270 250 270 Q232 270 232 250 Z", Solid("D00000"));
_ = Animate(clock, hand, AnimationPreset.Spin, 0.5, 1.8, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(Math.Min(minutes, 12) * 30) });
_ = Shape(clock, PresetShape.Ellipse, Box(362, 338, 44, 44), Solid("003566"));
_ = Text(clock, Box(744, 150, 500, 60), $"{Sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length * 87} words", 56, "003566");
_ = Text(clock, Box(744, 222, 500, 70), $"{WordsPerMinute} a minute", 56, "003566");
_ = Animate(clock, Text(clock, Box(736, 300, 520, 220), $"{estimate.Total:m\\:ss}", 190, "D00000"), AnimationPreset.Zoom, 2.2, 0.35);
Next(clock, TransitionKind.Push, 0.6, 4.2, new SideDirectionOptions(SideDirection.Left));

Slide plate = Blank(deck, "FFD60A");
bool hard = minutes > 9;
_ = Shape(plate, PresetShape.Ellipse, Box(60, 520, 620, 130), Solid("003566"));
_ = Shape(plate, PresetShape.Ellipse, Box(120, 530, 500, 90), Solid("0A5A9C"));
List<VectorShape> cut =
[
    Draw(plate, Box(180, 90, 380, 480), EggPath(380, 480), Solid("F3DCC2")),
    Draw(plate, Box(194, 106, 352, 450), EggPath(352, 450), Solid("FFFFFF")),
];
if (minutes < 5)
{
    VectorShape run = Draw(plate, Box(270, 270, 200, 330), "M100 0 C170 0 200 60 190 110 C186 160 170 170 172 230 C172 262 140 262 140 230 C140 200 126 190 118 210 C112 240 118 290 96 300 C74 300 76 250 74 210 C70 180 20 180 10 110 C0 50 40 0 100 0 Z", Solid("FF9E00"));
    _ = plate.GetOrCreateTiming().MainSequence.AddEffect(run, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Top, EffectClass.Entrance), EffectTrigger.WithPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(1.1), Duration = TimeSpan.FromSeconds(1.6) });
    cut.Add(run);
}
else
{
    cut.Add(Shape(plate, PresetShape.Ellipse, Box(264, 270, 212, 212), Solid(hard ? "9AA57C" : "FFB703")));
    cut.Add(Shape(plate, PresetShape.Ellipse, Box(278, 284, 184, 184), Solid(hard ? "F9E79F" : minutes > 7 ? "FFD166" : "FB8500")));
}

if (hard)
{
    cut.ForEach(part => Forever(Move(plate, part, 1.6, 0.35, (0, -70))));
}

// The shell opens.
VectorShape top = Draw(plate, Box(180, 90, 380, 260), "M190 0 C300 0 372 160 379 260 L320 226 L264 258 L200 222 L140 256 L70 224 L1 260 C8 160 80 0 190 0 Z", Gradient(60, "FFFFFF", "F3DCC2"));
VectorShape bottom = Draw(plate, Box(180, 310, 380, 260), "M1 38 L70 4 L140 36 L200 2 L264 38 L320 6 L379 40 C390 180 300 260 190 260 C80 260 -10 180 1 38 Z", Gradient(60, "FFFFFF", "F3DCC2"));
_ = Move(plate, top, 0.7, 0.7, (-60, -500));
_ = Move(plate, bottom, 0.7, 0.7, (60, 500));
_ = Animate(plate, Text(plate, Box(700, 210, 560, 160), egg.Verdict, 128, "003566"), AnimationPreset.Zoom, 1.5, 0.35);
_ = Animate(plate, Text(plate, Box(706, 370, 540, 120), egg.Advice, 46, "003566"), AnimationPreset.Fade, 2, 0.4);
Next(plate, TransitionKind.Push, 0.6, 5.4, new SideDirectionOptions(SideDirection.Left));

deck.Save("six-minute-egg.pptx");

void Zone(double from, double to, string color)
{
    static string At(double minute, double radius) => $"{270 + (radius * Math.Sin(minute * Math.PI / 6)):0.0} {270 - (radius * Math.Cos(minute * Math.PI / 6)):0.0}";
    _ = Draw(clock, Box(114, 90, 540, 540), $"M{At(from, 262)} A262 262 0 0 1 {At(to, 262)} L{At(to, 206)} A206 206 0 0 0 {At(from, 206)} Z", Solid(color));
}

static string EggPath(double width, double height) =>
    $"M{width / 2} 0 C{width * 0.8} 0 {width} {height * 0.4} {width} {height * 0.62} C{width} {height * 0.86} {width * 0.78} {height} {width / 2} {height} C{width * 0.22} {height} 0 {height * 0.86} 0 {height * 0.62} C0 {height * 0.4} {width * 0.2} 0 {width / 2} 0 Z";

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
