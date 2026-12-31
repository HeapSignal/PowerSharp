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
using System.Text;

// Each seed is turned by this angle from the one before. Try 99.5 or 180.
(double Angle, string Remark)[] flowers =
[
    (137.508, "The angle at which\na sunflower puts its seeds"),
    (137, "Half a degree less,\nand the rain gets in"),
    (120, "Not a sunflower"),
];

using var deck = Presentation.Create();
foreach ((double angle, string remark) in flowers)
{
    Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
    slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("FFF1D0")));
    Next(slide, TransitionKind.Fade, 0.6, 7);

    // The seeds of a ring are one shape, so 399 seeds need only 19 of them. The outer rings lie below.
    const int Rings = 19;
    for (int ring = Rings; ring > 0; ring--)
    {
        double part = (double)ring * ring / (Rings * Rings);
        double radius = 8 + (10.5 * part);
        var path = new StringBuilder();
        for (int i = ring * ring; i < (ring + 1) * (ring + 1); i++)
        {
            double turn = i * angle * Math.PI / 180;
            double distance = 20.5 * Math.Sqrt(i);
            path.Append($"M{440 - radius + (distance * Math.Cos(turn)):0.#} {440 + (distance * Math.Sin(turn)):0.#} a{radius:0.#} {radius:0.#} 0 1 0 {2 * radius:0.#} 0 a{radius:0.#} {radius:0.#} 0 1 0 {-2 * radius:0.#} 0 Z ");
        }

        string color = part < 0.35 ? Mix("3A1606", "A4460E", part / 0.35) : Mix("E8650A", "FFC21A", (part - 0.35) / 0.65);
        VectorShape seeds = Draw(slide, Box(440, -80, 880, 880), path.ToString(), Fill.Solid(ColorSpec.FromHex(color)));

        // The rings come from the middle, turn past each other, and fall into place. Then the whole flower turns.
        _ = Animate(slide, seeds, AnimationPreset.Fade, 0.07 * ring, 0.4);
        Turn(slide, seeds, 0, 3.4, ring % 2 == 0 ? 180 : -180).Timing.Decelerate = Ratio.One;
        Turn(slide, seeds, 3.4, 60, 360).Timing.Repeat = EffectRepeat.UntilEndOfSlide;
    }

    _ = Text(slide, Box(56, 60, 560, 150), $"{angle:0.#}°", 128, "3A1606");
    _ = Text(slide, Box(62, 590, 380, 90), remark, 27, "3A1606");
}

deck.Save("sunflower.pptx");

// A shape turns around the middle of its frame.
static AnimationEffect Turn(Slide slide, Shape shape, double start, double seconds, double degrees) =>
    Animate(slide, shape, AnimationPreset.Spin, start, seconds, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(degrees) });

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

// The color between two others.
static string Mix(string from, string to, double part) => string.Concat(Enumerable.Range(0, 3).Select(i =>
{
    int a = Convert.ToInt32(from.Substring(2 * i, 2), 16);
    int b = Convert.ToInt32(to.Substring(2 * i, 2), 16);
    return ((int)(a + ((b - a) * Math.Clamp(part, 0, 1)))).ToString("X2");
}));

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
