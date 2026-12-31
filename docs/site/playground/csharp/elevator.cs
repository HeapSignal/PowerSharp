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

// The floors, from the bottom to the top. Add one of your own.
(string Name, Action<Slide> Draw)[] floors = [("Lobby", Lobby), ("Aquarium", Aquarium), ("The meeting is almost over", Meeting), ("Another elevator", Mirror), ("This floor is not designed yet", Empty)];

using var deck = Presentation.Create();
for (int i = 0; i < floors.Length; i++)
{
    Slide slide = Blank(deck, "F6EFE2");
    floors[i].Draw(slide);

    // The doors wait behind the wall, and close before the next floor.
    VectorShape left = Shape(slide, PresetShape.Rectangle, Box(-160, 90, 400, 540), Gradient(0, "8795A1", "B7C2CC"), Line("6C7A86", 2));
    VectorShape right = Shape(slide, PresetShape.Rectangle, Box(1040, 90, 400, 540), Gradient(0, "B7C2CC", "8795A1"), Line("6C7A86", 2));
    _ = Draw(slide, Box(0, 0, 1280, 720), "M0 0 L1280 0 L1280 720 L0 720 Z M240 90 L240 630 L1040 630 L1040 90 Z", Solid("C9B79C"));
    _ = Shape(slide, PresetShape.Rectangle, Box(234, 84, 812, 552), Fill.None, Line("B8893B", 12));
    _ = Rounded(slide, Box(560, 14, 160, 56), 12, Solid("1B1B1E"));
    _ = Text(slide, Box(560, 16, 160, 52), $"{i}", 34, "FF9F1C", "JetBrains Mono", ParagraphAlignment.Center);
    VectorShape name = Text(slide, Box(240, 650, 800, 50), floors[i].Name, 32, "3D2B1F", alignment: ParagraphAlignment.Center);
    _ = Animate(slide, name, AnimationPreset.Fade, 0.6, 0.4);

    double stay = 3.4;
    _ = Move(slide, left, stay, 0.5, (400, 0));
    _ = Move(slide, right, stay, 0.5, (-400, 0));

    // The slide opens from the middle, like the doors that the slide before has closed.
    Next(slide, TransitionKind.Split, 0.8, stay + 0.8, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out));
}

deck.Save("elevator.pptx");

void Lobby(Slide slide)
{
    _ = Shape(slide, PresetShape.Rectangle, Box(240, 480, 800, 160), Solid("D8A47F"));
    _ = Rounded(slide, Box(700, 400, 230, 60), 20, Solid("E4572E"));
    _ = Rounded(slide, Box(700, 300, 60, 160), 20, Solid("C8431D"));
    _ = Shape(slide, PresetShape.Rectangle, Box(720, 460, 14, 60), Solid("3D2B1F"));
    _ = Shape(slide, PresetShape.Rectangle, Box(896, 460, 14, 60), Solid("3D2B1F"));
    for (int i = 0; i < 5; i++)
    {
        VectorShape leaf = Draw(slide, Box(240, 270, 300, 300), "M150 150 Q120 70 150 0 Q180 70 150 150 Z", Solid(i % 2 == 0 ? "2A9D5B" : "1F7A46"));
        leaf.Transform = leaf.Transform! with { Rotation = Angle.FromDegrees((i - 2) * 32) };
        Forever(Animate(slide, leaf, AnimationPreset.Spin, i * 0.2, 1.4, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(5) }));
    }

    _ = Shape(slide, PresetShape.FlowChartManualOperation, Box(340, 416, 100, 104), Solid("8D5A3B"));
    _ = Text(slide, Box(560, 150, 420, 80), "Going up", 56, "3D2B1F");
}

void Aquarium(Slide slide)
{
    _ = Shape(slide, PresetShape.Rectangle, Box(240, 90, 800, 540), Gradient(90, "1CB5C9", "0B4F6C"));
    string[] colors = ["FF9F1C", "FFD23F", "FF6B6B", "F15BB5", "FFFFFF"];
    for (int i = 0; i < 5; i++)
    {
        VectorShape fish = Draw(slide, Box(100, 140 + (i * 90), 120, 60), "M0 6 L30 30 L0 54 Z M24 30 Q60 -6 114 30 Q60 66 24 30 Z", Solid(colors[i]));
        _ = Move(slide, fish, i * 0.35, 3 + (i % 2), (300, 30), (560, -20), (1000, 10));
    }

    for (int i = 0; i < 8; i++)
    {
        VectorShape bubble = Shape(slide, PresetShape.Ellipse, Box(300 + (i * 90), 640, 18, 18), Fill.None, Line("D5F5FA", 3));
        Forever(Move(slide, bubble, i * 0.3, 2.4, (14, -560)), back: false);
    }
}

void Meeting(Slide slide)
{
    _ = Shape(slide, PresetShape.Rectangle, Box(240, 90, 800, 540), Solid("DDE3E8"));
    for (int i = 0; i < 4; i++)
    {
        double x = 300 + (i * 180);
        _ = Draw(slide, Box(x, 280, 120, 200), "M60 110 L60 200 M20 134 Q60 116 100 134 M26 156 Q60 140 94 156 M32 178 Q60 164 88 178", Fill.None, Line("FFFFFF", 11));
        VectorShape skull = Draw(slide, Box(x + 14, 270, 92, 104), "M46 0 C92 0 100 60 76 76 L76 100 L16 100 L16 76 C-8 60 0 0 46 0 Z", Solid("FFFFFF"));
        VectorShape eyes = Draw(slide, Box(x + 14, 270, 92, 104), "M18 40 A12 12 0 1 0 42 40 A12 12 0 1 0 18 40 Z M50 40 A12 12 0 1 0 74 40 A12 12 0 1 0 50 40 Z", Solid("2B2D42"));
        foreach (VectorShape part in (VectorShape[])[skull, eyes])
        {
            Forever(Move(slide, part, i * 0.3, 0.9, (0, i == 2 ? 14 : 5)));
        }
    }

    VectorShape arm = Draw(slide, Box(890, 240, 60, 240), "M10 230 Q50 200 44 130 L40 20 M40 40 L22 10 M40 34 L40 0 M40 40 L58 12", Fill.None, Line("FFFFFF", 9));
    _ = Animate(slide, arm, AnimationPreset.Wipe, 1.2, 0.5, options: null);
    _ = Shape(slide, PresetShape.Rectangle, Box(260, 470, 760, 40), Solid("6B4F3A"));
    _ = Shape(slide, PresetShape.Rectangle, Box(260, 510, 760, 120), Solid("54402F"));
    VectorShape question = Text(slide, Box(560, 130, 460, 60), "One last question", 36, "2B2D42", alignment: ParagraphAlignment.Right);
    _ = Animate(slide, question, AnimationPreset.Fade, 1.6, 0.3);
}

void Mirror(Slide slide)
{
    for (int i = 0; i < 6; i++)
    {
        double scale = Math.Pow(0.62, i);
        double width = 800 * scale;
        double height = 540 * scale;
        VectorShape wall = Shape(slide, PresetShape.Rectangle, Box(640 - (width / 2), 360 - (height / 2), width, height), Solid(i % 2 == 0 ? "C9B79C" : "BBA787"), Line("B8893B", 10 * scale));
        _ = Animate(slide, wall, AnimationPreset.Zoom, 0.5 + (i * 0.25), 0.4);
    }
}

void Empty(Slide slide)
{
    _ = Shape(slide, PresetShape.Rectangle, Box(240, 90, 800, 540), Solid("FFFFFF"));
    var dashed = new LineProperties { Fill = Solid("9AA5B1"), Width = Pixels(2), Dash = LineDash.Preset(PresetLineDash.Dash) };
    _ = Shape(slide, PresetShape.Rectangle, Box(310, 170, 660, 130), Fill.None, dashed);
    _ = Shape(slide, PresetShape.Rectangle, Box(310, 330, 660, 220), Fill.None, dashed);
    _ = Text(slide, Box(310, 200, 660, 70), "Click to add title", 38, "9AA5B1", alignment: ParagraphAlignment.Center);
    _ = Text(slide, Box(310, 410, 660, 60), "Click to add a floor", 28, "9AA5B1", alignment: ParagraphAlignment.Center);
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
