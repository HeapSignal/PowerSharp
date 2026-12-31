using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// How many rooms, and in which one the cat looks at you.
const int Rooms = 6;
const int Caught = 4;

// The picture on the wall, and how much it has to grow until it fills the slide.
Rect2D picture = Box(450, 100, 400, 225);
const double Growth = 1280 / 400.0;

(double X, double Y)[] seats = [(178, 326), (690, 552), (560, -32), (900, 540), (392, 470), (40, 566)];
using var deck = Presentation.Create();
using var studio = Presentation.Create();
ReadOnlyMemory<byte> inside = default;
var paintings = new List<ReadOnlyMemory<byte>>();

// Each room is a slide. It becomes a PNG, and the PNG hangs in the next room. The two extra ones let the last room lead back to the first.
for (int room = Rooms + 1; room >= 0; room--)
{
    using RenderedImage image = Room(room % Rooms).RenderToImage(new RasterOptions { Width = 960 });
    inside = image.Encode(RasterFormat.Png);
    paintings.Insert(0, inside);
}

for (int room = 0; room < Rooms; room++)
{
    // The next room lies on its place in the painting, so it is sharp when you arrive.
    Slide slide = Blank(deck, "23395B");
    PictureShape here = slide.Shapes.Shapes.AddPicture(deck.Images.Add(paintings[room]).Reference, Box(0, 0, 1280, 720));
    PictureShape next = slide.Shapes.Shapes.AddPicture(deck.Images.Add(paintings[room + 1]).Reference, picture);
    double start = room == Caught ? 2.6 : 0.5;
    Enter(slide, here, start, Growth);
    Enter(slide, next, start, 1);

    if (room == Caught)
    {
        VectorShape bubble = Shape(slide, PresetShape.WedgeRoundRectangleCallout, Box(470, 380, 250, 84), Solid("FFFFFF"));
        VectorShape words = Text(slide, Box(470, 396, 250, 50), "You again?", 34, "14213D", alignment: ParagraphAlignment.Center);
        foreach (VectorShape part in (VectorShape[])[bubble, words])
        {
            _ = Animate(slide, part, AnimationPreset.Zoom, 0.5, 0.25);
            _ = Animate(slide, part, AnimationPreset.Fade, 2.3, 0.2, EffectClass.Exit);
        }
    }

    Next(slide, TransitionKind.Cut, 0.01, start + 2.6);
}

deck.Save("room-in-the-room.pptx");

// Growing goes around the middle of a shape, so the painting also has to move to the middle of the slide.
static void Enter(Slide slide, Shape part, double start, double factor)
{
    AnimationEffect grow = Animate(slide, part, AnimationPreset.GrowShrink, start, 2.6, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromFraction(Growth) });
    AnimationEffect move = Move(slide, part, start, 2.6, (-10 * factor, 147.5 * factor));
    foreach (AnimationEffect effect in (AnimationEffect[])[grow, move])
    {
        (effect.Timing.Decelerate, effect.Timing.Accelerate) = (Ratio.FromPercent(20), Ratio.FromPercent(60));
    }
}

Slide Room(int number)
{
    Slide room = Blank(studio, "23395B");
    _ = Draw(room, Box(0, 0, 1280, 540), string.Concat(Enumerable.Range(0, 16).Select(i => $"M{i * 80} 0 h40 v540 h-40 Z ")), Solid("284268"));
    _ = Shape(room, PresetShape.Rectangle, Box(0, 520, 1280, 26), Solid("172844"));
    _ = Shape(room, PresetShape.Rectangle, Box(0, 546, 1280, 174), Solid("C8553D"));
    _ = Draw(room, Box(0, 546, 1280, 174), "M0 44 H1280 M0 100 H1280 M220 0 V44 M760 0 V44 M480 44 V100 M1080 44 V100 M160 100 V174 M860 100 V174", Fill.None, Line("A8432E", 3));
    _ = Shape(room, PresetShape.Ellipse, Box(380, 584, 560, 110), Solid("F2D0A4"));
    _ = Shape(room, PresetShape.Ellipse, Box(420, 594, 480, 88), Fill.None, Line("E0A82E", 6));

    // The light of the lamp, the lamp, a plant and the chair.
    GradientStop[] light = [new(Ratio.Zero, ColorSpec.FromHex("FFD27D").WithAlpha(Ratio.FromPercent(55))), new(Ratio.FromPercent(68), ColorSpec.FromHex("FFD27D").WithAlpha(Ratio.Zero)), new(Ratio.One, ColorSpec.FromHex("FFD27D").WithAlpha(Ratio.Zero))];
    _ = Shape(room, PresetShape.Ellipse, Box(730, -90, 740, 740), Fill.PathGradient(PathShadeKind.Circle, new RelativeRect(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50)), light));
    _ = Draw(room, Box(1000, 190, 200, 410), "M94 100 H106 V390 H150 V404 H50 V390 H94 Z", Solid("14213D"));
    _ = Draw(room, Box(1000, 190, 200, 410), "M55 0 H145 L190 110 H10 Z", Solid("FFD27D"));
    _ = Draw(room, Box(80, 250, 330, 380), "M60 40 Q60 0 100 0 H230 Q270 0 270 40 V170 Q330 170 330 220 V330 H290 V370 H270 V330 H60 V370 H40 V330 H0 V220 Q0 170 60 170 Z", Solid("2A9D8F"));
    _ = Rounded(room, Box(136, 466, 218, 54), 20, Solid("52C2B2"));

    // The frame, and in it the room that was made before this one.
    VectorShape frame = Shape(room, PresetShape.Rectangle, Box(424, 74, 452, 277), Gradient(45, "F6CF6B", "E0A82E", "A8741A"));
    frame.Format.Effects = Shadow("0A1424", 0.5, 24, 10);
    _ = inside.IsEmpty ? (Shape)Shape(room, PresetShape.Rectangle, picture, Solid("FFF3D6")) : room.Shapes.Shapes.AddPicture(studio.Images.Add(inside).Reference, picture);
    Cat(room, seats[number % seats.Length], number == Caught);
    return room;
}

static void Cat(Slide slide, (double X, double Y) seat, bool looks)
{
    Rect2D place = Box(seat.X, seat.Y, 130, 140);
    _ = Draw(slide, place, "M92 124 Q138 130 124 84", Fill.None, Line("120E1A", 11));
    _ = Draw(slide, place, "M20 134 Q10 80 38 62 Q26 46 28 6 L46 20 H66 L84 6 Q86 46 74 62 Q102 80 94 134 Z", Solid("120E1A"));
    if (looks)
    {
        _ = Draw(slide, place, "M36 34 Q43 26 50 34 Q43 44 36 34 Z M62 34 Q69 26 76 34 Q69 44 62 34 Z", Solid("C6F135"));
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
