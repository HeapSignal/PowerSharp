using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;
using System.Text;

// What a translator sends back. Change a word, and the dog grows with it.
(string Language, string Tag, string Word)[] translations =
[
    ("Finnish", "fi-FI", "Nopeusrajoitus"),
    ("German", "de-DE", "Geschwindigkeitsbegrenzung"),
];

const double Short = 400;
double length = Short;
using var deck = Presentation.Create();

// The visitor of the playground has no fonts, so they are in a folder. The measurement lays out text as the drawing does.
using var measurement = new LayoutMeasurement(new RenderOptions { Fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false } } });
LintRuleRegistry rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();

Slide english = Street();
_ = Dog(english, Short);
Title(english, "English");
Next(english, TransitionKind.Fade, 0.5, 2.2);

foreach ((string language, string tag, string word) in translations)
{
    Slide slide = Street();
    var dog = Dog(slide, Short);
    Translate(tag, word);

    // The linter lays the text out and finds the word that has no room.
    LintFinding? finding = new DeckLinter(rules).Lint(deck, new LintOptions { Scope = [ElementRef.Of(dog.Body)] }).Findings.FirstOrDefault(found => found.RuleId == "PSL1208");
    dog.Body.TextBody!.Properties.Wrap = TextWrapping.None;
    TextMeasurement text = measurement.MeasureSlide(slide, default).Elements.First(e => e.Ref == ElementRef.Of(dog.Body)).Text!;
    double tooWide = text.ContentBounds.Width - text.AvailableBounds.Width;
    Console.WriteLine($"{language}: {finding?.Message ?? "It fits."} {tooWide:0} points too wide.");
    Title(slide, language);
    if (finding is not null)
    {
        length = Short + Points(tooWide) + 30;
        VectorShape strip = Rounded(slide, Box(640 - (length / 2), 388, length, 92), 16, Solid("D62839"));
        slide.Shapes.Shapes.Move(slide.Shapes.Shapes.IndexOf(strip), slide.Shapes.Shapes.IndexOf(dog.Body));
        VectorShape label = Draw(slide, Box(244, 214, 500, 120), "M16 0 L484 0 Q500 0 500 16 L500 74 Q500 90 484 90 L380 90 L350 124 L320 90 L16 90 Q0 90 0 74 L0 16 Q0 0 16 0 Z", Solid("D62839"));
        VectorShape words = Text(slide, Box(244, 230, 500, 60), $"{finding.RuleId}: {tooWide:0} points too wide", 28, "FFFFFF", "JetBrains Mono", ParagraphAlignment.Center);
        foreach (VectorShape part in (VectorShape[])[strip, label, words])
        {
            _ = Animate(slide, part, part == strip ? AnimationPreset.Fade : AnimationPreset.Zoom, 0.6, 0.3);
            _ = Animate(slide, part, AnimationPreset.Fade, 2.4, 0.3, EffectClass.Exit);
        }

        // Half of what is missing goes to each side.
        dog.Back.ForEach(part => Move(slide, part, 2.4, 0.8, (-(length - Short) / 2, 0)));
        dog.Front.ForEach(part => Move(slide, part, 2.4, 0.8, ((length - Short) / 2, 0)));
    }

    Next(slide, TransitionKind.Cut, 0.01, 4.4);
}

// The same street for people who read from right to left: the library mirrors it, and the dog turns around.
Slide mirrored = Street();
var walker = Dog(mirrored, length, translations[^1].Word);
deck.MirrorForRtl(new RtlMirrorOptions { Slides = [mirrored] });
_ = Text(mirrored, Box(0, 40, 1280, 110), "Right to left? Good dog.", 84, "23395B", alignment: ParagraphAlignment.Center);
walker.Back.Concat(walker.Front).Append(walker.Body).ToList().ForEach(part => Move(mirrored, part, 0.8, 4, (-1500, 0)));
walker.Legs.ForEach(leg => Forever(Animate(mirrored, leg, AnimationPreset.Spin, 0.8, 0.22, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(walker.Legs.IndexOf(leg) % 2 == 0 ? 24 : -24) })));
Next(mirrored, TransitionKind.Fade, 0.5, 6);

deck.Save("long-dog.pptx");

// The texts go out as XLIFF, the format of translation tools, and come back with a target behind the source.
void Translate(string language, string word)
{
    using var sent = new MemoryStream();
    deck.ExportXliff(sent, new XliffOptions { TargetLanguage = language });
    string xliff = Encoding.UTF8.GetString(sent.ToArray());
    int newest = xliff.LastIndexOf("</source>", StringComparison.Ordinal) + "</source>".Length;
    using var received = new MemoryStream(Encoding.UTF8.GetBytes(xliff.Insert(newest, $"<target>{word}</target>")));
    _ = deck.ImportXliff(received);
}

Slide Street()
{
    Slide slide = Blank(deck, "BDE0FE");
    foreach ((double x, double y) in ((double, double)[])[(1110, 60), (760, 116)])
    {
        _ = Draw(slide, Box(x, y, 200, 80), "M30 72 Q0 72 6 48 Q14 28 44 34 Q60 0 100 8 Q132 10 140 34 Q186 30 190 56 Q188 72 164 72 Z", Solid("FFFFFF"));
    }

    _ = Draw(slide, Box(0, 520, 1280, 200), "M0 40 Q640 -30 1280 40 L1280 200 L0 200 Z", Solid("80B918"));
    _ = Shape(slide, PresetShape.Rectangle, Box(151, 320, 14, 250), Solid("6C757D"));
    VectorShape sign = Shape(slide, PresetShape.Ellipse, Box(98, 200, 120, 120), Solid("FFFFFF"), Line("D62839", 16));
    _ = Text(slide, Box(98, 226, 120, 70), "30", 50, "1B1B1E", alignment: ParagraphAlignment.Center);
    return slide;
}

static void Title(Slide slide, string language) => Text(slide, Box(56, 40, 700, 100), language, 80, "23395B");

static double Points(double points) => points * 96 / 72;

// Three bodies lie on each other: one belongs to the tail, one to the head, and one has the word. So the dog can get longer.
static (VectorShape Body, List<VectorShape> Back, List<VectorShape> Front, List<VectorShape> Legs) Dog(Slide slide, double length, string word = "Speed limit")
{
    double left = 640 - (length / 2);
    double right = 640 + (length / 2);
    var brown = Solid("9C4A1A");
    Rect2D belly = Box(left, 370, length, 128);

    // A leg and the tail turn around the middle of their frames, so only one half of a frame is drawn.
    VectorShape Leg(double x, string color) => Draw(slide, Box(x, 390, 40, 200), "M4 100 L36 100 L36 180 Q36 196 20 196 L16 196 Q4 196 4 180 Z", Solid(color));
    VectorShape Tail() => Draw(slide, Box(left - 114, 276, 260, 260), "M130 130 Q60 126 22 40", Fill.None, Line("9C4A1A", 24));

    List<VectorShape> legs = [Leg(left + 72, "743410"), Leg(right - 66, "743410"), Leg(left + 28, "9C4A1A"), Leg(right - 108, "9C4A1A")];
    VectorShape tail = Tail();
    Forever(Animate(slide, tail, AnimationPreset.Spin, 0, 0.18, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(-28) }));
    List<VectorShape> back = [legs[0], legs[2], tail, Rounded(slide, belly, 50, brown)];
    List<VectorShape> front =
    [
        legs[1], legs[3], Rounded(slide, belly, 50, brown),
        Draw(slide, Box(right - 110, 226, 310, 270), "M14 210 Q44 130 62 70 Q80 14 140 12 Q192 12 212 50 L286 72 Q306 82 294 104 Q280 122 206 118 Q160 122 138 170 Q126 236 96 262 Z", brown),
        Shape(slide, PresetShape.Ellipse, Box(right + 164, 286, 38, 32), Solid("2B1408")),
        Shape(slide, PresetShape.Ellipse, Box(right + 48, 262, 22, 22), Solid("2B1408")),
        Draw(slide, Box(right - 60, 246, 100, 150), "M20 10 Q56 -8 76 26 Q92 100 62 138 Q30 156 14 116 Q-4 50 20 10 Z", Solid("5E2A0C")),
    ];
    VectorShape body = Rounded(slide, belly, 50, brown);
    body.TextBody!.SetText(word);
    Run run = body.TextBody.Paragraphs[0].Runs.First();
    (run.Properties.Size, run.Properties.Bold, run.Properties.Fill, run.Properties.Latin) = (Pixels(56), true, Solid("FFF4E0"), new TextFont("Archivo"));
    return (body, back, front, legs);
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
