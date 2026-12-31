using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Binding;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;
using System.Text.Json;
using System.Text.Json.Nodes;

// How high you jump at home, in meters.
const double JumpAtHome = 0.5;

// Add a world: its gravity, and the colors of its sky and its ground.
const string Worlds = """
    { "worlds": [
        { "world": "Earth", "gravity": 9.81, "sky": "7FC8F8", "ground": "3FA34D", "ink": "10243E" },
        { "world": "Jupiter", "gravity": 24.79, "sky": "F4C095", "ground": "B5651D", "ink": "4A2511" },
        { "world": "Mars", "gravity": 3.72, "sky": "FF9B71", "ground": "B23A2E", "ink": "4A1010" },
        { "world": "Moon", "gravity": 1.62, "sky": "1B1F3B", "ground": "C9CBD6", "ink": "FFFFFF" },
        { "world": "Pluto", "gravity": 0.62, "sky": "3A2E5C", "ground": "E8D5C4", "ink": "FFFFFF" }
    ] }
    """;

// The same legs on every world, so the same speed. Gravity decides the rest.
JsonNode data = JsonNode.Parse(Worlds)!;
JsonArray worlds = data["worlds"]!.AsArray();
double speed = Math.Sqrt(2 * 9.81 * JumpAtHome);
foreach (JsonNode? world in worlds)
{
    double gravity = (double)world!["gravity"]!;
    world["height"] = speed * speed / (2 * gravity);
    world["time"] = 2 * speed / gravity;
}

// The template is one slide. The marker in the name of its first text makes one slide for each world.
using var template = Presentation.Create();
Slide page = Blank(template, "FFFFFF");
Text(page, Box(64, 48, 760, 150), "{{world}}", 128, "000000").Name = "bind:each=worlds";
_ = Text(page, Box(70, 210, 700, 70), "{{height | number(\"0.00\")}} m up", 48, "000000");
_ = Text(page, Box(70, 270, 700, 70), "{{time | number(\"0.00\")}} s in the air", 48, "000000");
using Presentation deck = template.Bind(JsonDocument.Parse(data.ToJsonString()).RootElement).Presentation;

const double Ground = 620, X = 940;
double meter = Math.Min(62, 490 / worlds.Max(world => (double)world!["height"]!));
foreach ((Slide slide, JsonNode? world) in deck.Slides.Zip(worlds))
{
    (string sky, string ground, string ink) = ((string)world!["sky"]!, (string)world["ground"]!, (string)world["ink"]!);
    (double height, double time) = ((double)world["height"]!, (double)world["time"]!);
    slide.Background.SetFill(Solid(sky));
    foreach (Run run in slide.Shapes.Shapes.OfType<VectorShape>().SelectMany(text => text.TextBody!.Paragraphs).SelectMany(line => line.Runs))
    {
        run.Properties.Fill = Solid(ink);
    }

    _ = Shape(slide, PresetShape.Ellipse, Box(X - 1700, Ground, 3400, 1400), Solid(ground));
    foreach ((double x, double y, double size) in ((double, double, double)[])[(420, 672, 90), (640, 648, 60), (1080, 664, 130), (800, 690, 50)])
    {
        _ = Shape(slide, PresetShape.Ellipse, Box(x, y, size, size / 5), Solid("000000", 0.12));
    }

    // A ruler with a line for each meter, and a line at the height of the jump.
    for (int m = 0; m * meter < Ground - 20; m++)
    {
        _ = Shape(slide, PresetShape.Rectangle, Box(1160, Ground - (m * meter) - 2, m % 5 == 0 ? 56 : 28, 4), Solid(ink, 0.6));
        if (m % 5 == 0 && m > 0)
        {
            _ = Text(slide, Box(1212, Ground - (m * meter) - 22, 68, 44), $"{m}", 24, ink, "JetBrains Mono");
        }
    }

    // The mark that your feet reach.
    VectorShape mark = Shape(slide, PresetShape.Rectangle, Box(X + 70, Ground - (height * meter) - 3, 1160 - X - 82, 6), Solid("FFD23F"));
    _ = Animate(slide, mark, AnimationPreset.Fade, 0.8 + (time / 2), 0.3);

    // You, 1.75 m tall. The way up gets slower until it stops, the way down gets faster.
    double tall = 1.75 * meter, half = time / 2;
    VectorShape shadow = Shape(slide, PresetShape.Ellipse, Box(X - (tall * 0.3), Ground + 8, tall * 0.6, 14), Solid("000000", 0.3));
    VectorShape you = Shape(slide, PresetShape.Rectangle, Box(X - (tall / 2), Ground - tall, tall, tall), Solid("FFD23F"), Line("10243E", 3));
    you.Geometry = CustomGeometry.FromSvgPathData(
        "M50 0 C68 0 68 27 50 27 C32 27 32 0 50 0 Z M40 30 L20 5 L12 12 L36 46 L36 70 L30 100 L43 100 L50 74 L57 100 L70 100 L64 70 L64 46 L88 12 L80 5 L60 30 Z",
        new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100) });
    AnimationEffect up = Move(slide, you, 0.8, half, (0, -height * meter));
    (up.Timing.Accelerate, up.Timing.Decelerate) = (Ratio.Zero, Ratio.One);
    AnimationEffect down = Animate(slide, you, AnimationPreset.MotionUser, 0.8 + half, half, EffectClass.MotionRoute, new EffectOptions
    {
        Path = new MotionPathBuilder().MoveTo(new SlidePoint(0, -height * meter / 720)).LineTo(SlidePoint.Zero).End().Build(),
    });
    (down.Timing.Decelerate, down.Timing.Accelerate) = (Ratio.Zero, Ratio.One);
    if (time > 5)
    {
        _ = Animate(slide, Text(slide, Box(70, 400, 700, 80), "Still up there.", 56, "FFD23F"), AnimationPreset.Fade, 5, 0.6);
    }

    Next(slide, TransitionKind.Push, 0.6, 0.8 + time + (time > 5 ? 2 : 1.2), new SideDirectionOptions(SideDirection.Left));
}

deck.Save("jump.pptx");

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
