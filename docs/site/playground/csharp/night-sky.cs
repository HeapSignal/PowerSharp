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
slide.Background.SetFill(Gradient(90, "030816", "0D2148", "2C4A7C", "C98B7B"));
var random = new Random(8);
for (int i = 0; i < 190; i++)
{
    double size = Math.Pow(random.NextDouble(), 4) * 2.6;
    VectorShape star = Dot(slide, random.Next(1280), random.Next(540), 0.7 + size, Fill.Solid(ColorSpec.FromHex("FFFFFF").WithAlpha(Ratio.FromFraction(0.35 + (random.NextDouble() * 0.6)))));
    _ = Animate(slide, star, AnimationPreset.Fade, 2.2 + (random.NextDouble() * 1.6), 0.7);
}

// The Big Dipper, from its places in a star catalog: hours and degrees.
(string Name, double Hours, double Degrees)[] stars =
[
    ("Alkaid", 13.79, 49.31), ("Mizar", 13.40, 54.93), ("Alioth", 12.90, 55.96), ("Megrez", 12.26, 57.03),
    ("Phecda", 11.90, 53.69), ("Merak", 11.03, 56.38), ("Dubhe", 11.06, 61.75), ("Megrez", 12.26, 57.03),
];
(double X, double Y)[] places = [.. stars.Select(s => (X: 480 + ((13.79 - s.Hours) * 245), Y: 400 - ((s.Degrees - 49.31) * 21)))];
for (int i = 0; i < stars.Length - 1; i++)
{
    // The constellation draws itself: a star, its name, and the line to the next one.
    double start = 4 + (0.45 * i);
    VectorShape line = Draw(slide, $"M{places[i].X:0.#} {places[i].Y:0.#} L{places[i + 1].X:0.#} {places[i + 1].Y:0.#}", Fill.None,
        LineProperties.Solid(ColorSpec.FromHex("9CC7FF").WithAlpha(Ratio.FromPercent(70)), Length.FromPoints(1.5)));
    _ = Animate(slide, line, AnimationPreset.Wipe, start + 0.1, 0.45, places[i + 1].X > places[i].X ? AnimationVariant.Left : AnimationVariant.Right);
    VectorShape star = Dot(slide, places[i].X, places[i].Y, 6, Fill.Solid(ColorSpec.FromHex("FFFFFF")));
    star.Format.Effects = new EffectList { Glow = new Glow(ColorSpec.FromHex("9CC7FF").WithAlpha(Ratio.FromPercent(55)), Length.FromPoints(11)) };
    _ = Animate(slide, star, AnimationPreset.FadeAndZoom, start, 0.4);
    _ = Animate(slide, Text(slide, Box(places[i].X + 8, places[i].Y + 8, 140, 34), stars[i].Name, 18, "CFE3FF", "JetBrains Mono"), AnimationPreset.Fade, start + 0.2, 0.5);
}

// Firs on a hill.
var wood = new System.Text.StringBuilder("M0 720 L0 640 ");
for (int x = 0; x < 1280; x += 26)
{
    double ground = 640 - (46 * Math.Sin(x / 1280.0 * Math.PI)) + (12 * Math.Sin(x / 90.0));
    double height = 34 + random.Next(52);
    wood.Append($"L{x} {ground:0} L{x + 13} {ground - height:0} L{x + 26} {ground:0} ");
}

_ = Draw(slide, wood + "L1280 720 Z", Fill.Solid(ColorSpec.FromHex("050A16")));
_ = Text(slide, Box(64, 56, 460, 220), "Lights off,\nlook up", 78, "FFFFFF");

// A house in the wood, and somebody who switches off the lights.
for (int i = 0; i < 3; i++)
{
    VectorShape window = Draw(slide, $"M{254 + (36 * i)} 636 h20 v26 h-20 Z", Fill.Solid(ColorSpec.FromHex("FFD36E")));
    window.Format.Effects = new EffectList { Glow = new Glow(ColorSpec.FromHex("FFB03A").WithAlpha(Ratio.FromPercent(50)), Length.FromPoints(14)) };
    _ = Animate(slide, window, AnimationPreset.Fade, 0.8 + (0.6 * i), 0.1, kind: EffectClass.Exit);
}

deck.Save("sky.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

static VectorShape Dot(Slide slide, double x, double y, double radius, Fill fill)
{
    VectorShape dot = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
    dot.Format.Fill = fill;
    dot.Format.Line = new LineProperties { Fill = Fill.None };
    return dot;
}

// A shape from the path data of SVG, over the whole slide.
static VectorShape Draw(Slide slide, string path, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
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
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, AnimationVariant from = AnimationVariant.None, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, from, kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
