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

// Two lines for each day. Change what everybody does.
string[] days =
[
    "Monday: sun\nEverybody is outside.",
    "Tuesday: rain\nEverybody has a boat.",
    "Wednesday: snow\nEverybody is seven again.",
    "Thursday: storm\nEverybody has lost an umbrella.",
];

// The houses: where they are, how wide, and how high the roof is. Add one, and the snow finds its roof.
(double X, double Y, double Width, double Roof)[] white = [(120, 440, 150, 70), (430, 400, 160, 80), (900, 450, 160, 70)];
(double X, double Y, double Width, double Roof)[] orange = [(290, 480, 120, 56), (620, 330, 90, 130), (760, 470, 120, 56), (1080, 410, 130, 90)];

using var deck = Presentation.Create();
const string Ground = "M0 610 Q320 580 640 606 T1280 600 V720 H0 Z";
Rect2D whole = Box(0, 0, 1280, 720);

// One town, and three copies of it.
Slide sun = Blank(deck, "4CC4F5");
_ = Draw(sun, whole, string.Concat(white.Select(Wall)), Solid("FFF3DC"));
_ = Draw(sun, whole, string.Concat(orange.Select(Wall)), Solid("F7A072"));
_ = Draw(sun, whole, string.Concat(white.Concat(orange).Select(Roof)), Solid("A23B52"));
_ = Draw(sun, whole, "M146 480 h34 v44 h-34 Z M210 480 h34 v44 h-34 Z M462 446 h36 v48 h-36 Z M524 446 h36 v48 h-36 Z M934 492 h36 v44 h-36 Z M990 492 h36 v44 h-36 Z "
    + "M334 520 h32 v40 h-32 Z M648 380 h34 v50 h-34 Z M804 510 h32 v40 h-32 Z M1106 456 h30 v46 h-30 Z M1156 456 h30 v46 h-30 Z", Solid("FFD95A"));
_ = Draw(sun, whole, Ground, Solid("4CAF6D"));
Slide rain = deck.Slides.AddCopy(sun), snow = deck.Slides.AddCopy(sun), storm = deck.Slides.AddCopy(sun);

// Monday. The rays are behind the houses and turn, and the sun nods.
sun.Background.SetFill(Gradient(90, "4CC4F5", "CDEFFF"));
VectorShape rays = Shape(sun, PresetShape.Star16, Box(820, -40, 460, 460), Solid("FFE27A"));
rays.Geometry = PresetGeometry.Create(PresetShape.Star16).WithAdjustment("adj", 30_000);
sun.Shapes.Shapes.SendToBack(rays);
VectorShape disc = Face(Shape(sun, PresetShape.Ellipse, Box(950, 90, 200, 200), Solid("FFC300")), "B)", 66, "5A3A00");
Forever(Animate(sun, rays, AnimationPreset.Spin, 0, 20, EffectClass.Emphasis), back: false);
Forever(Move(sun, disc, 0, 0.9, MotionPathBuilder.Line(At(0, 0), At(0, -14))));

// Tuesday.
rain.Background.SetFill(Gradient(90, "3F5E7D", "8FB0C6"));
Fall(rain, string.Concat(Drops().Select(place => $"M{place} v34 ")), Solid("CFE8FF", 0.69), 3, 0.7);
_ = Draw(rain, Box(800, 20, 460, 220), Cloud(460, 220), Solid("DCE6EE"));
VectorShape boat = Draw(rain, Box(560, 520, 130, 110), "M0 60 L130 60 L100 100 L30 100 Z M60 54 L64 4 L104 54 Z", Solid("FFFFFF"));
VectorShape water = Draw(rain, Box(-60, 596, 1400, 220), "M0 20 Q60 0 120 20 " + string.Concat(Enumerable.Range(2, 11).Select(wave => $"T{wave * 120} 20 ")) + "V220 H0 Z", Solid("2F80C2"));
_ = Move(rain, water, 0, 2.5, MotionPathBuilder.Line(At(0, 120), At(-40, 0)));
_ = Move(rain, boat, 0.4, 5, MotionPathBuilder.Line(At(-700, 40), At(300, 0)), steady: true);
Animate(rain, boat, AnimationPreset.Teeter, 0.4, 1, EffectClass.Emphasis).Timing.Repeat = EffectRepeat.Count(5);

// Wednesday. The snow stays on the roofs, and a snowman grows.
snow.Background.SetFill(Gradient(90, "6F86C9", "E6ECFA"));
VectorShape caps = Draw(snow, whole, string.Concat(white.Concat(orange).Select(Cap)) + Ground, Solid("FFFFFF"));
VectorShape body = Shape(snow, PresetShape.Ellipse, Box(595, 510, 140, 140), Solid("FFFFFF"));
VectorShape hat = Draw(snow, Box(615, 386, 100, 74), "M22 0 h56 v58 h22 v12 h-100 v-12 h22 Z", Solid("22223B"));
VectorShape head = Face(Shape(snow, PresetShape.Ellipse, Box(618, 436, 94, 94), Solid("FFFFFF")), ":)", 30, "E4572E");
Fall(snow, string.Concat(Flakes().Select(place => $"M{place} h0.1 ")), Solid("FFFFFF"), 8, 5);
_ = Animate(snow, caps, AnimationPreset.Fade, 0.3, 2.2);
_ = Animate(snow, body, AnimationPreset.Zoom, 2.3, 0.5);
_ = Animate(snow, head, AnimationPreset.Zoom, 2.7, 0.5);
_ = Animate(snow, hat, AnimationPreset.Bounce, 3.1, 0.9);

// Thursday. A dark sheet lies over the town, and a pale one flashes with the lightning.
storm.Background.SetFill(Gradient(90, "17153B", "4B3F8F"));
_ = Shape(storm, PresetShape.Rectangle, whole, Solid("17153B", 0.55));
_ = Draw(storm, Box(740, -30, 560, 270), Cloud(560, 270), Solid("0E0C28"));
VectorShape bolt = Draw(storm, Box(960, 150, 130, 230), "M70 0 L10 120 L56 120 L30 230 L124 86 L72 86 L104 0 Z", Solid("FFE45E"));
VectorShape flash = Shape(storm, PresetShape.Rectangle, whole, Solid("FFFFFF", 0.4));
VectorShape umbrella = Draw(storm, Box(700, 300, 150, 150), "M0 70 A75 75 0 0 1 150 70 Q125 52 100 70 Q75 52 50 70 Q25 52 0 70 Z M71 60 h8 v84 h-8 Z", Solid("FF4D6D"));
foreach (double second in (double[])[0.5, 0.9, 2.6])
{
    _ = Animate(storm, bolt, AnimationPreset.FlashOnce, second, 0.16);
    _ = Animate(storm, flash, AnimationPreset.FlashOnce, second, 0.16);
}

_ = Animate(storm, umbrella, AnimationPreset.Fade, 0.3, 0.02);
_ = Move(storm, umbrella, 0.3, 3.8, new MotionPathBuilder().MoveTo(At(-820, 260))
    .CurveTo(At(-500, -300), At(-200, 300), At(0, 0)).CurveTo(At(160, -240), At(400, -200), At(660, -420)).Build(), steady: true);
_ = Animate(storm, umbrella, AnimationPreset.Spin, 0.3, 3.8, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(900) });

foreach ((Slide slide, string text) in deck.Slides.Zip(days))
{
    VectorShape title = Say(slide.Shapes.Shapes.AddTextBox(Box(64, 44, 760, 240)), text, 28, "FFFFFF");
    foreach (Run run in title.TextBody!.Paragraphs[0].Runs)
    {
        (run.Properties.Size, run.Properties.Bold) = (Length.FromPoints(64), true);
    }

    Next(slide, TransitionKind.Push, 0.9, 5, new SideDirectionOptions(SideDirection.Left));
}

deck.Save("weather.pptx");

static string Wall((double X, double Y, double Width, double Roof) house) =>
    $"M{house.X} {house.Y} h{house.Width} v{620 - house.Y} h{-house.Width} Z ";

static string Roof((double X, double Y, double Width, double Roof) house) =>
    $"M{house.X - 14} {house.Y + 2} L{house.X + (house.Width / 2)} {house.Y - house.Roof} L{house.X + house.Width + 14} {house.Y + 2} Z ";

// Snow on a roof: a little higher than the roof, and open below.
static string Cap((double X, double Y, double Width, double Roof) house)
{
    double middle = house.X + (house.Width / 2), top = house.Y - house.Roof;
    return $"M{house.X - 14} {house.Y + 2} L{middle} {top - 6} L{house.X + house.Width + 14} {house.Y + 2} "
        + $"L{middle + (house.Width * 0.22)} {top + (house.Roof * 0.5)} L{middle} {top + (house.Roof * 0.58)} L{middle - (house.Width * 0.22)} {top + (house.Roof * 0.5)} Z ";
}

// The same drops twice, one sheet above the other, so the rain has no end.
static void Fall(Slide slide, string path, Fill color, double points, double seconds)
{
    foreach (double from in (double[])[-720, 0])
    {
        VectorShape sheet = Draw(slide, Box(0, 0, 1280, 720), path, Fill.None, new LineProperties { Fill = color, Width = Length.FromPoints(points), Cap = LineCap.Round });
        Forever(Move(slide, sheet, 0, seconds, MotionPathBuilder.Line(At(0, from), At(0, from + 720)), steady: true), back: false);
    }
}

// A face is two letters, turned by the text direction.
static VectorShape Face(VectorShape shape, string letters, double size, string color)
{
    _ = Say(shape, letters, size, color, bold: true);
    (shape.TextBody!.Properties.VerticalType, shape.TextBody.Properties.Anchor) = (VerticalTextKind.Vertical, TextAnchor.Center);
    return shape;
}

// Puts words into a shape. The size is in points, as in PowerPoint.
static VectorShape Say(VectorShape shape, string text, double size, string color, bool bold = false)
{
    shape.TextBody!.SetText(text);
    foreach (Run run in shape.TextBody.Paragraphs.SelectMany(paragraph => paragraph.Runs))
    {
        (run.Properties.Size, run.Properties.Bold) = (Length.FromPoints(size), bold);
        (run.Properties.Fill, run.Properties.Latin) = (Solid(color), new TextFont("Archivo"));
    }

    return shape;
}

// A point of a path: pixels away from where the shape stands.
static SlidePoint At(double x, double y) => new(x / 1280, y / 720);

// A steady move has the same speed from its start to its end.
static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, MotionRoute path, bool steady = false)
{
    AnimationEffect effect = Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions { Path = path });
    if (steady)
    {
        (effect.Timing.Accelerate, effect.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
    }

    return effect;
}

static string Cloud(double width, double height)
{
    (double x, double y) = (width / 340, height / 160);
    return $"M{60 * x} {150 * y} Q0 {150 * y} {10 * x} {100 * y} Q{20 * x} {60 * y} {74 * x} {70 * y} Q{90 * x} 0 {170 * x} {10 * y} "
        + $"Q{236 * x} {16 * y} {246 * x} {66 * y} Q{320 * x} {50 * y} {330 * x} {104 * y} Q{330 * x} {150 * y} {280 * x} {150 * y} Z";
}

// Where the drops and the flakes are. A Random with a seed would do too.
static string[] Drops() => (
    "285 587, 139 266, 251 512, 930 488, 787 219, 202 504, 68 404, 896 627, 14 461, 555 239, 1220 109, 660 36, 55 31, 1118 14, 790 226, 874 34, 1090 232, 906 512, 1142 243, 717 241, "
    + "458 475, 603 27, 862 574, 214 195, 617 128, 691 517, 874 524, 398 315, 591 606, 1032 522, 815 608, 80 496, 507 418, 858 182, 761 566, 777 93, 908 525, 231 172, 1076 407, 768 506, "
    + "70 485, 99 320, 1269 612, 1194 408, 358 177, 1038 237, 35 209, 1115 566, 485 419, 1062 357, 1193 366, 950 280, 1132 628, 21 397, 1059 137, 1072 579, 430 441, 124 497, 756 588, 1145 209, "
    + "1043 428, 1003 370, 858 359, 13 556, 1116 643, 1264 344, 948 619, 67 240, 372 568, 1206 190").Split(", ");

static string[] Flakes() => (
    "125 98, 183 374, 356 320, 525 625, 444 626, 83 600, 334 446, 815 526, 771 562, 921 519, 559 41, 66 377, 962 331, 788 438, 1086 173, 1157 186, 493 241, 58 185, 675 182, 289 527, "
    + "1054 373, 1062 578, 382 461, 859 542, 755 612, 734 375, 922 170, 828 477, 1096 260, 1013 290, 1030 517, 1065 367, 941 477, 728 586, 1151 472, 1006 679, 464 337, 350 636, 559 496, 643 315, "
    + "1042 580, 1070 524, 1214 421, 648 217, 1011 529, 760 643, 164 354, 27 200, 227 65, 1186 673, 110 284, 1221 237, 227 539, 289 277, 511 220, 133 438, 75 63, 752 373, 362 260, 58 89, "
    + "245 74, 61 46, 53 387, 533 135, 331 193, 1081 6, 799 608, 98 258, 320 42, 18 357, 241 297, 700 505, 73 320, 928 569, 1249 51, 550 416, 324 489, 471 100, 657 109, 59 463").Split(", ");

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

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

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
