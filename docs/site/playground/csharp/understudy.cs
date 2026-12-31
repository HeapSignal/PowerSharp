using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// Who plays tonight? Put your own name on the wall.
const string Understudy = "Max Moon";
const string Star = "Nora Bell";

using var deck = Presentation.Create();
Slide wall = Blank(deck, "2B061E");
var names = new List<string>();

// The headline: letters in a gradient.
_ = Text(wall, Box(56, 34, 500, 50), "Tonight on stage", 32, "FFC145");
Name(Text(wall, Box(48, 74, 820, 190), Star, 158, "FFFFFF")).Fill = Gradient(90, "FFE29A", "FF7A5C", "FF2E63");

// The banner: all colors of the rainbow.
_ = Draw(wall, Box(0, 306, 840, 124), "M0 0 L840 0 L800 62 L840 124 L0 124 Z", Solid("FFF3E0"));
Name(Text(wall, Box(56, 314, 740, 110), Star, 92, "FFFFFF")).Fill = Gradient(0, "E4002B", "FF7A00", "1E9E4A", "0077D9", "7A2CC9", "E4002B");

// The door: a sign that glows.
_ = Rounded(wall, Box(912, 48, 312, 700), 14, Solid("7A1140"), Line("FFC145", 8));
_ = Shape(wall, PresetShape.Star5, Box(1002, 84, 132, 128), Solid("FFC145"));
_ = Rounded(wall, Box(940, 236, 256, 92), 16, Solid("1A0312"), Line("53F2E0", 4));
Name(Text(wall, Box(930, 250, 276, 66), Star, 46, "D9FFFA", alignment: ParagraphAlignment.Center)).Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("19D9C5").WithAlpha(Ratio.FromPercent(80)), Pixels(12)));
_ = Shape(wall, PresetShape.Ellipse, Box(944, 470, 34, 34), Solid("FFC145"));

// The ticket: a typewriter.
VectorShape ticket = Rounded(wall, Box(56, 480, 350, 170), 14, Solid("FFC145"));
VectorShape print = Text(wall, Box(56, 490, 350, 150), $"ADMIT ONE\n{Star}\nRow 7  Seat 12", 31, "2B061E", "JetBrains Mono", ParagraphAlignment.Center);
(ticket.Transform, print.Transform) = (ticket.Transform! with { Rotation = Angle.FromDegrees(-4) }, print.Transform! with { Rotation = Angle.FromDegrees(-4) });
names.Add(print.Name);

// The program: a cell of a table.
Table cast = wall.Shapes.Shapes.AddTable(3, 2, Box(460, 476, 400, 174));
foreach ((int row, string part, string actor) in ((int, string, string)[])[(0, "Queen", Star), (1, "Horse", "Ed and Lou"), (2, "Tree", "A tree")])
{
    Cell(cast[row, 0], part, "FF9EB8", false);
    Cell(cast[row, 1], actor, "FFFFFF", row == 0);
}

// The star is ill.
Slide ill = Blank(deck, "FFC145");
VectorShape face = Shape(ill, PresetShape.Star5, Box(130, 130, 460, 440), Solid("FFF3E0"));
VectorShape nose = Shape(ill, PresetShape.Ellipse, Box(326, 338, 68, 68), Solid("FF2E63"));
VectorShape eyes = Draw(ill, Box(270, 290, 180, 180), "M10 40 Q30 20 50 40 M130 40 Q150 20 170 40 M60 150 Q90 126 120 150", Fill.None, Line("2B061E", 9));
foreach (VectorShape part in (VectorShape[])[face, nose, eyes])
{
    Forever(Move(ill, part, 0.6, 0.12, (0, 0), (7, -5)));
}

_ = Text(ill, Box(640, 210, 600, 300), $"{Star.Split(' ')[0]} has\na cold.", 124, "2B061E");
Next(ill, TransitionKind.Push, 0.5, 2.4);

// The curtain closes, and opens again.
Slide curtain = Blank(deck, "C2183F");
for (int i = 0; i < 16; i++)
{
    _ = Shape(curtain, PresetShape.Rectangle, Box(i * 80, 0, 81, 720), Gradient(0, "7E0A28", "D9264F", "7E0A28"));
}

_ = Shape(curtain, PresetShape.Rectangle, Box(0, 690, 1280, 30), Solid("FFC145"));
Next(curtain, TransitionKind.Split, 1, 1.3, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In));

// The same wall with the other name. The one line of code is this one:
Slide again = deck.Slides.AddCopy(wall);
TextReplaceResult result = again.ReplaceText(Star, Understudy);

for (int i = 0; i < names.Count; i++)
{
    Shape name = again.Shapes.FindByName(names[i])[0];
    Animate(again, name, AnimationPreset.GrowShrink, 1.4 + (i * 0.25), 0.25, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(112) }).Timing.AutoReverse = true;
}

_ = Text(wall, Box(936, 540, 270, 140), "Sold out.\nBring roses.", 40, "FFC145");
VectorShape sum = Text(again, Box(936, 516, 280, 180), $"{result.Replaced} names,\n1 line\nof code.", 44, "FFC145");
_ = Animate(again, sum, AnimationPreset.Fade, 2.8, 0.5);
Next(wall, TransitionKind.Fade, 0.5, 3);
Next(again, TransitionKind.Split, 1, 6.5, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out));
deck.Save("understudy.pptx");

// The look of the text in a box, to change it.
RunProperties Name(VectorShape box)
{
    names.Add(box.Name);
    box.TextBody!.Properties.Wrap = TextWrapping.None;
    return box.TextBody.Paragraphs[0].Runs.First().Properties;
}

static void Cell(TableCell cell, string text, string color, bool star)
{
    cell.EnsureTextBody().SetText(text);
    cell.Format.Fill = Solid(star ? "FF2E63" : "471033");
    cell.Format.Anchor = TextAnchor.Center;
    RunProperties look = cell.TextBody!.Paragraphs[0].Runs.First().Properties;
    (look.Size, look.Bold, look.Italic, look.Fill, look.Latin) = (Pixels(28), star, star, Solid(star ? "FFFFFF" : color), new TextFont("Archivo"));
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
