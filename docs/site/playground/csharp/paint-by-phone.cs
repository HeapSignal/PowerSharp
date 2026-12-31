using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;
using System.Text.Json;

// How many tokens each painter gets. Try 300, or 1500.
int[] budgets = [2000, 1000];

// The portrait: twelve plain shapes. With a fixed seed the deck has the same IDs in every run, so the count of tokens stays the same.
using var original = Presentation.Create(new CreateOptions { IdSeed = Guid.Empty });
Slide model = Blank(original, "FFFFFF");
foreach ((string name, PresetShape form, Rect2D place, string color) in ((string, PresetShape, Rect2D, string)[])
[
    ("Shoulders", PresetShape.Round2SameRectangle, Box(130, 500, 360, 110), "2D3A8C"),
    ("Left ear", PresetShape.Ellipse, Box(146, 320, 64, 84), "D9702A"), ("Right ear", PresetShape.Ellipse, Box(410, 320, 64, 84), "D9702A"),
    ("Face", PresetShape.Ellipse, Box(175, 206, 270, 324), "F28C38"),
    ("Hat", PresetShape.Trapezoid, Box(205, 108, 210, 134), "0F8B8D"), ("Brim", PresetShape.RoundRectangle, Box(136, 222, 348, 40), "0A6466"),
    ("Left eye", PresetShape.Ellipse, Box(222, 290, 66, 66), "FFFFFF"), ("Right eye", PresetShape.Ellipse, Box(332, 290, 66, 66), "FFFFFF"),
    ("Left pupil", PresetShape.Ellipse, Box(248, 312, 28, 28), "17171C"), ("Right pupil", PresetShape.Ellipse, Box(344, 312, 28, 28), "17171C"),
    ("Nose", PresetShape.Ellipse, Box(258, 334, 104, 118), "D1495B"), ("Mustache", PresetShape.Wave, Box(212, 440, 196, 52), "4A2412"),
])
{
    Shape(model, form, place, Fill.Solid(ColorSpec.FromHex(color))).Name = name;
}

using var deck = Presentation.Create();
Slide first = Page(90, TransitionKind.Fade, 3.2);
foreach (Shape shape in model.Shapes.Shapes)
{
    _ = first.Shapes.Shapes.InsertCopy(first.Shapes.Shapes.Count, shape, shape.Transform!.Offset);
}

_ = Text(first, Box(660, 84, 600, 260), "Paint this.\nBy phone.", 104, "17171C");
Cord(first, "M1010 600 Q1100 700 1280 640");
Forever(Animate(first, Phone(first, 740, 370), AnimationPreset.Spin, 0.6, 0.09, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(5) }));

foreach (int budget in budgets)
{
    // The view is what a model reads instead of a picture: JSON, cut to the budget. Empty texts and links to the theme go first.
    string json = original.Describe(new DescribeOptions(DetailLevel.Style) { Scope = [ElementRef.Of(model)], MaxTokens = budget, OmissionOrder = ["text", "styleRef"] }).ToJson();
    int tokens = HeuristicTokenEstimator.Default.Count(json);
    using var view = JsonDocument.Parse(json);
    JsonElement[] heard = view.RootElement.GetProperty("deck").GetProperty("slides")[0].TryGetProperty("shapes", out JsonElement list) ? [.. list.EnumerateArray()] : [];
    Console.WriteLine($"{budget}: {tokens} tokens, {heard.Length} shapes\n{json}\n");
    if (budget == budgets[0])
    {
        Call(heard, tokens);
    }

    // The painter knows only the JSON.
    Slide painting = Page(760, budget == budgets[0] ? TransitionKind.Push : TransitionKind.Fade, 5.4);
    double time = 0.9;
    foreach (JsonElement part in heard)
    {
        JsonElement bounds = part.GetProperty("bounds");
        _ = PresetShapeTokens.TryParse(part.GetProperty("geometry").GetString(), out PresetShape form);
        VectorShape painted = Shape(painting, form, Box(Side(bounds, "x") + 670, Side(bounds, "y"), Side(bounds, "cx"), Side(bounds, "cy")), Solid(Color(part)));
        _ = Animate(painting, painted, AnimationPreset.Zoom, time += 0.16, 0.35);
    }

    // What the budget has cut.
    foreach (Shape lost in model.Shapes.Shapes.Skip(heard.Length))
    {
        (Point2D place, Size2D size) = (lost.Transform!.Offset!.Value, lost.Transform.Extent!.Value);
        var where = new Rect2D(place.X + Pixels(670), place.Y, size.Width, size.Height);
        VectorShape hole = Shape(painting, PresetShape.Ellipse, where, Fill.None, new LineProperties { Fill = Solid("17171C"), Width = Pixels(3), Dash = LineDash.Preset(PresetLineDash.Dash) });
        VectorShape mark = Text(painting, new Rect2D(where.X, where.Y + (where.Height / 2) - Pixels(26), where.Width, Pixels(50)), "?", 34, "17171C", alignment: ParagraphAlignment.Center);
        time += 0.12;
        _ = Animate(painting, hole, AnimationPreset.Fade, time, 0.3);
        _ = Animate(painting, mark, AnimationPreset.Fade, time, 0.3);
    }

    _ = Text(painting, Box(60, 76, 660, 210), heard.Length == model.Shapes.Shapes.Count ? "Painted from\ntext only." : "A shorter\ncall.", 96, "17171C");
    _ = Text(painting, Box(66, 298, 660, 54), $"{tokens} tokens, {heard.Length} of {model.Shapes.Shapes.Count} shapes", 38, "17171C");
    Cord(painting, "M0 640 Q80 700 200 600");
    _ = Phone(painting, 90, 380);
}

deck.Save("paint-by-phone.pptx");

static double Side(JsonElement bounds, string name) => bounds.GetProperty(name).GetInt64() / 9525.0;
static string Color(JsonElement part) => part.GetProperty("fill").GetProperty("color").GetProperty("hex").GetString()!.TrimStart('#');

// The lines of the JSON, and a signal for each on the cord.
void Call(JsonElement[] heard, int tokens)
{
    Slide slide = Blank(deck, "CDBBFF");
    Next(slide, TransitionKind.Push, 0.7, 5);
    _ = Text(slide, Box(54, 34, 1180, 70), $"The painter hears {tokens} tokens", 56, "17171C");
    const string Wave = "M0 640 C160 560 320 560 480 640 S800 720 960 640 S1200 600 1280 640";
    Cord(slide, Wave);
    for (int i = 0; i < heard.Length; i++)
    {
        VectorShape swatch = Shape(slide, PresetShape.Ellipse, Box(64, 128 + (i * 36), 24, 24), Solid(Color(heard[i])));
        VectorShape line = Text(slide, Box(98, 122 + (i * 36), 1170, 36), string.Join(",", heard[i].EnumerateObject().Where(p => p.Name is "name" or "geometry" or "fill")), 20, "17171C", "JetBrains Mono");
        line.TextBody!.Properties.Wrap = TextWrapping.None;
        _ = Animate(slide, swatch, AnimationPreset.Zoom, 0.8 + (i * 0.2), 0.2);
        _ = Animate(slide, line, AnimationPreset.Wipe, 0.8 + (i * 0.2), 0.5);

        VectorShape signal = Shape(slide, PresetShape.Ellipse, Box(-40, 624, 32, 32), Solid(Color(heard[i])), Line("17171C", 4));
        _ = Move(slide, signal, 0.8 + (i * 0.2), 1.8, [.. Enumerable.Range(0, 28).Select(step => (step * 50.0, -48 * Math.Sin(step * 50 * Math.PI / 480)))]);
    }
}

// A slide with an empty canvas.
Slide Page(double x, TransitionKind kind, double stay)
{
    Slide slide = Blank(deck, "CDBBFF");
    Shape(slide, PresetShape.Rectangle, Box(x, 90, 440, 520), Solid("FFFBF0"), Line("17171C", 14)).Format.Effects = Shadow("3B2A78", 0.35, 34, 16);
    Next(slide, kind, 0.7, stay);
    return slide;
}

static void Cord(Slide slide, string path) => Draw(slide, Box(0, 0, 1280, 720), path, Fill.None, Line("17171C", 9));

// Returns the part that shakes when it rings.
static VectorShape Phone(Slide slide, double x, double y)
{
    _ = Draw(slide, Box(x, y, 360, 260), "M80 100 L280 100 Q318 116 340 240 Q342 260 320 260 L40 260 Q18 260 20 240 Q42 116 80 100 Z", Solid("17171C"));
    _ = Shape(slide, PresetShape.Donut, Box(x + 118, y + 122, 124, 124), Solid("FFFBF0"));
    return Draw(slide, Box(x, y - 16, 360, 110), "M10 90 Q0 30 60 20 Q180 -10 300 20 Q360 30 350 90 Q350 104 330 104 L282 104 Q266 104 264 84 Q262 64 240 62 Q180 54 120 62 Q98 64 96 84 Q94 104 78 104 L30 104 Q10 104 10 90 Z", Solid("17171C"));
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

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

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
