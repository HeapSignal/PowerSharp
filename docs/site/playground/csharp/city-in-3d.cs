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
slide.Background.SetFill(Gradient(90, "E9E4FF", "FFFFFF"));
_ = Text(slide, Box(72, 60, 520, 260), "A city,\nby floor\nspace", 84, "1B1140");
_ = Text(slide, Box(72, 606, 460, 60), "One block for each district", 30, "5B4F86");

// The height of each block. The tallest one is orange.
double[,] city =
{
    { 60, 90, 120, 70, 40 },
    { 80, 150, 210, 130, 60 },
    { 110, 230, 300, 180, 90 },
    { 70, 140, 190, 110, 50 },
    { 40, 70, 90, 60, 30 },
};
double tallest = city.Cast<double>().Max();

for (int row = 0; row < 5; row++)
{
    for (int column = 0; column < 5; column++)
    {
        double height = city[row, column];
        double x = 846 + ((column - row) * 98 * 0.866);
        double y = 236 + ((column + row) * 98 * 0.5);
        (string top, string side) = height == tallest ? ("FF5C39", "E23F1D") : height >= 150 ? ("6D5BFF", "4B39E0") : ("A79BFF", "8273F2");

        VectorShape block = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(x - 46, y - 46, 92, 92));
        block.Format.Fill = Fill.Solid(ColorSpec.FromHex(top));
        block.Format.Line = new LineProperties { Fill = Fill.None };
        block.Format.Scene3D = new Scene3D(
            new Camera3D(PresetCamera.IsometricTopUp, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        block.Format.Shape3D = new Shape3D(
            Pixels(height), Pixels(height), null, PresetMaterial.Matte, null, null, ColorSpec.FromHex(side), null);

        // The city grows from the back to the front, and the tallest block comes last.
        _ = Animate(slide, block, AnimationPreset.Wipe, height == tallest ? 2.6 : 0.2 * (row + column), height == tallest ? 1.6 : 0.8, AnimationVariant.Bottom);
    }
}

deck.Save("city.pptx");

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
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, AnimationVariant from = AnimationVariant.None, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, from, kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
