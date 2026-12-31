using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;
using PowerSharp.Transitions;

// Who invites? Give the robot another color, or make a host of your own.
ThemeOverride grandmother = Host("FFF1E6", "6D6875", "E5989B", "FFCDB2", "Archivo");
ThemeOverride vampire = Host("0B0709", "D9C5B2", "9B0A1E", "3A0A12", "Archivo");
ThemeOverride robot = Host("0A0F0D", "39FF88", "39FF88", "123D26", "JetBrains Mono");

// The invitation is made once. It says "the first accent" and "the font for headings", and no color and no font by name.
using var deck = Presentation.Create();
Slide first = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
first.Background.SetFill(Paint(ThemeColorName.Background1));
_ = Shape(first, PresetShape.Ellipse, Box(775, 150, 400, 400), Paint(ThemeColorName.Accent1));
_ = Shape(first, PresetShape.Ellipse, Box(835, 210, 280, 280), Paint(ThemeColorName.Background2));
_ = Draw(first, Box(684, 180, 60, 350), "M4 0 H12 V90 H24 V0 H34 V90 H46 V0 H54 V110 Q54 140 38 146 V340 Q29 356 20 340 V146 Q4 140 4 110 Z", Paint(ThemeColorName.Text1));
_ = Draw(first, Box(1202, 180, 40, 350), "M8 0 Q40 20 36 170 H24 V340 Q16 356 8 340 Z", Paint(ThemeColorName.Text1));
VectorShape text = Text(first, Box(64, 170, 640, 400), "Dinner at eight.\nBring a chair.\nDo not be late.", 62, "000000");
foreach (Run run in text.TextBody!.Paragraphs.SelectMany(line => line.Runs))
{
    run.Properties.Fill = Paint(ThemeColorName.Text1);
    run.Properties.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
}

Slide[] slides = [first, deck.Slides.AddCopy(first), deck.Slides.AddCopy(first)];

// One line for each host.
slides[0].ThemeOverride = grandmother;
slides[1].ThemeOverride = vampire;
slides[2].ThemeOverride = robot;

// What each of them puts on the table is in the colors of the theme too.
var random = new Random(5);
string doily = "M60 290 a230 230 0 1 0 460 0 a230 230 0 1 0 -460 0 Z " + string.Concat(Enumerable.Range(0, 28).Select(i => $"M{262 + (232 * Math.Cos(i * Math.PI / 14)):0.#} {290 + (232 * Math.Sin(i * Math.PI / 14)):0.#} a28 28 0 1 0 56 0 a28 28 0 1 0 -56 0 Z "));
foreach ((double x, double y) in ((double, double)[])[(685, 60), (-250, 430), (330, -430)])
{
    VectorShape lace = Draw(slides[0], Box(x, y, 580, 580), doily, Paint(ThemeColorName.Accent1, 0.35));
    slides[0].Shapes.Shapes.SendToBack(lace);
    Forever(Animate(slides[0], lace, AnimationPreset.Spin, 0, 24, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(360) }), back: false);
}

for (int i = 0; i < 9; i++)
{
    // They fly in circles and come back.
    VectorShape bat = Draw(slides[1], Box(60 + (i * 130), i % 2 == 0 ? 40 + random.Next(90) : 560 + random.Next(90), 140, 60), "M70 20 L76 8 L80 20 Q100 0 138 6 Q122 22 124 40 Q108 32 100 44 Q86 36 70 58 Q54 36 40 44 Q32 32 16 40 Q18 22 2 6 Q40 0 60 20 L64 8 Z", Paint(ThemeColorName.Accent1));
    double side = i < 4 ? 1.6 : -1.6;
    MotionRoute path = MotionPathBuilder.Bezier(SlidePoint.Zero, new SlidePoint(side, -0.7), new SlidePoint(side * (0.2 + random.NextDouble()), 1.1), SlidePoint.Zero);
    Forever(Animate(slides[1], bat, AnimationPreset.MotionUser, 0, 2.6 + random.NextDouble(), EffectClass.MotionRoute, new EffectOptions { Path = path }), back: false);
    Forever(Animate(slides[1], bat, AnimationPreset.Spin, 0, 0.12, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(24) }));
}

for (int i = 0; i < 32; i++)
{
    double height = random.Next(20, 110);
    VectorShape bar = Shape(slides[2], PresetShape.Rectangle, Box(i * 40, 720 - height, 30, 200), Paint(ThemeColorName.Accent1, 0.35 + (random.NextDouble() * 0.6)));
    Forever(Move(slides[2], bar, 0, 0.2 + (random.NextDouble() * 0.4), (0, height - random.Next(10, 130))));
}

// The last slide shows pictures of the three.
var drawing = new RenderOptions { Fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false }, DefaultRegularFont = "Archivo" } };
Slide last = Blank(deck, "FFC93C");
for (int i = 0; i < 3; i++)
{
    using RenderedImage image = slides[i].RenderToImage(new RasterOptions { Width = 800 }, drawing);
    PictureShape card = last.Shapes.Shapes.AddPicture(deck.Images.Add(image.Encode(RasterFormat.Png)).Reference, Box(40 + (i * 408), 130, 384, 216));
    card.Format.Effects = Shadow("5C4400", 0.5, 24, 10);
    _ = Animate(last, card, AnimationPreset.Ascend, 0.2 + (i * 0.35), 0.6);
}

_ = Animate(last, Text(last, Box(40, 420, 1200, 200), "You changed\none line.", 96, "221A00"), AnimationPreset.Fade, 1.6, 0.5);

TransitionKind[] ways = [TransitionKind.Circle, TransitionKind.Wipe, TransitionKind.RandomBar, TransitionKind.Push];
foreach ((int i, Slide slide) in deck.Slides.Index())
{
    Next(slide, ways[i], 0.7, slide == last ? 5 : 3.6);
}

deck.Save("three-hosts.pptx");

static ThemeOverride Host(string paper, string ink, string accent, string plate, string font)
{
    var colors = new ThemeColors { Name = "Host", Light1 = ColorSpec.FromHex(paper), Dark1 = ColorSpec.FromHex(ink), Accent1 = ColorSpec.FromHex(accent), Light2 = ColorSpec.FromHex(plate) };
    var fonts = new ThemeFonts { Name = "Host" };
    fonts.Major.Latin = fonts.Major.Latin with { Typeface = font };
    fonts.Minor.Latin = fonts.Minor.Latin with { Typeface = font };
    return new ThemeOverride { Colors = colors, Fonts = fonts };
}

static Fill Paint(ThemeColorName color, double opacity = 1) => Fill.Solid(ColorSpec.FromScheme(color).WithAlpha(Ratio.FromFraction(opacity)));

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

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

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
