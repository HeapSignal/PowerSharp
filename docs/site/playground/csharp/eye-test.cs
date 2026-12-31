using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;
using PowerSharp.Transitions;

// The chart, line by line. Try "14213D" or "F4F5F8" for the fourth line.
(string Word, double Size, string Color)[] lines =
[
    ("CAN", 164, "14213D"),
    ("YOU", 118, "3D4F7A"),
    ("READ", 84, "6C7A9C"),
    ("THIS", 64, "A9B3C9"),
    ("LAST", 50, "C9D0DE"),
    ("LINE", 40, "E3E7EF"),
];

// A browser has no fonts for programs, so the playground puts two into the folder "fonts". The check needs them to measure the text.
var fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false }, DefaultRegularFont = "Archivo" };
using var measurement = new LayoutMeasurement(new RenderOptions { Fonts = fonts });
var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());

using var deck = Presentation.Create();
Slide test = Chart();
_ = Text(test, Box(740, 230, 520, 280), "Read to\nthe end,\nplease.", 96, "14213D");
VectorShape stick = Draw(test, Box(480, 116, 250, 120), "M8 8 L226 86", Fill.None, Line("8D4B2A", 13));
VectorShape tip = Shape(test, PresetShape.Ellipse, Box(474, 110, 28, 28), Solid("FF3B30"));
foreach (VectorShape part in (VectorShape[])[stick, tip])
{
    _ = Move(test, part, 0.8, 4.2, [.. lines.Select((line, i) => (((line.Size - 164) * 1.1), Top(i) + (line.Size * 0.6) - 124))]);
}

Next(test, TransitionKind.Fade, 0.5, 5.8);

// The rule measures what is behind each text, as a viewer sees it. A finding has the numbers.
Dictionary<string, LintFinding> pale = Pale(test).ToDictionary(finding => finding.Ref.Resolve(deck).Node is Shape shape ? shape.Name : "");
EffectiveTheme theme = test.GetEffectiveTheme();
Slide result = Chart();
for (int i = 0; i < lines.Length; i++)
{
    bool fails = pale.TryGetValue(lines[i].Word, out LintFinding? finding);
    double ratio = finding?.Values.First(value => value.Name == "ratio").Number ?? ColorMetrics.ContrastRatio(theme.Resolve(ColorSpec.FromHex(lines[i].Color)), theme.Resolve(ColorSpec.FromHex("FFFFFF")));
    Console.WriteLine($"{lines[i].Word,-5} {ratio:0.0}:1  {finding?.Message}");

    double y = Top(i) + (lines[i].Size * 0.6) - 23;
    VectorShape tag = Rounded(result, Box(604, y, 164, 46), 23, Solid(fails ? "E3122B" : "FFFFFF"));
    VectorShape number = Text(result, Box(596, y + 2, 180, 42), $"{ratio:0.0} : 1", 26, fails ? "FFFFFF" : "14213D", "JetBrains Mono", ParagraphAlignment.Center);
    _ = Animate(result, tag, AnimationPreset.Zoom, 0.4 + (i * 0.25), 0.25);
    _ = Animate(result, number, AnimationPreset.Zoom, 0.4 + (i * 0.25), 0.25);
}

_ = Animate(result, Text(result, Box(820, 130, 450, 200), "It is\nnot you.", 92, "14213D"), AnimationPreset.Fade, 2.2, 0.4);
_ = Animate(result, Text(result, Box(820, 370, 450, 200), "It is\nthe slide.", 92, "E3122B"), AnimationPreset.Fade, 3.2, 0.4);
Next(result, TransitionKind.Cut, 0.01, 6);

// So the slide gets the glasses.
Slide fitting = Chart();
VectorShape glasses = Draw(fitting, Box(20, 40, 600, 200), "M112 100 A88 88 0 1 1 288 100 A88 88 0 1 1 112 100 Z M312 100 A88 88 0 1 1 488 100 A88 88 0 1 1 312 100 Z M288 92 Q300 78 312 92 M112 86 L30 66 M488 86 L570 66", Solid("7FE3FF", 0.22), Line("E3122B", 13));
AnimationEffect putOn = Animate(fitting, glasses, AnimationPreset.Ascend, 0.2, 0.6);
VectorShape words = Text(fitting, Box(740, 230, 520, 280), "Try\nthese.", 110, "14213D");
Next(fitting, TransitionKind.Cut, 0.01, 1.8);

// One operation finds the nearest color that can be read, for every text of the slide.
Slide clear = deck.Slides.AddCopy(fitting);
clear.Timing?.MainSequence.Clear();
_ = new OperationEngine(OperationRegistry.Core).Apply(
    deck,
    [new FixContrastOperation { Targets = [$"{ElementRef.Of(clear)}"], Apply = true }],
    new ApplyOptions { Layout = RenderingLayoutServices.Create(FontProvider.Create(fonts)) });
((VectorShape)clear.Shapes.FindByName(words.Name)[0]).ReplaceText("Try", "Much");
((VectorShape)clear.Shapes.FindByName(words.Name)[0]).ReplaceText("these.", "better.");
_ = Text(clear, Box(746, 500, 520, 60), $"Too pale before: {pale.Count} lines. Now: {Pale(clear).Count()}.", 32, "14213D");
Next(clear, TransitionKind.Fade, 1.2, 4.5);

deck.Save("eye-test.pptx");

// What the rule for contrast finds on a slide.
IEnumerable<LintFinding> Pale(Slide slide) =>
    linter.Lint(deck, new LintOptions { Scope = [ElementRef.Of(slide)] }).Findings.Where(finding => finding.RuleId == "PSL3823");

double Top(int line) => 44 + lines.Take(line).Sum(l => l.Size * 1.16);

Slide Chart()
{
    Slide slide = Blank(deck, "A5E3D0");
    Shape(slide, PresetShape.Rectangle, Box(60, 30, 520, 660), Solid("FFFFFF")).Format.Effects = Shadow("14213D", 0.25, 36, 12);
    for (int i = 0; i < lines.Length; i++)
    {
        VectorShape line = Text(slide, Box(60, Top(i), 520, lines[i].Size * 1.2), lines[i].Word, lines[i].Size, lines[i].Color, alignment: ParagraphAlignment.Center);
        line.Name = lines[i].Word;
    }

    return slide;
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
