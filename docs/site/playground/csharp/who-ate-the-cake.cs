using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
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

// Who ate it: "baker", "florist" or "cat". The log finds out in any case.
const string Thief = "cat";

// A cake with a log and a history. What is done with operations is written down, with the name of who did it.
using var cake = Presentation.Create(new CreateOptions { EnableOperationLog = true, EnableHistory = true, TimeProvider = new Night() });
Slide table = Blank(cake, "3D0C11");
Spotlight(table, 420, 370, 860);
_ = Shape(table, PresetShape.Ellipse, Box(110, 60, 620, 620), Solid("FFF8F0"));
for (int i = 0; i < 8; i++)
{
    double angle = ((2 * i) + 1) * Math.PI / 8;
    VectorShape slice = Draw(table, Box(160, 110, 520, 520), "M260 260 L260 0 A260 260 0 0 1 443.8 76.2 Z", Gradient(90, "FFC2D1", "FF8FAB"), Line("FFF0F3", 8));
    slice.Transform = slice.Transform! with { Rotation = Angle.FromDegrees(i * 45) };
    slice.Name = $"slice {i}";
    VectorShape cherry = Shape(table, PresetShape.Ellipse, Box(420 + (185 * Math.Sin(angle)) - 29, 370 - (185 * Math.Cos(angle)) - 29, 58, 58), Solid("D00000"), Line("FFF0F3", 6));
    cherry.Name = $"cherry {i}";
}

Do("baker", $$"""{"op":"setAltText","target":"{{Ref("slice 0")}}","altText":"A cake for eight"}""");
Do("florist", $$"""{"op":"setRotation","target":"{{Ref("cherry 0")}}","degrees":20}""");
string before = DeckAsCodeExporter.ToSingleFile(cake).Json;
Do(Thief, $$"""{"op":"deleteElement","targets":["{{Ref("slice 1")}}","{{Ref("cherry 1")}}"]}""");

// The show: the scene of the crime is a copy of the slide as it is now.
using var deck = Presentation.Create();
Slide scene = deck.Slides.AddCopy(table);
_ = Text(scene, Box(790, 200, 480, 340), "Who ate\nthe cake?", 92, "FFC2D1");
Next(scene, TransitionKind.Fade, 0.6, 2.4);

string[] suspects = ["baker", "florist", "cat"];
Slide lineup = Lineup(null);
for (int i = 0; i < 3; i++)
{
    VectorShape bubble = Draw(lineup, Box(110 + (i * 360), 60, 340, 130), "M40 0 L300 0 Q340 0 340 40 L340 60 Q340 100 300 100 L200 100 L170 130 L150 100 L40 100 Q0 100 0 60 L0 40 Q0 0 40 0 Z", Solid("FFF8F0"));
    VectorShape words = Text(lineup, Box(110 + (i * 360), 76, 340, 70), "Not me.", 52, "3D0C11", alignment: ParagraphAlignment.Center);
    _ = Animate(lineup, bubble, AnimationPreset.Zoom, 0.5 + (i * 0.6), 0.25);
    _ = Animate(lineup, words, AnimationPreset.Zoom, 0.5 + (i * 0.6), 0.25);
}

Next(lineup, TransitionKind.Push, 0.6, 3.4, new SideDirectionOptions(SideDirection.Left));

// The log is text, one line of JSON for each change. The line that deletes something names the thief.
Slide paper = Blank(deck, "3D0C11");
_ = Rounded(paper, Box(60, 40, 1160, 720), 12, Solid("FFF8F0"));
double at = 0.5;
double y = 80;
string found = "";
foreach (string line in OperationLogJsonl.ToText(cake.OperationLog).Split('\n', StringSplitOptions.RemoveEmptyEntries))
{
    Console.WriteLine(line);
    VectorShape typed = Text(paper, Box(100, y, 1080, 190), line, 28, "3D0C11", "JetBrains Mono");
    _ = Animate(paper, typed, AnimationPreset.Appear, at, 0.01, options: new EffectOptions { TextIteration = new TextIteration(IterationUnit.Letter, false, TimeValue.FromTimeSpan(TimeSpan.FromSeconds(0.005))) });
    at += 1.2;
    if (line.Contains("deleteElement", StringComparison.Ordinal))
    {
        found = OperationLogJsonl.Parse(line)[0].Actor!;
        VectorShape red = Rounded(paper, Box(84, y - 10, 1112, 190), 12, Solid("D00000"));
        _ = Animate(paper, red, AnimationPreset.Fade, at + 0.3, 0.3);
        _ = Animate(paper, Text(paper, Box(100, y, 1080, 190), line, 28, "FFFFFF", "JetBrains Mono"), AnimationPreset.Fade, at + 0.3, 0.3);
    }

    y += 206;
}

Next(paper, TransitionKind.Cover, 0.6, at + 2, new EightDirectionOptions(EightDirection.Up));

Slide caught = Lineup(found);
_ = Animate(caught, Text(caught, Box(0, 56, 1280, 110), $"It was the {found}.", 96, "FFC2D1", alignment: ParagraphAlignment.Center), AnimationPreset.Zoom, 2.1, 0.3);
Next(caught, TransitionKind.Pull, 0.6, 4.6, new EightDirectionOptions(EightDirection.Down));

// Undo takes back the last change. The cake is only the same when its text is the same, letter by letter.
_ = cake.History!.Undo();
bool same = DeckAsCodeExporter.ToSingleFile(cake).Json == before;
Slide again = deck.Slides.AddCopy(table);
MotionRoute home = new MotionPathBuilder().MoveTo(new SlidePoint(0.9, 0.55)).LineTo(new SlidePoint(0.25, 0.4)).LineTo(SlidePoint.Zero).End().Build();
foreach (string part in (string[])["slice 1", "cherry 1"])
{
    _ = Animate(again, again.Shapes.FindByName(part)[0], AnimationPreset.MotionUser, 0.9, 0.9, EffectClass.MotionRoute, new EffectOptions { Path = home });
}

_ = Text(again, Box(794, 170, 480, 50), "cake.History.Undo();", 34, "FFC2D1", "JetBrains Mono");
_ = Animate(again, Text(again, Box(790, 230, 490, 260), same ? "Same cake\nas before." : "Another\ncake.", 82, "FFFFFF"), AnimationPreset.Fade, 1.8, 0.4);
Next(again, TransitionKind.Fade, 0.6, 5);

deck.Save("who-ate-the-cake.pptx");

string Ref(string name) => ElementRef.Of(table.Shapes.FindByName(name)[0]).ToString();

void Do(string who, string operation) => _ = new OperationEngine(OperationRegistry.Core).ApplyJson(cake, $$"""{"ops":[{{operation}}]}""", null, who);

static VectorShape Spotlight(Slide slide, double x, double y, double size)
{
    VectorShape light = Shape(slide, PresetShape.Ellipse, Box(x - (size / 2), y - (size / 2), size, size), Solid("FFE9B8", 0.45));
    light.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Pixels(size / 7)));
    return light;
}

// The three suspects. With a name, the light looks for that one.
Slide Lineup(string? thief)
{
    // Hat, hair, ears and whiskers: whose, in front of the head or not, path, place, color, and the width of a line or 0 for a filled shape.
    (int Who, bool Front, string Path, double X, double Y, double Width, double Height, string Color, double Pen)[] looks =
    [
        (0, false, "M34 124 L34 76 C-14 66 0 10 48 18 C66 -10 112 -8 128 18 C176 10 190 66 142 76 L142 124 Z", -88, 206, 176, 130, "FFFFFF", 0),
        (1, false, "M0 95 A92 95 0 1 1 184 95 A92 95 0 1 1 0 95 Z", -92, 276, 184, 190, "20070A", 0),
        (2, false, "M8 110 L14 4 L78 60 Z M172 110 L166 4 L102 60 Z", -90, 262, 180, 120, "FF9F1C", 0),
        (2, false, "M10 200 Q130 200 110 110 Q90 40 140 20", 40, 440, 160, 220, "FF9F1C", 26),
        (0, true, "M50 6 Q80 -8 98 18 Q74 40 50 20 Q26 40 2 18 Q20 -8 50 6 Z", -50, 398, 100, 34, "6B3A1E", 0),
        (2, true, "M80 12 L4 2 M80 24 L4 34 M140 12 L216 2 M140 24 L216 34 M110 10 L110 24 Q98 38 88 26 M110 24 Q122 38 132 26", -110, 390, 220, 50, "20070A", 4),
        (1, true, "M2 2 Q24 26 46 2", -24, 408, 48, 20, "20070A", 5),
        (1, true, "M47 44 a19 19 0 1 0 38 0 a19 19 0 1 0 -38 0 Z M32 65 a19 19 0 1 0 38 0 a19 19 0 1 0 -38 0 Z M7 57 a19 19 0 1 0 38 0 a19 19 0 1 0 -38 0 Z M7 31 a19 19 0 1 0 38 0 a19 19 0 1 0 -38 0 Z M32 23 a19 19 0 1 0 38 0 a19 19 0 1 0 -38 0 Z", 14, 252, 88, 88, "FF5DA2", 0),
    ];

    Slide slide = Blank(deck, "3D0C11");
    for (int i = 0; i < 5; i++)
    {
        _ = Shape(slide, PresetShape.Rectangle, Box(0, 230 + (i * 90), 1280, 5), Solid("6B1D28"));
    }

    if (thief is not null)
    {
        _ = Move(slide, Spotlight(slide, 280, 440, 640), 0.4, 1.6, (720, 0), (180, 0), (Array.IndexOf(suspects, thief) * 360, 0));
    }

    _ = Shape(slide, PresetShape.Rectangle, Box(0, 636, 1280, 84), Solid("20070A"));
    for (int i = 0; i < 3; i++)
    {
        double x = 280 + (i * 360);
        string skin = ((string[])["F2C49B", "A9683A", "FF9F1C"])[i];
        Look(front: false);
        _ = Draw(slide, Box(x - 92, 440, 184, 196), "M0 196 L0 80 Q0 0 80 0 L104 0 Q184 0 184 80 L184 196 Z", Solid(((string[])["FFF8F0", "2EC4B6", "FF9F1C"])[i]));
        _ = Shape(slide, PresetShape.Ellipse, Box(x - 78, 300, 156, 156), Solid(skin));
        foreach (int side in (int[])[-1, 1])
        {
            _ = Shape(slide, PresetShape.Ellipse, Box(x + (side * 32) - 20, 346, 40, 44), Solid("FFFFFF"));
            _ = Move(slide, Shape(slide, PresetShape.Ellipse, Box(x + (side * 32) - 18, 358, 18, 20), Solid("20070A")), 0.7 + (i * 0.6), 0.9, (16, 0), (16, 0), (0, 0));
        }

        Look(front: true);
        _ = Text(slide, Box(x - 180, 652, 360, 54), suspects[i], 36, "FFC2D1", "JetBrains Mono", ParagraphAlignment.Center);
        if (suspects[i] == thief)
        {
            // Crumbs.
            foreach ((double dx, double dy, double size) in ((double, double, double)[])[(-50, 408, 20), (-34, 426, 26), (22, 426, 24), (42, 404, 18), (-60, 480, 22), (30, 500, 26)])
            {
                _ = Animate(slide, Shape(slide, PresetShape.Ellipse, Box(x + dx, dy, size, size), Solid("FF8FAB")), AnimationPreset.Zoom, 2, 0.2);
            }
        }
        else if (thief is not null)
        {
            _ = Animate(slide, Shape(slide, PresetShape.Rectangle, Box(x - 180, 190, 360, 446), Solid("3D0C11", 0.7)), AnimationPreset.Fade, 2, 0.3);
        }

        void Look(bool front)
        {
            foreach (var part in looks.Where(look => look.Who == i && look.Front == front))
            {
                _ = Draw(slide, Box(x + part.X, part.Y, part.Width, part.Height), part.Path, part.Pen > 0 ? Fill.None : Solid(part.Color), part.Pen > 0 ? Line(part.Color, part.Pen) : null);
            }
        }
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}

// A clock that has stopped, so that the log is the same each time.
internal sealed class Night : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 31, 3, 12, 0, TimeSpan.Zero);
}
