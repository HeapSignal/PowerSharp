using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Diffing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// Ben paints his copy of Ann's picture. Add ["Roof"] = "2D7DFF", and the roof gets a ring too. Or the "Tree", or the "Wall".
var paint = new Dictionary<string, string> { ["Door"] = "FF5FA2" };

// Ann draws a house. Then both open the same file.
using var first = Presentation.Create();
House(Blank(first, "FFFFFF"));
using var file = new MemoryStream();
first.Save(file, DocumentFormat.Pptx);
using var ann = Presentation.Load(new MemoryStream(file.ToArray()));
using var ben = Presentation.Load(new MemoryStream(file.ToArray()));

// What Ben does to his copy.
Slide copy = ben.Slides[0];
foreach ((string name, string color) in paint)
{
    ((VectorShape)copy.Shapes.FindByName(name)[0]).Format.Fill = Solid(color);
}

_ = copy.ReplaceText("7", "9");
_ = copy.Shapes.Shapes.Remove(copy.Shapes.FindByName("Cat")[0]);
Shape sun = copy.Shapes.FindByName("Sun")[0];
sun.Transform = sun.Transform! with { Offset = new Point2D(Pixels(344), Pixels(16)) };
Draw(copy, Box(196, 74, 90, 50), "M4 14 Q26 0 44 24 Q62 0 86 14", Fill.None, Line("2E282A", 7)).Name = "Bird";

// The comparison. A change knows the shape before and the shape after, and a removed one is only in the deck of Ann.
var found = new Dictionary<string, (Shape Shape, string What)>();
foreach (DiffChange change in Presentation.Diff(ann, ben).Changes)
{
    if ((ShapeOf(change.AfterRef, ben) ?? ShapeOf(change.BeforeRef, ann)) is { } shape)
    {
        string what = change switch
        {
            { Kind: not DiffChangeKind.Changed } => $"{change.Kind}".ToLowerInvariant(),
            { PropertyPath: "text" } => $"now {change.AfterValue}",
            { PropertyPath: "bounds.x" or "bounds.y" } => "moved",
            _ => $"other {change.PropertyPath}",
        };
        found[shape.Name] = (shape, $"{shape.Name}: {what}");
        Console.WriteLine($"{shape.Name}: {change.Kind} {change.PropertyPath} {change.BeforeValue} {change.AfterValue}");
    }
}

using var deck = Presentation.Create();
const int Seconds = 5;
Slide puzzle = Pictures($"Find {found.Count} differences. You have {Seconds} seconds.");
_ = Rounded(puzzle, Box(40, 650, 1200, 26), 13, Solid("F1DDB8"));
VectorShape bar = Rounded(puzzle, Box(40, 650, 1200, 26), 13, Solid("E4572E"));
_ = Animate(puzzle, bar, AnimationPreset.Wipe, 0.8, Seconds, EffectClass.Exit, subtype: AnimationVariant.Right);
Next(puzzle, TransitionKind.Fade, 0.4, Seconds + 1);

Slide answer = Pictures("Ben: \"I changed almost nothing.\"");
double time = 0.3;
double left = 40;
foreach ((Shape shape, string what) in found.Values)
{
    (Point2D place, Size2D size) = (shape.Transform!.Offset!.Value, shape.Transform.Extent!.Value);
    double round = Math.Max(size.Width.ToPixels(), size.Height.ToPixels()) + 36;
    double x = 660 + place.X.ToPixels() + (size.Width.ToPixels() / 2);
    double y = 130 + place.Y.ToPixels() + (size.Height.ToPixels() / 2);
    VectorShape ring = Shape(answer, PresetShape.Ellipse, Box(x - (round / 2), y - (round / 2), round, round), Fill.None, Line("E8112D", 9));
    _ = Animate(answer, ring, AnimationPreset.Wheel, time, 0.5);

    double width = (1200 - ((found.Count - 1) * 14.0)) / found.Count;
    VectorShape tag = Rounded(answer, Box(left, 630, width, 58), 29, Solid("E8112D"));
    VectorShape label = Text(answer, Box(left, 638, width, 42), what, 24, "FFFFFF", alignment: ParagraphAlignment.Center);
    _ = Animate(answer, tag, AnimationPreset.Fade, time + 0.2, 0.3);
    _ = Animate(answer, label, AnimationPreset.Fade, time + 0.2, 0.3);
    left += width + 14;
    time += 0.55;
}

Next(answer, TransitionKind.Cut, 0.01, time + 3.5);
deck.Save("spot-the-difference.pptx");

// The part of a deck that a change names can be a letter. The shape is somewhere above it.
static Shape? ShapeOf(ElementRef? place, Presentation deck)
{
    for (; place is not null; place = place.Parent)
    {
        if (place.Resolve(deck).Node is Shape shape)
        {
            return shape;
        }
    }

    return null;
}

// A slide with the shapes of both pictures.
Slide Pictures(string title)
{
    Slide slide = Blank(deck, "FFF4E0");
    _ = Text(slide, Box(34, 30, 1220, 80), title, 52, "2E282A");
    foreach ((Presentation picture, double x) in ((Presentation, double)[])[(ann, 40), (ben, 660)])
    {
        foreach (Shape shape in picture.Slides[0].Shapes.Shapes)
        {
            Point2D place = shape.Transform!.Offset!.Value;
            _ = slide.Shapes.Shapes.InsertCopy(slide.Shapes.Shapes.Count, shape, new Point2D(place.X + Pixels(x), place.Y + Pixels(130)));
        }
    }

    return slide;
}

static void House(Slide slide)
{
    Rounded(slide, Box(0, 0, 580, 460), 24, Solid("9ADCF0")).Name = "Sky";
    Shape(slide, PresetShape.Ellipse, Box(462, 26, 84, 84), Solid("FFC914")).Name = "Sun";
    Draw(slide, Box(30, 40, 150, 60), "M24 56 Q0 54 6 36 Q14 20 36 26 Q50 0 78 8 Q100 10 106 28 Q142 26 144 42 Q142 56 124 56 Z", Solid("FFFFFF")).Name = "Cloud";
    Draw(slide, Box(0, 340, 580, 120), "M0 30 Q160 0 320 20 T580 16 L580 96 Q580 120 556 120 L24 120 Q0 120 0 96 Z", Solid("7BC950")).Name = "Grass";
    Shape(slide, PresetShape.Rectangle, Box(376, 120, 40, 90), Solid("B23A48")).Name = "Chimney";
    Shape(slide, PresetShape.Rectangle, Box(150, 210, 290, 200), Solid("FFF4E0")).Name = "Wall";
    Shape(slide, PresetShape.Triangle, Box(112, 96, 366, 122), Solid("E4572E")).Name = "Roof";
    Shape(slide, PresetShape.Rectangle, Box(184, 254, 90, 84), Solid("BDEBFA"), Line("2E282A", 6)).Name = "Window";
    Rounded(slide, Box(318, 270, 84, 140), 8, Solid("17BEBB")).Name = "Door";
    Text(slide, Box(238, 210, 60, 46), "7", 30, "2E282A", alignment: ParagraphAlignment.Center).Name = "Number";
    Draw(slide, Box(476, 220, 90, 190), "M39 190 L39 120 Q0 116 4 70 Q8 0 45 0 Q82 0 86 70 Q90 116 51 120 L51 190 Z", Solid("2A9D5B")).Name = "Tree";
    Draw(slide, Box(36, 316, 100, 104), "M20 100 Q14 60 30 44 L26 14 L40 26 L54 26 L68 14 L64 44 Q80 60 72 88 Q88 84 80 60 L88 58 Q98 98 66 100 Z", Solid("2E282A")).Name = "Cat";
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, AnimationVariant subtype = AnimationVariant.None) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, subtype, kind), EffectTrigger.WithPrevious,
        new EffectOptions { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
