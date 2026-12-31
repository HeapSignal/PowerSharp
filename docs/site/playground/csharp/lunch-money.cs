using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// The list on the fridge. Put your own lunch in, and wait too long.
string today = """
    Food,Owner,Days
    Sandwich,Ana,1
    Yogurt,Ben,12
    Soup,Nobody,94
    Salad,Chris,3
    Half a pizza,Dana,9
    """;

using var deck = Presentation.Create();
Slide closed = Kitchen();
_ = Rounded(closed, Box(640, 40, 560, 640), 40, Gradient(0, "D3FBF1", "A6E9DA"));
_ = Shape(closed, PresetShape.Rectangle, Box(640, 500, 560, 6), Solid("5FBFAC"));
_ = Draw(closed, Box(660, 400, 20, 240), "M10 20 V80 M10 126 V210", Fill.None, Line("3D8F7F", 18));
Shape(closed, PresetShape.Rectangle, Box(704, 80, 456, 384), Solid("FFFFFF")).Format.Effects = Shadow("1C4F45", 0.35, 18, 6);

// Commas are enough. A file of Excel works in the same way, with Workbook.Open.
int rows = today.Trim().Split('\n').Length;
var hanging = new WorkbookTableImportOptions { Bounds = Box(720, 104, 424, 340), RecordProvenance = true };
Table list = WorkbookImporter.ImportTable(closed.Shapes.Shapes, Workbook.FromCsv(new StringReader(today)), $"Sheet1!A1:C{rows}", hanging).Table;
foreach (TableCell cell in list.Rows.SelectMany(row => row.Cells))
{
    cell.Format.BorderBottom = Line(cell.RowIndex == 0 ? "6C4AB6" : "DCD3F2", 3);
    foreach (Run run in cell.TextBody!.Paragraphs.SelectMany(line => line.Runs))
    {
        (run.Properties.Size, run.Properties.Bold, run.Properties.Fill, run.Properties.Latin) = (Pixels(27), cell.RowIndex == 0, Solid(cell.RowIndex == 0 ? "6C4AB6" : "2B1B52"), new TextFont("Archivo"));
    }
}

(list.Columns[0].Width, list.Columns[1].Width, list.Columns[2].Width) = (Pixels(196), Pixels(138), Pixels(90));
foreach (TableRow row in list.Rows)
{
    row.Height = Pixels(340.0 / rows);
}

_ = Shape(closed, PresetShape.Ellipse, Box(716, 68, 30, 30), Solid("FF5D73"));
_ = Shape(closed, PresetShape.Ellipse, Box(1120, 68, 30, 30), Solid("FF5D73"));
Slide open = Kitchen();
Slide morning = deck.Slides.AddCopy(closed);
Say(closed, "The office\nfridge", "It starts as a list with commas.");
Say(open, "Every row\nis a lunch", "Green is not a good sign.");
Say(morning, "The next\nmorning", "The table has read the list again.");

// Something in there does not smell good.
VectorShape smell = Draw(closed, Box(560, 470, 70, 130), "M56 10 Q36 20 50 36 Q64 50 44 64 M56 50 Q30 64 40 82 Q50 98 26 114 M60 100 Q40 110 48 126", Fill.None, Line("9BD14B", 7));
Forever(Move(closed, smell, 0, 0.8, (-16, -20)));
Next(closed, TransitionKind.Fade, 0.6, 3.6);

// Inside, each row of the table is a box. After three days it is green, and after a month it is somebody.
_ = Rounded(open, Box(640, 40, 560, 640), 40, Gradient(0, "A6E9DA", "7CCDBB"));
_ = Rounded(open, Box(666, 66, 508, 588), 22, Solid("FFFBE6"));
(string Food, int Days)[] lunches = [.. Enumerable.Range(1, rows - 1).Select(row => (Cell(row, 0), int.Parse(Cell(row, 2))))];
foreach (double y in (double[])[256, 452, 648])
{
    _ = Shape(open, PresetShape.Rectangle, Box(666, y, 508, 6), Solid("C9E8DF"));
}

foreach ((int i, (string food, int days)) in lunches.Index().Take(6))
{
    ShapeGroup lunch = Lunch(open, 694 + (i % 2 * 236), 86 + (i / 2 * 196), food, days);
    _ = Animate(open, lunch, AnimationPreset.Zoom, 0.7 + (i * 0.3), 0.35);
    if (days > 30)
    {
        Leave(lunch);
    }
}

Next(open, TransitionKind.Cover, 0.6, 8.5);

// The next morning the table reads the new list. It keeps its look.
(string oldest, int age) = lunches.MaxBy(lunch => lunch.Days);
int changed = Array.IndexOf(lunches, (oldest, age)) + 1;
string tomorrow = today.Replace($"{oldest},{Cell(changed, 1)},{age}", $"{oldest},Itself,{age + 1}");
Table copy = morning.Shapes.Shapes.OfType<Table>().First();
_ = WorkbookImporter.Refresh(copy, Workbook.FromCsv(new StringReader(tomorrow)));
foreach (TableCell cell in copy.Rows[changed].Cells)
{
    cell.Format.Fill = Solid("FFE66D");
}

ShapeGroup colleague = Lunch(morning, 190, 460, oldest, age);
VectorShape tie = Draw(morning, Box(282, 596, 28, 70), "M4 0 H24 L18 14 L26 52 L14 68 L2 52 L10 14 Z", Solid("FF5D73"));
_ = Animate(morning, colleague, AnimationPreset.Bounce, 0.3, 1);
_ = Animate(morning, tie, AnimationPreset.Zoom, 1.5, 0.3);
Next(morning, TransitionKind.Cover, 0.6, 6);

deck.Save("lunch-money.pptx");

string Cell(int row, int column) => list[row, column].TextBody!.GetPlainText();

Slide Kitchen()
{
    Slide slide = Blank(deck, "6C4AB6");
    _ = Shape(slide, PresetShape.Rectangle, Box(0, 620, 1280, 100), Solid("4A2F8A"));
    return slide;
}

static void Say(Slide slide, string title, string text)
{
    _ = Text(slide, Box(64, 70, 540, 200), title, 76, "FFFFFF");
    _ = Text(slide, Box(68, 262, 520, 60), text, 30, "D9C9FF");
}

static ShapeGroup Lunch(Slide slide, double x, double y, string food, int days)
{
    string color = days > 30 ? "7BB661" : days > 3 ? "C9C46A" : "FF9F5A";
    Rect2D place = Box(x, y, 212, 200);
    List<Shape> parts = [Rounded(slide, Box(x + 6, y + 64, 200, 104), 18, Solid(color)), Rounded(slide, Box(x, y + 50, 212, 26), 12, Solid("8C6BD8")), Text(slide, Box(x + 6, y + 94, 200, 50), food, 27, "2B1B52", alignment: ParagraphAlignment.Center)];
    if (days > 3)
    {
        parts.Add(Draw(slide, place, "M50 40 Q36 28 50 16 Q64 6 50 -6 M106 40 Q92 28 106 16 Q120 6 106 -6 M162 40 Q148 28 162 16 Q176 6 162 -6", Fill.None, Line("9BB04C", 6)));
    }

    if (days > 30)
    {
        parts.Add(Draw(slide, place, "M60 166 V192 H76 M150 166 V192 H166", Fill.None, Line("2B1B52", 8)));
        foreach ((double middle, double size, string part) in ((double, double, string)[])[(70, 48, "FFFFFF"), (142, 48, "FFFFFF"), (70, 22, "14110F"), (142, 22, "14110F")])
        {
            parts.Add(Shape(slide, PresetShape.Ellipse, Box(x + middle - (size / 2), y + 40 - (size / 2), size, size), Solid(part)));
        }
    }

    return slide.Shapes.Group(parts);
}

// It wakes up, walks out of the fridge and says who it is.
void Leave(ShapeGroup lunch)
{
    (double x, double y) = (lunch.GetSlideBounds().Left.ToPixels(), lunch.GetSlideBounds().Top.ToPixels());
    (double X, double Y)[] steps = [.. Enumerable.Range(1, 14).Select(step => ((150 - x) * step / 14, (440 - y) * Math.Min(1, step / 5.0) - (step % 2 * 24)))];
    _ = Move(open, lunch, 3, 3, steps);
    VectorShape bubble = Shape(open, PresetShape.WedgeRoundRectangleCallout, Box(150, 350, 330, 84), Solid("FFFFFF"));
    VectorShape words = Text(open, Box(150, 364, 330, 50), "I work here now.", 34, "2B1B52", alignment: ParagraphAlignment.Center);
    _ = Animate(open, bubble, AnimationPreset.Zoom, 6.2, 0.3);
    _ = Animate(open, words, AnimationPreset.Zoom, 6.2, 0.3);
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
