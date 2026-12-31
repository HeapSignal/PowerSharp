using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.DeckAsCode;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// The hat leaves in blue. In which color does it arrive?
const string Blue = "3A86FF";
const string Arrives = "FF006E";

// The traveler is a small deck of one slide.
using var traveler = Presentation.Create();
ShapeGroup person = Person(Blank(traveler, "10002B"));

// The machine writes the deck as text, changes one color in it, and makes a new deck of the text.
string text = DeckAsCodeExporter.ToSingleFile(traveler).Json;
string edited = text.Replace(Blue, Arrives, StringComparison.Ordinal);
using Presentation rebuilt = DeckAsCodeImporter.FromSingleFile(edited);
string[] lines = text.Split('\n');
string[] changed = [.. edited.Split('\n').Except(lines)];
Console.WriteLine($"The traveler is a text of {text.Length:N0} characters in {lines.Length:N0} lines. Lines changed: {changed.Length}.");

using var deck = Presentation.Create();
Slide ready = Booths(0.12, 0.12);
_ = Enter(ready, person, 0);
_ = Text(ready, Box(420, 236, 440, 100), "Teleport", 88, "FFFFFF", alignment: ParagraphAlignment.Center);
_ = Text(ready, Box(420, 344, 440, 50), "deck > text > deck", 32, "C77DFF", "JetBrains Mono", ParagraphAlignment.Center);
Next(ready, TransitionKind.Fade, 0.5, 2);

// The traveler falls apart into lines of the text. The line with the hat stops in the middle.
Slide away = Booths(0.6, 0.12);
_ = Animate(away, Enter(away, person, 0), AnimationPreset.Dissolve, 0.2, 0.9, EffectClass.Exit);
int hat = Array.FindIndex(lines, line => line.Contains(Blue, StringComparison.Ordinal));
string[] stream = [.. lines[(hat - 14)..(hat + 30)].Where(line => line.Trim().Length > 8 && !line.Contains(Blue, StringComparison.Ordinal)).Take(24)];
for (int i = 0; i < stream.Length; i++)
{
    int row = i * 5 % 8;
    double y = row < 4 ? 140 + (row * 46) : 420 + ((row - 4) * 44);
    string part = stream[i].Trim();
    VectorShape flying = Text(away, Box(150, y, 660, 40), part[..Math.Min(part.Length, 26)], 25, i % 3 == 0 ? "FFFFFF" : "E0AAFF", "JetBrains Mono");
    double start = 0.5 + (i * 0.11);
    _ = Animate(away, flying, AnimationPreset.Fade, start, 0.15);
    _ = Move(away, flying, start, 1.5, (760, 0));
    _ = Animate(away, flying, AnimationPreset.Fade, start + 1.3, 0.2, EffectClass.Exit);
}

int at = lines[hat].IndexOf(Blue, StringComparison.Ordinal);
VectorShape old = Text(away, Box(340, 330, 600, 76), lines[hat].Substring(at - 6, 14), 54, Blue, "JetBrains Mono", ParagraphAlignment.Center);
MotionRoute toTheMiddle = new MotionPathBuilder().MoveTo(new SlidePoint(-0.3, 0)).LineTo(SlidePoint.Zero).End().Build();
_ = Animate(away, old, AnimationPreset.Fade, 0.8, 0.2);
_ = Animate(away, old, AnimationPreset.MotionUser, 0.8, 0.7, EffectClass.MotionRoute, new EffectOptions { Path = toTheMiddle });
_ = Animate(away, old, AnimationPreset.Fade, 2.4, 0.05, EffectClass.Exit);
VectorShape fresh = Text(away, Box(340, 330, 600, 76), changed[0].Substring(at - 6, 14), 54, Arrives, "JetBrains Mono", ParagraphAlignment.Center);
_ = Animate(away, fresh, AnimationPreset.Zoom, 2.4, 0.2);
_ = Move(away, fresh, 3.2, 0.7, (380, 0));
_ = Animate(away, fresh, AnimationPreset.Fade, 3.7, 0.2, EffectClass.Exit);
Next(away, TransitionKind.Cut, 0.01, 4.3);

// On the other side a new traveler comes out of the text.
Slide there = Booths(0.12, 0.6);
_ = Animate(there, Enter(there, (ShapeGroup)rebuilt.Slides[0].Shapes.Shapes[0], 760), AnimationPreset.Dissolve, 0.1, 0.9);
VectorShape bubble = Draw(there, Box(440, 180, 420, 210), "M40 0 L340 0 Q380 0 380 40 L380 90 L416 110 L380 130 L380 160 Q380 200 340 200 L40 200 Q0 200 0 160 L0 40 Q0 0 40 0 Z", Solid("FFFFFF"));
_ = Animate(there, bubble, AnimationPreset.Zoom, 1.5, 0.25);
_ = Animate(there, Text(there, Box(440, 212, 380, 140), "Feeling fine.\nWhy?", 52, "10002B", alignment: ParagraphAlignment.Center), AnimationPreset.Fade, 1.6, 0.25);
Next(there, TransitionKind.Cut, 0.01, 5);

deck.Save("teleporter.pptx");

// Copies a traveler into the show. A shape can come from another deck.
static ShapeGroup Enter(Slide slide, ShapeGroup traveler, double right)
{
    Point2D place = traveler.Transform!.Offset!.Value;
    return slide.Shapes.Shapes.InsertCopy(slide.Shapes.Shapes.Count, traveler, new Point2D(place.X + Pixels(right), place.Y));
}

Slide Booths(double left, double right)
{
    Slide slide = Blank(deck, "10002B");
    _ = Shape(slide, PresetShape.Rectangle, Box(0, 610, 1280, 110), Solid("240046"));
    _ = Draw(slide, Box(260, 560, 760, 120), "M0 60 L0 100 Q0 110 20 110 L740 110 Q760 110 760 100 L760 60", Fill.None, Line("5A189A", 14));
    foreach ((double x, double light) in ((double, double)[])[(110, left), (870, right)])
    {
        VectorShape glass = Rounded(slide, Box(x, 110, 300, 500), 60, Solid("9D4EDD", light), Line("9D4EDD", 8));
        glass.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("9D4EDD").WithAlpha(Ratio.FromPercent(50)), Pixels(light > 0.5 ? 60 : 24)));
        _ = Draw(slide, Box(x + 30, 150, 60, 300), "M10 60 Q10 10 50 8 M10 90 L10 250", Fill.None, Line("E0AAFF", 9));
        _ = Rounded(slide, Box(x - 20, 584, 340, 44), 14, Solid("7B2CBF"));
        _ = Rounded(slide, Box(x + 60, 82, 180, 44), 14, Solid("7B2CBF"));
    }

    return slide;
}

static ShapeGroup Person(Slide slide)
{
    Shape[] parts =
    [
        Draw(slide, Box(210, 500, 100, 84), "M14 0 L42 0 L42 84 L4 84 Q2 68 14 66 Z M58 0 L86 0 L86 66 Q98 68 96 84 L58 84 Z", Solid("5A189A")),
        Draw(slide, Box(190, 380, 140, 140), "M40 0 L100 0 Q136 10 136 60 L136 132 L4 132 L4 60 Q4 10 40 0 Z", Solid("FFBE0B")),
        Shape(slide, PresetShape.Ellipse, Box(208, 276, 104, 112), Solid("F2C49B")),
        Shape(slide, PresetShape.Ellipse, Box(238, 322, 13, 16), Solid("10002B")),
        Shape(slide, PresetShape.Ellipse, Box(272, 322, 13, 16), Solid("10002B")),
        Draw(slide, Box(240, 350, 44, 20), "M2 2 Q22 24 42 2", Fill.None, Line("10002B", 5)),
        Rounded(slide, Box(306, 470, 76, 62), 10, Solid("FB5607")),
        Draw(slide, Box(326, 452, 36, 22), "M4 20 L4 4 L32 4 L32 20", Fill.None, Line("FB5607", 7)),
        Draw(slide, Box(176, 196, 168, 106), "M34 78 L42 18 Q44 2 62 6 L84 14 L106 6 Q124 2 126 18 L134 78 Q168 80 166 94 Q164 104 84 104 Q4 104 2 94 Q0 80 34 78 Z", Solid(Blue)),
    ];
    return slide.Shapes.Group(parts);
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
