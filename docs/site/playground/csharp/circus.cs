using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Who hops: the color, the place in the pyramid, the side it comes from, and the second. Make somebody late.
(string Color, double X, double Y, int Side, double Start)[] balls =
[
    ("1D3557", 446, 484, -1, 0.3),
    ("7B2CBF", 710, 484, 1, 0.95),
    ("2A9D8F", 578, 484, -1, 1.6),
    ("457B9D", 512, 370, -1, 2.25),
    ("FF5D8F", 644, 370, 1, 2.9),
    ("FFD23F", 578, 256, 1, 4.05),
];

using var deck = Presentation.Create();
Slide slide = Blank(deck, "F4A261");

// The tent: two beams of light, the ring, and stripes that meet high above the slide.
_ = Draw(slide, "M150 0 L330 720 L1130 720 Z M1130 0 L150 720 L950 720 Z", Solid("FFFFFF", 0.17));
_ = Shape(slide, PresetShape.Ellipse, Box(170, 520, 940, 230), Solid("FFD9A8"));
_ = Draw(slide, Stripes(0) + "M0 130 Q170 420 60 720 L0 720 Z M1280 130 Q1110 420 1220 720 L1280 720 Z", Solid("E63946"));
_ = Draw(slide, Stripes(128), Solid("F1FAEE"));
_ = Say(Shape(slide, PresetShape.RoundRectangle, Box(390, 56, 500, 104), Solid("1D3557")), "Ready? Hop!", 40, "F1FAEE");

VectorShape last = null!;
foreach ((string color, double x, double y, int side, double start) in balls)
{
    // A face is a colon and a bracket, turned by the text direction.
    VectorShape ball = Shape(slide, PresetShape.Ellipse, Box(x, y, 124, 124), Solid(color), LineProperties.Solid(ColorSpec.FromHex("F1FAEE"), Length.FromPoints(4)));
    _ = Say(ball, ":)", 40, color == "FFD23F" ? "1D3557" : "FFFFFF");
    (ball.TextBody!.Properties.VerticalType, ball.TextBody.Properties.Anchor) = (VerticalTextKind.Vertical, TextAnchor.Center);
    _ = Animate(slide, ball, AnimationPreset.Fade, start, 0.02);
    _ = Move(slide, ball, start, 1.5, Hops(side * 760, 484 - y));
    last = ball;
}

_ = Animate(slide, last, AnimationPreset.Spin, 5.7, 0.9, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(720) });

// Two clouds of confetti fall again and again. The second one starts when the first is halfway.
VectorShape pink = Draw(slide, Confetti(PinkPieces()), Solid("FF5D8F"));
VectorShape blue = Draw(slide, Confetti(BluePieces()), Solid("2A9D8F"));
foreach ((VectorShape cloud, double start) in ((VectorShape, double)[])[(pink, 5.7), (blue, 7.7)])
{
    _ = Animate(slide, cloud, AnimationPreset.Fade, start, 0.02);
    Move(slide, cloud, start, 4, MotionPathBuilder.Line(At(0, -720), At(0, 720))).Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}

deck.Save("circus.pptx");

// Three hops, from the ground beside the slide to a place that is higher by some pixels.
static MotionRoute Hops(double from, double ground)
{
    double height = ground == 0 ? 190 : 240;
    double[] stops = ground == 0 ? [from, from * 0.66, from * 0.33, 0] : [from, from * 0.7, from * 0.45, 0];
    var path = new MotionPathBuilder().MoveTo(At(from, ground));
    for (int hop = 1; hop <= 3; hop++)
    {
        double landing = hop == 3 ? 0 : ground;
        double step = stops[hop] - stops[hop - 1];
        path = path.CurveTo(At(stops[hop - 1] + (0.2 * step), landing - height), At(stops[hop] - (0.2 * step), landing - height), At(stops[hop], landing));
    }

    return path.End().Build();
}

static string Stripes(int first) => string.Concat(Enumerable.Range(0, 5).Select(i => $"M640 -420 L{first + (i * 256)} 130 A64 44 0 0 0 {first + (i * 256) + 128} 130 Z "));

// Each piece has a place and one of three turns.
static string Confetti((int X, int Y, int Turn)[] pieces)
{
    string[] turns = ["l24 10 l-13 22 l-24 -10 Z ", "l26 -9 l10 21 l-26 9 Z ", "l15 20 l-21 13 l-15 -20 Z "];
    return string.Concat(pieces.Select(piece => $"M{piece.X} {piece.Y} {turns[piece.Turn]}"));
}

static (int X, int Y, int Turn)[] PinkPieces() =>
[
    (295, 592, 0), (542, 130, 1), (940, 493, 2), (797, 224, 0), (1019, 39, 1), (906, 632, 0), (932, 282, 2), (488, 615, 0), (670, 41, 0),
    (72, 675, 2), (38, 400, 2), (463, 442, 2), (79, 550, 0), (916, 517, 2), (497, 363, 0), (468, 480, 1), (64, 436, 2), (224, 200, 2),
    (627, 133, 2), (701, 522, 1), (1059, 204, 1), (601, 611, 1), (1054, 412, 2), (90, 501, 0), (847, 434, 2), (374, 385, 2),
];

static (int X, int Y, int Turn)[] BluePieces() =>
[
    (135, 103, 0), (759, 183, 2), (651, 267, 2), (454, 631, 0), (1210, 172, 1), (825, 531, 1), (1134, 465, 2), (569, 46, 0), (765, 486, 1),
    (798, 443, 2), (356, 583, 0), (503, 246, 0), (381, 342, 0), (299, 532, 2), (756, 536, 2), (1166, 196, 1), (869, 547, 1), (1235, 372, 1),
    (932, 175, 1), (964, 680, 2), (531, 511, 1), (1040, 522, 2), (744, 687, 1), (964, 369, 2), (1161, 477, 1), (474, 342, 2),
];

// Puts words into a shape. The size is in points, as in PowerPoint.
static VectorShape Say(VectorShape shape, string text, double size, string color)
{
    shape.TextBody!.SetText(text);
    foreach (Run run in shape.TextBody.Paragraphs.SelectMany(paragraph => paragraph.Runs))
    {
        (run.Properties.Size, run.Properties.Bold) = (Length.FromPoints(size), true);
        (run.Properties.Fill, run.Properties.Latin) = (Solid(color), new TextFont("Archivo"));
    }

    return shape;
}

// Draws the path data of SVG over the whole slide.
static VectorShape Draw(Slide slide, string path, Fill fill)
{
    VectorShape shape = Shape(slide, PresetShape.Rectangle, Box(0, 0, 1280, 720), fill);
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    return shape;
}

// A point of a path: pixels away from where the shape stands.
static SlidePoint At(double x, double y) => new(x / 1280, y / 720);

static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, MotionRoute path)
{
    AnimationEffect effect = Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions { Path = path });
    (effect.Timing.Accelerate, effect.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
    return effect;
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

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
