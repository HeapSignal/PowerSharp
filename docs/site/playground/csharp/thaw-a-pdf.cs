using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Export.Pdf;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf;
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
using PowerSharp.Transitions;

// The new price of the soup. The PDF still says 9.
const string Soup = "4";

string[] menu = ["Soup|9", "Dumplings|12", "Cheese on bread|7", "Apple cake|5", "One more apple cake|5"];

// First the menu of the hut becomes a PDF, as somebody once sent it to you.
var fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false }, DefaultRegularFont = "Archivo" };
using (var hut = Presentation.Create())
{
    Slide paper = Blank(hut, "FFF3E0");
    _ = Shape(paper, PresetShape.Rectangle, Box(300, 0, 680, 720), Solid("FFFFFF"));
    _ = Draw(paper, Box(540, 40, 200, 90), "M0 90 L70 10 L104 50 L130 24 L200 90 Z", Solid("5B7B7A"));
    _ = Text(paper, Box(300, 136, 680, 80), "The Last Hut", 60, "3B2A20", alignment: ParagraphAlignment.Center);
    for (int i = 0; i < menu.Length; i++)
    {
        string[] dish = menu[i].Split('|');
        _ = Text(paper, Box(380, 262 + (i * 80), 420, 60), dish[0], 36, "3B2A20");
        _ = Text(paper, Box(800, 262 + (i * 80), 100, 60), dish[1], 36, "D1603D", "JetBrains Mono", ParagraphAlignment.Right);
    }

    _ = hut.SaveAsPdf("menu.pdf", new PdfExportOptions { Rendering = new RenderOptions { Fonts = fonts } });
}

using var deck = Presentation.Create();

// Frozen: the page is one picture. Nobody can change a price in it.
Slide frozen = PdfImporter.ImportPages(deck, "menu.pdf", new PdfReadOptions
{
    Mode = PdfImportMode.Picture,
    Rasterizer = blobs => new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs)),
    Fonts = fonts,
}).Slides[0];
var page = (PictureShape)frozen.Shapes.Shapes[0];

// Thawed: every line is a text, and the mountain is a shape. So the copy of the slide can have a new price.
Slide thawed = PdfImporter.ImportPages(deck, "menu.pdf", new PdfReadOptions { TextGrouping = TextGrouping.Lines, Fonts = fonts }).Slides[0];
Slide cheaper = deck.Slides.AddCopy(thawed);
VectorShape price = Price(cheaper);
price.TextBody!.Paragraphs[0].Runs.First().Text = Soup;

// The ice: only the paper of the page, a cold block around it, and light on its edges.
frozen.Background.SetFill(Gradient(60, "0B3C5D", "328CC1", "9ED8EE"));
Rect2D place = Box(695, 95, 480, 508);
page.Transform = page.Transform! with { Offset = place.Location, Extent = place.Size, Rotation = Angle.FromDegrees(-4) };
page.SetCrop(new CropInsets(Ratio.FromFraction(300 / 1280.0), Ratio.Zero, Ratio.FromFraction(300 / 1280.0), Ratio.Zero));
VectorShape ice = Rounded(frozen, Box(640, 40, 590, 620), 46, Solid("BFEAF7", 0.45), Line("E9FAFF", 6));
VectorShape edges = Draw(frozen, Box(640, 40, 590, 620), "M40 150 L150 40 M40 210 L210 40 M430 590 L560 460 M500 590 L560 530 M300 250 L350 300 L330 360 L400 420", Fill.None, Line("FFFFFF", 7));
var random = new Random(2);
for (int i = 0; i < 26; i++)
{
    double size = random.Next(6, 16);
    VectorShape flake = Shape(frozen, PresetShape.Ellipse, Box(random.Next(1280), -30 + random.Next(700), size, size), Solid("FFFFFF", 0.8));
    Forever(Move(frozen, flake, 0, 2 + random.NextDouble(), (random.Next(-30, 30), 60 + random.Next(60))));
}

_ = Text(frozen, Box(70, 210, 560, 260), "This menu\nis frozen.", 88, "FFFFFF");
_ = Text(frozen, Box(74, 430, 500, 50), "It is a PDF.", 32, "D6F2FB");
foreach (Shape part in (Shape[])[page, ice, edges])
{
    // It shivers.
    AnimationEffect shiver = Move(frozen, part, 1.4, 0.07, (5, 0));
    (shiver.Timing.AutoReverse, shiver.Timing.Repeat) = (true, EffectRepeat.Count(9));
}

Next(frozen, TransitionKind.Fade, 0.6, 3.8);

// Every part of the page floats to its place.
foreach ((int i, Shape part) in thawed.Shapes.Shapes.ToArray().Index().Skip(1))
{
    double start = 0.3 + (i * 0.09);
    var from = new SlidePoint((random.NextDouble() - 0.5) * 0.3, 0.12 + (random.NextDouble() * 0.2));
    _ = Animate(thawed, part, AnimationPreset.Fade, start, 0.5);
    _ = Animate(thawed, part, AnimationPreset.MotionUser, start, 1.3, EffectClass.MotionRoute, new EffectOptions { Path = MotionPathBuilder.Line(from, SlidePoint.Zero) });
}

Weather(thawed, moves: true);
for (int i = 0; i < 18; i++)
{
    VectorShape drop = Draw(thawed, Box(330 + random.Next(600), 200 + random.Next(330), 20, 30), "M10 0 Q20 14 20 20 Q20 30 10 30 Q0 30 0 20 Q0 14 10 0 Z", Solid("5FB8E0"));
    double start = 0.6 + (random.NextDouble() * 2.2);
    _ = Animate(thawed, drop, AnimationPreset.Fade, start, 0.2);
    AnimationEffect fall = Move(thawed, drop, start + 0.2, 0.7, (0, 660 - (drop.GetSlideBounds().Top.ToPixels())));
    (fall.Timing.Decelerate, fall.Timing.Accelerate) = (Ratio.Zero, Ratio.One);
    _ = Animate(thawed, drop, AnimationPreset.Fade, start + 0.8, 0.1, EffectClass.Exit);
}

// The old price melts away, and the next slide has the new one.
AnimationEffect melt = Move(thawed, Price(thawed), 3.6, 0.6, (0, 390));
(melt.Timing.Decelerate, melt.Timing.Accelerate) = (Ratio.Zero, Ratio.One);
_ = Animate(thawed, Price(thawed), AnimationPreset.Fade, 4, 0.2, EffectClass.Exit);
Next(thawed, TransitionKind.Fade, 0.6, 4.3);

Weather(cheaper, moves: false);
VectorShape ring = Draw(cheaper, Box(836, 250, 90, 84), "M60 6 Q4 2 6 44 Q10 80 48 78 Q86 74 84 38 Q80 8 40 10", Fill.None, Line("2A9D8F", 6));
_ = Animate(cheaper, price, AnimationPreset.Zoom, 0.1, 0.4);
Animate(cheaper, price, AnimationPreset.GrowShrink, 0.6, 0.3, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(170) }).Timing.AutoReverse = true;
_ = Animate(cheaper, ring, AnimationPreset.Wheel, 0.5, 0.5);
_ = Animate(cheaper, Text(cheaper, Box(40, 250, 250, 220), "It was\nonly\ncold.", 60, "D1603D"), AnimationPreset.Fade, 1.1, 0.5);
Next(cheaper, TransitionKind.Cut, 0.01, 5);

deck.Save("thaw-a-pdf.pptx");

static VectorShape Price(Slide slide) => slide.Shapes.Shapes.OfType<VectorShape>().First(shape => shape.TextBody?.GetPlainText() is "9");

// The sun and what is left of the ice.
static void Weather(Slide slide, bool moves)
{
    VectorShape sun = Shape(slide, PresetShape.Ellipse, Box(1040, 70, 180, 180), Gradient(60, "FFD166", "F79256"));
    VectorShape puddle = Draw(slide, Box(240, 640, 800, 70), "M60 40 Q0 20 120 14 Q260 -8 420 10 Q640 -6 720 18 Q830 34 730 52 Q560 76 380 62 Q160 74 60 40 Z", Solid("5FB8E0", 0.75));
    if (moves)
    {
        _ = Animate(slide, sun, AnimationPreset.Ascend, 0, 1.6);
        _ = Animate(slide, puddle, AnimationPreset.Zoom, 1.4, 2);
    }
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
