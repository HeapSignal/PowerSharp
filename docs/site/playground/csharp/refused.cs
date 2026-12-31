using PowerSharp;
using PowerSharp.AgentInterface.Operations;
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
using PowerSharp.Transitions;

// Two wishes for the slide about the harbor. The second one expects another text, so both are refused.
// Write "The harbor is busiest before seven" after expectText, and run it again.
string[] wishes =
[
    """{ "op": "setBackground", "target": "slide:256", "fill": "#7A1F1F" }""",
    """{ "op": "setText", "target": "slide:256/shape:2", "text": "Closed for repairs", "expectText": "The harbor is closed" }""",
];
string[] inWords = ["Paint the slide red.", "Write: Closed for repairs."];

using var harbor = Presentation.Load("harbor.pptx");
byte[] before = Photo(harbor);
ApplyResult result = Apply(harbor, wishes);
byte[] after = Photo(harbor);
Console.WriteLine($"The batch is {result.Status}.");
foreach (OpError error in result.Errors)
{
    Console.WriteLine($"Operation {error.OperationIndex + 1}, {error.Code}: {error.Message}");
    Console.WriteLine($"  expected: {string.Join(", ", error.Expected)}\n  found:    {error.Found}\n  hint:     {error.Hint}");
}

// What the first wish would do alone.
using var dream = Presentation.Load("harbor.pptx");
_ = Apply(dream, wishes[0]);

using var deck = Presentation.Create();
Slide slide = Blank(deck, "FFC145");
_ = Text(slide, Box(56, 36, 1168, 90), result.Succeeded ? "Two wishes. Both came true." : "One wrong wish stops them all.", 66, "14342B");

// The slide hangs on the wall. For a moment it is red, and then it is what the library left of it.
Rect2D frame = Box(56, 158, 720, 405);
VectorShape shadow = Shape(slide, PresetShape.Rectangle, frame, Solid("14342B"));
shadow.Format.Effects = Shadow("5B3A00", 0.45, 30, 14);
_ = Hang(Photo(dream));
PictureShape picture = Hang(after);
picture.AltText = "The slide about the harbor after the batch";
_ = Animate(slide, picture, AnimationPreset.Fade, 1.4, 0.4, EffectClass.Exit);
_ = Animate(slide, picture, AnimationPreset.Fade, 3.6, 0.3);

// The order, with a mark for each wish.
_ = Shape(slide, PresetShape.Rectangle, Box(836, 152, 388, 476), Solid("FFFFFF"));
_ = Text(slide, Box(860, 176, 340, 50), "Please change", 34, "8A8577");
for (int i = 0; i < wishes.Length; i++)
{
    using var copy = Presentation.Load("harbor.pptx");
    bool isFine = Apply(copy, wishes[i]).Succeeded;
    double y = 242 + (i * 76), start = 1.2 + (i * 1.2);
    _ = Text(slide, Box(912, y, 304, 90), inWords[i], 29, "14342B");
    VectorShape mark = Draw(slide, Box(868, y + 10, 36, 32), isFine ? "M2 17 L13 29 L34 3" : "M4 3 L32 29 M32 3 L4 29", Fill.None, Line(isFine ? "2A9D6E" : "D62839", 7));
    _ = Animate(slide, mark, AnimationPreset.Wipe, start, 0.3);
}

foreach (OpError error in result.Errors)
{
    VectorShape reason = Text(slide, Box(860, 418, 350, 140), $"It expects: {error.Expected[0]}\nIt finds: {error.Found}", 22, "D62839");
    _ = Animate(slide, reason, AnimationPreset.Fade, 2.7, 0.3);
}

// The stamp comes down hard.
(string word, string ink) = result.Succeeded ? ("DONE", "2A9D6E") : ("REFUSED", "D62839");
VectorShape stamp = Rounded(slide, Box(812, 566, 400, 112), 16, Solid("FFF6E0"), Line(ink, 10));
stamp.TextBody!.SetText(word);
Run letters = stamp.TextBody.Paragraphs[0].Runs.First();
(letters.Properties.Size, letters.Properties.Bold, letters.Properties.Fill, letters.Properties.Latin) = (Pixels(68), true, Solid(ink), new TextFont("Archivo"));
stamp.Transform = stamp.Transform! with { Rotation = Angle.FromDegrees(-8) };
_ = Animate(slide, stamp, AnimationPreset.Zoom, 3.4, 0.25);

string proof = before.AsSpan().SequenceEqual(after) ? "Not one pixel of the slide has changed." : "The slide has changed.";
_ = Animate(slide, Text(slide, Box(56, 614, 640, 60), proof, 32, "14342B"), AnimationPreset.Fade, 4.6, 0.4);
Next(slide, TransitionKind.Cut, 0.01, 8.5);
deck.Save("refused.pptx");

PictureShape Hang(byte[] photo)
{
    PictureShape hung = slide.Shapes.Shapes.AddPicture(deck.Images.Add(photo).Reference, frame);
    hung.Format.Line = new LineProperties { Fill = Solid("FFFFFF"), Width = Pixels(12) };
    return hung;
}

// A batch is JSON with a list of operations. All of them are applied, or none.
static ApplyResult Apply(Presentation deck, params string[] operations) =>
    new OperationEngine(OperationRegistry.Core).ApplyJson(deck, $$"""{ "ops": [{{string.Join(", ", operations)}}] }""");

// A browser has no fonts for programs, so the playground puts two into the folder "fonts".
static byte[] Photo(Presentation deck)
{
    var fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false }, DefaultRegularFont = "Archivo" };
    using RenderedImage image = deck.Slides[0].RenderToImage(new RasterOptions { Width = 960 }, new RenderOptions { Fonts = fonts });
    return image.Encode(RasterFormat.Png).ToArray();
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

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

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
