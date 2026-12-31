using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;
using PowerSharp.Vba;

// The first suitcase has a link that says kittens. Let it lead to the kittens too, and scan again.
const string LinkText = "www.kittens.example";
const string LinkOpens = "https://www.crocodiles.example";

const string Crocodile = "M6 104 Q34 58 74 56 L84 40 Q96 32 104 54 L164 26 L160 42 L148 40 L144 54 L130 50 L124 66 L112 72 L128 76 L134 66 L144 80 L152 70 L164 90 L106 98 L104 122 L88 122 L86 100 L48 102 L46 122 L30 122 L28 104 Z";
const string Kitten = "M44 62 L48 18 L74 40 Q85 37 96 40 L122 18 L126 62 Q140 100 116 122 Q85 142 54 122 Q30 100 44 62 Z M68 74 L68 84 M102 74 L102 84 M78 96 L92 96 L85 104 Z M36 92 L8 86 M36 102 L8 108 M134 92 L162 86 M134 102 L162 108";
const string Robot = "M56 34 L116 34 L116 74 L56 74 Z M86 34 L86 16 M78 8 L94 8 L94 16 L78 16 Z M68 48 L78 48 L78 58 L68 58 Z M94 48 L104 48 L104 58 L94 58 Z M46 80 L126 80 L126 128 L46 128 Z M46 88 L26 110 M126 88 L146 110 M64 128 L64 144 M108 128 L108 144";
const string Clock = "M85 34 A52 52 0 1 0 85 138 A52 52 0 1 0 85 34 Z M85 56 L85 88 L108 98 M34 48 Q26 20 58 24 Z M136 48 Q144 20 112 24 Z M50 128 L38 144 M120 128 L132 144";
const string Shirt = "M44 14 Q75 34 106 14 L144 40 L128 66 L114 58 L114 136 L36 136 L36 58 L22 66 L6 40 Z";
const string Socks = "M20 14 L62 14 L62 80 L96 104 Q104 128 78 130 L30 108 Q20 98 20 86 Z M20 32 L62 32 M88 20 L128 20 L128 76 Q150 90 142 110 L108 96 M88 20 L88 66 M88 36 L128 36";

// Each suitcase is a deck of its own, with something in it that a scan can find.
(string Color, string Inside, string Clothes, Action<Presentation, Slide> Pack)[] bags =
[
    ("FF9F1C", LinkOpens.Contains(LinkText) ? Kitten : Crocodile, Shirt, (bag, slide) => slide.Shapes.Shapes.AddTextBox(Box(100, 100, 600, 60), LinkText).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl(LinkOpens)),
    ("2EC4B6", Robot, Socks, (bag, slide) => slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("MZ. Only the first letters of a program."u8.ToArray(), "robot.exe"), Box(100, 100, 200, 200))),
    ("E71D36", Clock, Shirt, (bag, slide) => bag.EnsureVbaProject().Modules.AddStandardModule("Alarm").SourceCode = "Sub Auto_Open()\r\n    Shell \"ring.exe\"\r\nEnd Sub\r\n"),
];

using var deck = Presentation.Create();
Slide hall = Hall(right: true);
for (int i = 0; i < bags.Length; i++)
{
    _ = Move(hall, Suitcase(hall, 26 + (i * 284), 386, 256, Solid(bags[i].Color), Line("22223B", 6)), 0.7, 3, (950, 0));
}

Scanner(hall, 880);
_ = Text(hall, Box(48, 50, 1100, 130), "Anything to declare?", 104, "22223B");
Next(hall, TransitionKind.Fade, 0.4, 3.5);

// The scan reads the decks. It opens no link and runs no program.
Slide ray = Blank(deck, "03045E");
for (int i = 1; i < 16; i++)
{
    _ = Shape(ray, PresetShape.Rectangle, Box(i * 80, 0, 2, 720), Solid("0A1580"));
}

int left = 0;
var taken = new bool[bags.Length];
for (int i = 0; i < bags.Length; i++)
{
    using var bag = Presentation.Create();
    bags[i].Pack(bag, Blank(bag, "FFFFFF"));
    SecurityScanReport report = bag.ScanSecurity();
    SecurityFinding worst = report.Findings.MaxBy(finding => finding.Severity)!;
    foreach (SecurityFinding finding in report.Findings)
    {
        Console.WriteLine($"Suitcase {i + 1}: {finding.RuleId} {finding.Severity}: {finding.Message}");
    }

    double x = 40 + (i * 410);
    double seen = 0.5 + (i * 0.9);
    SanitizeCategory[] risks = [.. report.Findings.Where(finding => finding.Severity > DiagnosticSeverity.Info).Select(finding => finding.SanitizeCategory).OfType<SanitizeCategory>().Distinct()];
    taken[i] = risks.Length > 0;
    string color = taken[i] ? "FF9F1C" : "90E0EF";
    _ = Suitcase(ray, x, 70, 380, Solid("48CAE4", 0.12), Line("48CAE4", 5));
    _ = Draw(ray, Box(x + 24, 150, 150, 150), bags[i].Clothes, Fill.None, Line("48CAE4", 4));
    VectorShape thing = Draw(ray, Box(x + 180, 160, 170, 150), bags[i].Inside, Fill.None, Line("48CAE4", 5));
    VectorShape alarm = Draw(ray, Box(x + 180, 160, 170, 150), bags[i].Inside, Solid(color, 0.25), Line(color, 7));
    _ = Animate(ray, alarm, AnimationPreset.Fade, seen, 0.15);
    Forever(Animate(ray, alarm, AnimationPreset.GrowShrink, seen + 0.2, 0.35, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(118) }));
    _ = Animate(ray, Text(ray, Box(x, 400, 380, 60), $"{worst.Severity}", 46, color), AnimationPreset.Fade, seen + 0.2, 0.2);
    _ = Animate(ray, Text(ray, Box(x, 456, 380, 44), worst.RuleId, 28, "FFFFFF", "JetBrains Mono"), AnimationPreset.Fade, seen + 0.3, 0.2);
    _ = Animate(ray, Text(ray, Box(x, 500, 370, 190), worst.Message, 23, "CAF0F8"), AnimationPreset.Fade, seen + 0.4, 0.2);

    // Each finding names the category that takes the risk away.
    if (taken[i])
    {
        _ = bag.Sanitize(new SanitizeOptions { Categories = risks });
        left += bag.ScanSecurity().Findings.Count(finding => finding.Severity > DiagnosticSeverity.Info);
    }
}

VectorShape beam = Shape(ray, PresetShape.Rectangle, Box(-20, 0, 10, 720), Solid("CAF0F8"));
beam.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("48CAE4").WithAlpha(Ratio.FromPercent(70)), Pixels(40)));
_ = Move(ray, beam, 0.1, 2.9, (1330, 0));
Next(ray, TransitionKind.Cut, 0.01, 7);

Slide exit = Hall(right: false);
MotionRoute outside = new MotionPathBuilder().MoveTo(new SlidePoint(-0.75, 0)).LineTo(SlidePoint.Zero).End().Build();
for (int i = 0; i < bags.Length; i++)
{
    _ = Animate(exit, Suitcase(exit, 430 + (i * 284), 386, 256, Solid(bags[i].Color), Line("22223B", 6)), AnimationPreset.MotionUser, 0.3, 2.2, EffectClass.MotionRoute, new EffectOptions { Path = outside });
}

Scanner(exit, 0);
foreach (int i in Enumerable.Range(0, bags.Length).Where(i => taken[i]))
{
    _ = Animate(exit, Draw(exit, Box(8 + (i * 128), 78, 170, 150), bags[i].Inside, Solid(((string[])["70E000", "ADB5BD", "FFD60A"])[i]), Line("22223B", 5)), AnimationPreset.Zoom, 1 + (i * 0.3), 0.25);
}

_ = Animate(exit, Text(exit, Box(440, 50, 830, 250), left == 0 ? $"{(taken[0] ? "Nothing found" : "Only kittens")}.\nNo promises." : $"Still {left}\nto look at.", 104, "22223B"), AnimationPreset.Fade, 2.4, 0.3);
Next(exit, TransitionKind.Fade, 0.4, 6);

deck.Save("baggage-control.pptx");

// A belt that runs. The spokes turn, so you can see it.
Slide Hall(bool right)
{
    Slide slide = Blank(deck, "CAF0F8");
    _ = Rounded(slide, Box(-60, 574, 1400, 76), 38, Solid("22223B"));
    for (int i = 0; i < 15; i++)
    {
        _ = Shape(slide, PresetShape.Ellipse, Box(-16 + (i * 90), 586, 52, 52), Solid("4A4E69"));
        VectorShape spokes = Draw(slide, Box(-16 + (i * 90), 586, 52, 52), "M26 6 L26 46 M6 26 L46 26", Fill.None, Line("9A8C98", 5));
        Forever(Animate(slide, spokes, AnimationPreset.Spin, 0, 0.9, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(360) }), back: false);
    }

    return slide;
}

static void Scanner(Slide slide, double x)
{
    _ = Rounded(slide, Box(x, 220, 400, 440), 24, Solid("0077B6"));
    _ = Rounded(slide, Box(x + 30, 254, 340, 90), 14, Solid("03045E"));
    _ = Text(slide, Box(x + 30, 268, 340, 64), "ScanSecurity()", 34, "48CAE4", "JetBrains Mono", ParagraphAlignment.Center);
    for (int i = 0; i < 8; i++)
    {
        _ = Shape(slide, PresetShape.Rectangle, Box(x + 30 + (i * 43), 366, 39, 208), Solid(i % 2 == 0 ? "023E8A" : "03045E"));
    }
}

static ShapeGroup Suitcase(Slide slide, double x, double y, double width, Fill fill, LineProperties line)
{
    double part = width / 380;
    return slide.Shapes.Group(
    [
        Draw(slide, Box(x + (130 * part), y, 120 * part, 60 * part), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M{8 * part} {56 * part} L{8 * part} {12 * part} L{112 * part} {12 * part} L{112 * part} {56 * part}"), Fill.None, line with { Width = Pixels(16 * part) }),
        Rounded(slide, Box(x, y + (50 * part), width, 232 * part), 34 * part, fill, line),
        Shape(slide, PresetShape.Rectangle, Box(x + (56 * part), y + (50 * part), 14 * part, 232 * part), Fill.None, line),
        Shape(slide, PresetShape.Rectangle, Box(x + (310 * part), y + (50 * part), 14 * part, 232 * part), Fill.None, line),
    ]);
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
