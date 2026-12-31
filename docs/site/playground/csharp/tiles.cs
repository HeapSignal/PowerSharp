using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("F5EFE0")));

// Another number lays the tiles in another way.
var random = new Random(11);
var clock = new Random(5);
string[] colors = ["E4572E", "17A3A0", "FFC914", "2E282A", "F5EFE0", "F29CB7"];

const int Side = 80;
for (int row = 0; row < 9; row++)
{
    for (int column = 0; column < 16; column++)
    {
        if (row is >= 5 and < 8 && column is >= 1 and < 8)
        {
            continue;
        }

        int ground = random.Next(colors.Length);
        int ink = (ground + 1 + random.Next(colors.Length - 1)) % colors.Length;
        Rect2D place = Box(column * Side, row * Side, Side, Side);
        _ = Draw(slide, place, "M0 0 h80 v80 h-80 Z", Fill.Solid(ColorSpec.FromHex(colors[ground])));
        string path = random.Next(7) switch
        {
            0 => "M0 0 h80 A80 80 0 0 1 0 80 Z",
            1 => "M80 0 v80 A80 80 0 0 1 0 0 Z",
            2 => "M0 80 v-80 A80 80 0 0 1 80 80 Z",
            3 => "M0 0 A40 40 0 0 0 80 0 Z M0 40 A40 40 0 0 0 80 40 Z",
            4 => "M0 0 L80 80 L0 80 Z",
            5 => "M12 40 a28 28 0 1 0 56 0 a28 28 0 1 0 -56 0 Z",
            _ => "M0 0 L40 40 L0 80 Z M80 0 L40 40 L80 80 Z",
        };
        VectorShape tile = Draw(slide, place, path, Fill.Solid(ColorSpec.FromHex(colors[ink])));

        // The tiles come from one corner to the other. Then each one makes a quarter turn, when chance says so.
        _ = Animate(slide, tile, AnimationPreset.Zoom, 0.07 * (row + column), 0.4);
        for (double start = 2.4 + (6 * clock.NextDouble()); start < 24; start += 4 + (6 * clock.NextDouble()))
        {
            AnimationEffect turn = Animate(slide, tile, AnimationPreset.Spin, start, 0.6, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(90) });
            turn.Timing.Accelerate = turn.Timing.Decelerate = Ratio.FromPercent(50);
        }
    }
}

_ = Text(slide, Box(88, 404, 560, 170), "Tile fair", 118, "2E282A");
_ = Text(slide, Box(96, 556, 540, 60), "Old brickworks, 14 to 16 March", 29, "E4572E");

deck.Save("tiles.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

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

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color, string font = "Archivo")
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(86));
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Pixels(size);
            run.Properties.Bold = size > 40;
            run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Properties.Latin = new TextFont(font);
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
