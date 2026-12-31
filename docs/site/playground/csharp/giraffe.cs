using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Reflow;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// The screens. What does the giraffe say about a phone of 720 by 2400?
(string Says, int Width, int Height, double Shown)[] screens = [("Fine.", 1280, 720, 440), ("Better.", 720, 720, 280), ("Finally.", 720, 1280, 298)];

const string Skin = "F4A259", Spot = "BC6C25", Dark = "5C3A21";
using var zoo = Presentation.Create();
Slide giraffe = Blank(zoo, "D7F0F7");
_ = Shape(giraffe, PresetShape.Ellipse, Box(1020, 60, 130, 130), Solid("FFD166"));
_ = Shape(giraffe, PresetShape.Rectangle, Box(0, 640, 1280, 80), Solid("8CB369"));

// The neck is a rectangle, so it can become longer. Its spots are as wide as high, so they stay round.
_ = Shape(giraffe, PresetShape.Rectangle, Box(700, 96, 52, 520), Solid(Skin));
for (int i = 0; i < 9; i++)
{
    _ = Shape(giraffe, PresetShape.Ellipse, Box(706 + (i % 2 * 18), 150 + (i * 46), 26, 26), Solid(Spot));
}

// The body and the head are groups, and a group keeps its proportions.
List<Shape> body = [Draw(giraffe, Box(340, 340, 100, 140), "M80 20 Q10 20 14 110", Fill.None, Line(Skin, 12)), Shape(giraffe, PresetShape.Ellipse, Box(340, 440, 30, 44), Solid(Dark))];
foreach ((double x, string color) in ((double, string)[])[(470, "D98A45"), (640, "D98A45"), (400, Skin), (700, Skin)])
{
    body.Add(Shape(giraffe, PresetShape.Rectangle, Box(x, 420, 52, 240), Solid(color)));
    body.Add(Shape(giraffe, PresetShape.Rectangle, Box(x, 660, 52, 24), Solid(Dark)));
}

body.Add(Rounded(giraffe, Box(400, 320, 352, 170), 76, Solid(Skin)));
foreach ((double x, double y, double size) in ((double, double, double)[])[(440, 350, 60), (530, 336, 46), (520, 410, 62), (612, 366, 66), (690, 430, 44), (450, 434, 34)])
{
    body.Add(Shape(giraffe, PresetShape.Ellipse, Box(x, y, size, size), Solid(Spot)));
}

_ = giraffe.Shapes.Group(body);

Rect2D face = Box(650, 40, 260, 200);
_ = giraffe.Shapes.Group(
[
    Draw(giraffe, face, "M88 60 L78 18 M122 56 L126 14", Fill.None, Line(Skin, 12)),
    Draw(giraffe, face, "M78 4 A14 14 0 1 0 78.1 4 Z M126 0 A14 14 0 1 0 126.1 0 Z", Solid(Dark)),
    Draw(giraffe, face, "M74 78 Q20 50 6 82 Q36 116 76 104 Z", Solid("D98A45")),
    Draw(giraffe, face, "M52 100 Q56 48 110 46 Q154 48 178 84 L230 102 Q258 116 248 146 Q238 172 196 168 L120 176 Q50 176 52 100 Z", Solid(Skin)),
    Draw(giraffe, face, "M192 90 L230 102 Q258 116 248 146 Q238 172 196 168 Q172 128 192 90 Z", Solid("FBD9A5")),
    Draw(giraffe, face, "M140 82 A13 13 0 1 0 140.1 82 Z M226 114 A5 5 0 1 0 226.1 114 Z", Solid("2B1A10")),
    Draw(giraffe, face, "M242 146 Q220 156 196 142", Fill.None, Line(Dark, 5)),
]);

using var deck = Presentation.Create();
Slide slide = Blank(deck, "5B8E7D");
_ = Text(slide, Box(56, 60, 760, 180), "One giraffe.\nThree screens.", 68, "FFF8E7");
double left = 66;
for (int i = 0; i < screens.Length; i++)
{
    // The slide with the giraffe is laid out again for this screen, and then it is drawn.
    (string says, int width, int height, double shown) = screens[i];
    _ = zoo.ReflowSlides(new DeckSize(Pixels(width), Pixels(height)));
    using RenderedImage image = giraffe.RenderToImage(new RasterOptions { MaxLongEdge = 800 });

    double tall = Math.Min(530, shown * height / width);
    double wide = tall * width / height;
    double start = 0.4 + (i * 1.5);
    VectorShape device = Rounded(slide, Box(left - 14, 580 - tall - 14, wide + 28, tall + 28), 24, Solid("1D2B27"));
    PictureShape picture = slide.Shapes.Shapes.AddPicture(deck.Images.Add(image.Encode(RasterFormat.Png)).Reference, Box(left, 580 - tall, wide, tall));
    VectorShape text = Text(slide, Box(left - 100, 620, wide + 200, 70), says, 48, "FFF8E7", alignment: ParagraphAlignment.Center);

    // The last one comes slowly, from the feet up.
    bool isLast = i == screens.Length - 1;
    double seconds = isLast ? 3.6 : 0.6;
    _ = Animate(slide, device, AnimationPreset.Fade, start, 0.4);
    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(picture, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom, EffectClass.Entrance), EffectTrigger.WithPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(start + 0.3), Duration = TimeSpan.FromSeconds(seconds) });
    _ = Animate(slide, text, AnimationPreset.Zoom, start + seconds + 0.4, 0.3);
    left += wide + 66;
}

Next(slide, TransitionKind.Fade, 0.4, 11);
deck.Save("giraffe.pptx");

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
