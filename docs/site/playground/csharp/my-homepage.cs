using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Import.Html;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// You can say who you are. Everybody is a visitor here.
const int Visitor = 7;

const string Year1999 = """
    <style>
      h1 { color: lime; font: bold 68px "JetBrains Mono" }
      p, li { color: yellow; font: 34px "JetBrains Mono" }
      th, td { color: cyan; background: navy; border: 4px solid fuchsia; padding: 8px; font: 30px "JetBrains Mono" }
    </style>
    """;
const string Today = """
    <style>
      h1 { color: #1B1B3A; font: bold 84px Archivo }
      p, li { color: #6F6781; font: 34px Archivo }
      th, td { color: #1B1B3A; background: #FFF7EF; font: 34px Archivo; padding: 11px 0; border-bottom: 2px solid #D9CFC4 }
      th { color: #FF5C39; text-align: left }
    </style>
    """;
string html = $"""
    <h1>WELCOME TO MY HOMEPAGE!!!</h1>
    <p>You are visitor <b>{Visitor:000000}</b></p>
    <ul><li>I like fish</li><li>I like stars</li></ul>
    <table>
      <tr><th>My fish</th><th>Mood</th><th>Speed</th></tr>
      <tr><td>Gary</td><td>calm</td><td>slow</td></tr>
      <tr><td>Bubbles</td><td>angry</td><td>fast</td></tr>
      <tr><td>Sushi</td><td>worried</td><td>very fast</td></tr>
    </table>
    <script>alert("Please sign my guestbook!")</script>
    """;

// Everything looks as in a browser. Without this option, the text takes the look of the slide.
var looks = new HtmlSlideImportOptions { Content = new HtmlImportOptions { InheritTargetFormatting = false } };
using var deck = Presentation.Create();

// 1999. The heading becomes the title, the list a list and the table a table. The script stays outside.
Slide old = HtmlImporter.ImportSlides(deck, Year1999 + html, looks).Slides[0];
old.Background.SetFill(Solid("000033"));
var random = new Random(3);
for (int i = 0; i < 46; i++)
{
    double size = random.Next(8, 22);
    VectorShape star = Shape(old, PresetShape.Star4, Box(random.Next(1260), random.Next(700), size, size), Solid(i % 3 == 0 ? "FFFF66" : "FFFFFF"));
    old.Shapes.Shapes.SendToBack(star);
    Forever(Animate(old, star, AnimationPreset.GrowShrink, random.NextDouble(), 0.4, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(20) }));
}

Place(old, Box(20, 20, 1240, 110), Box(50, 186, 700, 200), Box(50, 396, 690, 240));
VectorShape rainbow = Shape(old, PresetShape.Rectangle, Box(0, 146, 1280, 12), Gradient(0, "FF0000", "FFFF00", "00FF00", "00FFFF", "0000FF", "FF00FF"));
foreach ((double start, double from, double to) in ((double, double, double)[])[(0.8, 0, -1), (3.2, 1, 0)])
{
    AnimationEffect marquee = Animate(old, old.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderRole.Title), AnimationPreset.MotionUser, start, 2.4, EffectClass.MotionRoute,
        new EffectOptions { Path = MotionPathBuilder.Line(new SlidePoint(from, 0), new SlidePoint(to, 0)) });
    (marquee.Timing.Accelerate, marquee.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
}

VectorShape sign = Shape(old, PresetShape.Diamond, Box(790, 200, 430, 430), Solid("FFCC00"), Line("000000", 10));
VectorShape words = Text(old, Box(790, 356, 430, 130), "UNDER\nCONSTRUCTION", 40, "000000", alignment: ParagraphAlignment.Center);
foreach (VectorShape part in (VectorShape[])[sign, words])
{
    part.Transform = part.Transform! with { Rotation = Angle.FromDegrees(-7) };
    Forever(Animate(old, part, AnimationPreset.Spin, 0, 0.6, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(14) }));
}

Next(old, TransitionKind.Fade, 0.5, 6);

// Today. The same HTML and the same import.
Slide grown = HtmlImporter.ImportSlides(deck, Today + html, looks).Slides[0];
grown.Background.SetFill(Solid("FFF7EF"));
Place(grown, Box(72, 50, 800, 230), Box(72, 310, 460, 230), Box(570, 310, 640, 230));
foreach ((int i, Shape part) in grown.Shapes.Shapes.ToArray().Index().Skip(1))
{
    _ = Animate(grown, part, AnimationPreset.Ascend, i * 0.3, 0.7);
}

// The fish read their speed in the table.
Table facts = grown.Shapes.Shapes.OfType<Table>().First();
string[] colors = ["2EC4B6", "FF5C39", "F4B942"];
for (int i = 0; i < 3; i++)
{
    double seconds = facts[i + 1, 2].TextBody!.GetPlainText() switch { "slow" => 6, "fast" => 2.4, _ => 1.1 };
    VectorShape fish = Draw(grown, Box(-130, 590 + (i * 40), 100, 50), "M0 8 L26 25 L0 42 Q8 25 0 8 Z M18 25 Q48 -8 94 22 Q98 25 94 28 Q48 58 18 25 Z", Solid(colors[i]));
    AnimationEffect swim = Move(grown, fish, 1.2 + (i * 0.5), seconds, (1500, 0));
    Forever(swim, back: false);
}

_ = Animate(grown, Text(grown, Box(850, 66, 400, 160), "Same HTML.\nIt grew up.", 58, "FF5C39"), AnimationPreset.Fade, 1.6, 0.6);
Next(grown, TransitionKind.Push, 0.8, 7);
deck.Save("my-homepage.pptx");

// Where the title, the text and the table of a slide are.
static void Place(Slide slide, params Rect2D[] places)
{
    Shape[] parts = [.. slide.Shapes.Shapes.Where(shape => shape.Placeholder is not null || shape is Table)];
    foreach ((Shape part, Rect2D place) in parts.Zip(places))
    {
        part.Transform = new DeclaredTransform(place.Location, place.Size, null, null, null);
        foreach (TableColumn column in (part as Table)?.Columns ?? Enumerable.Empty<TableColumn>())
        {
            column.Width = place.Width / 3;
        }
    }
}

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
