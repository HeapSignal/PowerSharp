using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Themes;
using PowerSharp.Transitions;

// Everything on these slides is SmartArt: a tree of words and the name of a layout. Write the report of your own pet.
using var deck = Presentation.Create();

Slide team = Page("Our team", SmartArtLayout.OrganizationChart, "3D5A80", 30, new SmartArtNodeSpec("The cat",
    [new SmartArtNodeSpec("Can opener"), new SmartArtNodeSpec("Door opener"), new SmartArtNodeSpec("Warm lap"), new SmartArtNodeSpec("Dog (intern)")]));
Slide day = Page("Our working day", SmartArtLayout.BasicCycle, "E07A5F", 26, [.. Words("Sleep", "Eat", "Stare at wall", "Meow")]);
Slide values = Page("Our values", SmartArtLayout.BasicPyramid, "5B9E7E", 38, [.. Words("Me", "Boxes", "Sun spot", "Everyone else")]);
Slide plan = Page("Our strategy", SmartArtLayout.BasicProcess, "E08E1B", 38, [.. Words("See glass", "Touch glass", "No glass")]);

// On the last slide the cat follows the strategy: three nudges, and the diagram tips and falls.
Shape diagram = plan.Shapes.Shapes.OfType<DiagramShape>().Single();
VectorShape paw = Draw(plan, Box(1020, 570, 300, 330), "M40 40 L250 320", Fill.None, Line("1D1D24", 60));
double x = 0;
for (int nudge = 0; nudge < 3; nudge++)
{
    double start = 1.8 + (nudge * 0.95);
    _ = MoveFrom(plan, paw, start, 0.25, (0, 0), (x - 90, -170));
    _ = MoveFrom(plan, paw, start + 0.25, 0.2, (x - 90, -170), (x - 130, -170));
    _ = MoveFrom(plan, diagram, start + 0.25, 0.2, (x, 0), (x - 40, 0));
    x -= 40;
    _ = MoveFrom(plan, paw, start + 0.5, 0.3, (x - 90, -170), (0, 0));
}

AnimationEffect tip = Animate(plan, diagram, AnimationPreset.Spin, 4.4, 1.4, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(-75) });
AnimationEffect fall = MoveFrom(plan, diagram, 4.6, 1.2, (x, 0), (x - 250, 1000));
(tip.Timing.Decelerate, tip.Timing.Accelerate, fall.Timing.Decelerate, fall.Timing.Accelerate) = (Ratio.Zero, Ratio.One, Ratio.Zero, Ratio.One);
_ = Animate(plan, Text(plan, Box(72, 300, 1000, 120), "Any questions?", 104, "1D1D24"), AnimationPreset.Fade, 6, 0.5);
plan.GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(9.5);

deck.Save("cats-annual-report.pptx");

static IEnumerable<SmartArtNodeSpec> Words(params string[] words) => words.Select(word => new SmartArtNodeSpec(word));

Slide Page(string title, SmartArtLayout layout, string color, double size, params SmartArtNodeSpec[] nodes)
{
    Slide slide = Blank(deck, "FFF6E9");
    Next(slide, TransitionKind.Push, 0.6, 3.4, new SideDirectionOptions(SideDirection.Left));
    _ = Text(slide, Box(66, 40, 900, 100), title, 80, "1D1D24");

    // The diagram takes its colors from the theme of the slide.
    slide.ThemeOverride = new ThemeOverride();
    slide.ThemeOverride.InitializeFromInherited(ThemeComponents.Colors);
    slide.ThemeOverride.Colors!.Accent1 = ColorSpec.FromHex(color);
    DiagramShape frame = slide.Shapes.Shapes.AddSmartArt(Box(60, 160, 880, 520), layout, new SmartArtCreateOptions { Nodes = nodes });
    foreach (SmartArtItem node in frame.Diagram.GetAllNodes())
    {
        foreach (Run run in node.Text.Paragraphs.SelectMany(line => line.Runs))
        {
            (run.Properties.Size, run.Properties.Bold, run.Properties.Latin) = (Pixels(size), true, new TextFont("Archivo"));
        }
    }

    _ = Animate(slide, frame, AnimationPreset.Zoom, 0.2, 0.6);
    Cat(slide);
    return slide;
}

// The cat sits in the corner. The tail turns around the middle of its frame, and its eyes close now and then.
static void Cat(Slide slide)
{
    VectorShape tail = Draw(slide, Box(950, 420, 440, 440), "M220 220 C300 230 330 170 300 110 C290 90 300 70 320 66", Fill.None, Line("1D1D24", 26));
    Forever(Animate(slide, tail, AnimationPreset.Spin, 0, 1.1, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(-26) }));
    _ = Draw(slide, Box(990, 420, 220, 300), "M40 300 C10 200 40 150 60 130 C30 100 34 60 40 10 L80 44 C96 38 124 38 140 44 L180 10 C186 60 190 100 160 130 C180 150 210 200 180 300 Z", Solid("1D1D24"));
    foreach (double left in (double[])[1036, 1094])
    {
        VectorShape eye = Shape(slide, PresetShape.Ellipse, Box(left, 490, 30, 26), Solid("F9E04C"));
        _ = Shape(slide, PresetShape.Ellipse, Box(left + 10, 491, 9, 24), Solid("1D1D24"));
    }

    _ = Draw(slide, Box(1088, 520, 24, 14), "M0 0 L24 0 L12 14 Z", Solid("F2A6B3"));
}

static AnimationEffect MoveFrom(Slide slide, Shape shape, double start, double seconds, (double X, double Y) from, (double X, double Y) to) =>
    Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions
    {
        Path = new MotionPathBuilder().MoveTo(new SlidePoint(from.X / 1280, from.Y / 720)).LineTo(new SlidePoint(to.X / 1280, to.Y / 720)).End().Build(),
    });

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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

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
