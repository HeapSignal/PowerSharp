using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// The keeper asks, the diver answers. Change a line, and change the story.
string[] questions = ["Is it dark down there?", "Are you lonely?", "Do the fish talk?", "Will you come up?"];
string[] answers = ["No.", "Also no.", "Only on Tuesdays.", "Yes. Leave the light on."];

// Two decks. Each has a design of its own, on its master.
using Presentation tower = Presentation.Create();
Lighthouse(tower.Masters[0]);
foreach (string question in questions)
{
    Slide slide = Page(tower, question, 80, "FFF4D6");
    VectorShape beam = Draw(slide, Box(70, -955, 2200, 2200), "M1100 1092 L-500 900 L-500 1300 L1100 1108 Z", Solid("FFE08A", 0.3));
    beam.Transform = beam.Transform! with { Rotation = Angle.FromDegrees(-8) };
    Forever(Animate(slide, beam, AnimationPreset.Spin, 0, 2.4, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(20) }));
}

using Presentation sea = Presentation.Create();
Diver(sea.Masters[0]);
foreach (string answer in answers)
{
    Slide slide = Page(sea, answer, 600, "FFF1E8");
    for (int i = 0; i < 6; i++)
    {
        VectorShape bubble = Shape(slide, PresetShape.Ellipse, Box(420 + (i % 3 * 34), 300 - (i * 46), 14 + (i % 3 * 8), 14 + (i % 3 * 8)), Fill.None, Line("9FE3DC", 3));
        Forever(Move(slide, bubble, i * 0.3, 2.2, (20, -160), (0, -400)), back: false);
    }
}

// Alone, the second deck makes little sense.
Slide merge = Blank(sea, "04474A");
_ = Shape(merge, PresetShape.Rectangle, Box(0, 0, 640, 720), Solid("0B1D3A"));
_ = Shape(merge, PresetShape.Rectangle, Box(640, 0, 640, 720), Solid("FF7F6B"));
_ = Text(merge, Box(0, 280, 624, 160), "Now", 112, "FFE08A", alignment: ParagraphAlignment.Right);
_ = Text(merge, Box(640, 280, 640, 160), "merge.", 112, "04383B");
Next(merge, TransitionKind.Split, 0.7, 1.9, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In));

// So a question comes before each answer. An imported slide brings its master with it, and keeps its look.
var keep = new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting };
for (int i = 0; i < questions.Length; i++)
{
    Slide question = sea.Importer.ImportSlides(tower, [tower.Slides[i]], sea.Slides.Count, keep).Slides[0];
    Slide answer = sea.Slides.AddCopy(sea.Slides[i]);

    // The light is above and the diver is below, so the slides go up and down.
    Next(question, TransitionKind.Push, 0.7, 2.6, new SideDirectionOptions(SideDirection.Down));
    Next(answer, TransitionKind.Push, 0.7, i == questions.Length - 1 ? 4 : 2.4, new SideDirectionOptions(SideDirection.Up));
}

Console.WriteLine($"{sea.Slides.Count} slides, {sea.Masters.Count} masters");
sea.Save("half-a-conversation.pptx");

static Slide Page(Presentation deck, string line, double x, string color)
{
    Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
    VectorShape text = Text(slide, Box(x, 180, 630, 360), line, line.Length < 10 ? 140 : 96, color);
    text.TextBody!.Properties.Anchor = TextAnchor.Center;
    _ = Animate(slide, text, AnimationPreset.Fade, 0.5, 0.4);
    Next(slide, TransitionKind.Fade, 0.4, 1.9);
    return slide;
}

static void Lighthouse(SlideMaster page)
{
    page.Background.SetFill(Gradient(90, "0B1D3A", "1C3B6B"));
    _ = Paint(page, "M0 640 Q80 610 160 640 T320 640 T480 640 T640 640 T800 640 L800 720 L0 720 Z", "0E8C86");
    _ = Paint(page, "M1118 620 L1138 190 L1202 190 L1222 620 Z", "FFF4D6");
    _ = Paint(page, "M1126 440 L1130 350 L1210 350 L1214 440 Z M1119 590 L1123 510 L1217 510 L1221 590 Z M1120 176 L1220 176 L1220 192 L1120 192 Z M1130 108 L1170 66 L1210 108 Z", "E4572E");
    _ = Paint(page, "M1140 108 L1200 108 L1200 176 L1140 176 Z", "FFE08A");
    _ = Paint(page, "M560 720 Q640 640 760 640 Q1000 600 1280 610 L1280 720 Z", "07132A");
    _ = Paint(page, "M760 690 Q770 540 880 520 L980 520 Q1090 540 1100 690 Z", "FFC93C");
    _ = Paint(page, "M842 380 L1018 380 Q1020 520 930 520 Q840 520 842 380 Z", "F1C9A5");
    _ = Paint(page, "M836 430 Q880 450 930 432 Q980 450 1024 430 Q1040 590 930 610 Q820 590 836 430 Z", "FFFFFF");
    _ = Paint(page, "M888 398 A9 10 0 1 0 906 398 A9 10 0 1 0 888 398 Z M954 398 A9 10 0 1 0 972 398 A9 10 0 1 0 954 398 Z M900 478 Q930 500 960 478 Q930 488 900 478 Z", "0B1D3A");
    _ = Paint(page, "M850 372 Q850 270 930 270 Q1010 270 1010 372 Q1080 380 1090 410 Q930 340 770 410 Q780 380 850 372 Z", "F5B21B");
}

static void Diver(SlideMaster page)
{
    page.Background.SetFill(Gradient(90, "0E8C86", "04474A", "022B2D"));
    _ = Paint(page, "M0 660 Q200 600 420 650 T860 650 T1280 640 L1280 720 L0 720 Z", "02383A");
    _ = Paint(page, "M1130 690 Q1100 600 1130 520 M1130 620 Q1170 590 1166 540 M1190 700 Q1230 620 1200 560", "FF7F6B", 16);
    _ = Paint(page, "M300 220 C360 140 240 90 300 0", "FFD9CF", 14);
    _ = Paint(page, "M90 720 Q100 560 220 530 L380 530 Q500 560 510 720 Z", "E4604C");
    _ = Paint(page, "M170 500 L430 500 L450 552 L150 552 Z", "FFC9A8");
    _ = Paint(page, "M150 360 A150 150 0 1 1 450 360 A150 150 0 1 1 150 360 Z", "FF7F6B");
    _ = Paint(page, "M194 366 A106 106 0 1 1 406 366 A106 106 0 1 1 194 366 Z", "FFC9A8");
    _ = Paint(page, "M214 366 A86 86 0 1 1 386 366 A86 86 0 1 1 214 366 Z", "03353A");
    _ = Paint(page, "M258 356 A11 13 0 1 0 280 356 A11 13 0 1 0 258 356 Z M320 356 A11 13 0 1 0 342 356 A11 13 0 1 0 320 356 Z M274 396 Q300 418 326 396 Q300 406 274 396 Z", "FFFFFF");
}

// A shape from the path data of SVG, with a fill, or with a line when it has a width.
static VectorShape Paint(SlideMaster page, string path, string color, double width = 0)
{
    VectorShape shape = page.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    shape.Format.Fill = width > 0 ? Fill.None : Solid(color);
    shape.Format.Line = width > 0 ? Line(color, width) : new LineProperties { Fill = Fill.None };
    return shape;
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
