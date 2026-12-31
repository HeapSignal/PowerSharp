using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Three blocks: the place, how tall in points, the colors of the top and of the sides, and when each one grows. Change a height.
(double X, double Y, double Height, string Top, string Sides, double Start, double Seconds)[] blocks =
[
    (5.2, 4.6, 60, "A79BFF", "8273F2", 0.2, 0.7),
    (7.5, 3.6, 130, "6D5BFF", "4B39E0", 0.7, 0.9),
    (9.8, 2.4, 220, "FF5C39", "E23F1D", 1.3, 1.1),
];

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(90, (0, "E9E4FF"), (1, "FFFFFF")));
_ = Text(slide, Box(0.7, 0.6, 6, 3.2), "Three\nsteps up", 80, "1B1140");

// A block is a square that a camera sees from above. The extrusion gives it its height, and a light shades its sides.
var scene = new Scene3D(
    new Camera3D(PresetCamera.IsometricTopUp, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
foreach ((double x, double y, double height, string top, string sides, double start, double seconds) in blocks)
{
    VectorShape block = Shape(slide, PresetShape.Rectangle, Box(x, y, 1.5, 1.5), top);
    block.Format.Scene3D = scene;
    block.Format.Shape3D = new Shape3D(null, Length.FromPoints(height), null, PresetMaterial.Matte, null, null, ColorSpec.FromHex(sides), null);
    _ = Animate(slide, block, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), start, seconds);
}

// The ball stands on the last block, and its path brings it there: it rolls in and jumps three times. The numbers are parts of the slide.
VectorShape ball = Shape(slide, PresetShape.Ellipse, Box(10.24, 2.417, 0.583, 0.583), "FFC914");
var path = MotionRoute.Parse("""
    M -0.859 0.347 L -0.438 0.347
    C -0.422 0.083 -0.352 0.083 -0.345 0.283
    C -0.328 -0.083 -0.188 -0.111 -0.173 0.149
    C -0.156 -0.208 -0.016 -0.236 0 0 E
    """);
_ = Animate(slide, ball, EffectPresets.Resolve(AnimationPreset.Fade), 2.4, 0.02);
EffectTiming jumps = Animate(slide, ball, EffectPresets.Resolve(AnimationPreset.MotionUser), 2.4, 3, new EffectOptions { Path = path }).Timing;
(jumps.Accelerate, jumps.Decelerate) = (Ratio.Zero, Ratio.Zero); // At an even speed.

deck.Save("blocks.pptx");

// Places and sizes in inches, on a slide of 13.333 by 7.5.
static Rect2D Box(double x, double y, double width, double height) =>
    new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));

static Fill Gradient(double degrees, params (double Position, string Color)[] stops) => Fill.LinearGradient(
    Angle.FromDegrees(degrees), [.. stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), ColorSpec.FromHex(stop.Color)))]);

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, string color)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = Fill.Solid(ColorSpec.FromHex(color));
    shape.Format.Line = new LineProperties { Fill = Fill.None };
    return shape;
}

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Length.FromPoints(points);
            run.Properties.Bold = true;
            run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, EffectPresetKey effect, double start, double seconds, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, effect, EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
