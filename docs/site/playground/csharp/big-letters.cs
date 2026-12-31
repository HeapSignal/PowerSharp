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
slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("12060F")));

// Your word, up to six letters or so.
string word = "Hello";

string[] rings = ["FFE12E", "FFB52E", "FF8638", "FF5C4D", "FF3D74", "E0329B", "A32BB5", "6726B0", "3B1C82"];
for (int i = rings.Length - 1; i >= 0; i--)
{
    double radius = 110 + (68 * i);
    VectorShape ring = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(900 - radius, 330 - radius, 2 * radius, 2 * radius));
    ring.Format.Fill = Fill.None;
    ring.Format.Line = LineProperties.Solid(
        ColorSpec.FromHex(rings[i]).WithAlpha(Ratio.FromPercent(88 - (7 * i))), Length.FromPoints(15 - i));

    // The rings open from the inside, and then a wave goes through them again and again.
    _ = Animate(slide, ring, AnimationPreset.Zoom, 0.1 * i, 0.5);
    AnimationEffect wave = Animate(slide, ring, AnimationPreset.GrowShrink, 1 + (0.16 * i), 0.8, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(112) });
    (wave.Timing.AutoReverse, wave.Timing.Repeat) = (true, EffectRepeat.UntilEndOfSlide);
}

VectorShape big = Text(slide, Box(40, 230, 1220, 380), word, 400, "FFFFFF");
foreach (Run run in big.TextBody!.Paragraphs[0].Runs)
{
    run.Properties.Fill = Gradient(20, "FFE12E", "FF7A3D", "FF2E88");
}

// The letters come in one by one.
_ = Animate(slide, big, AnimationPreset.Bounce, 0.4, 1.2, options: new EffectOptions { TextIteration = new TextIteration(IterationUnit.Letter, false, TimeValue.FromTimeSpan(TimeSpan.FromSeconds(0.18))) });

_ = Text(slide, Box(72, 52, 700, 120), "Made in your browser,\nin C#", 44, "FFFFFF");
_ = Animate(slide, Text(slide, Box(72, 626, 700, 50), "Now change the word", 30, "FFD7C2"), AnimationPreset.Fade, 2.8, 0.6);

deck.Save("hello.pptx");
Console.WriteLine($"{slide.Shapes.Shapes.Count} shapes, and no picture");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color)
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
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
