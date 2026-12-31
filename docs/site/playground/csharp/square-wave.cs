using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using System.Text;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(45, "180A33", "4F2086"));

// The more sines are added, the squarer the wave.
int[] steps = [1, 2, 4, 12];
for (int step = 0; step < steps.Length; step++)
{
    int terms = steps[step];
    bool last = terms == 12;
    var path = new StringBuilder();
    for (int x = 0; x <= 1280; x += 4)
    {
        double y = Enumerable.Range(0, terms).Select(i => (2 * i) + 1).Sum(n => 4 / (n * Math.PI) * Math.Sin(n * x * Math.PI / 320));
        path.Append($"{(x == 0 ? 'M' : 'L')}{x} {516 - (y * 100):0.##} ");
    }

    VectorShape curve = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    curve.Geometry = CustomGeometry.FromSvgPathData(path.ToString(), new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    curve.Format.Fill = Fill.None;
    curve.Format.Line = LineProperties.Solid(
        ColorSpec.FromHex(last ? "FFA37F" : "FFFFFF").WithAlpha(Ratio.FromPercent(last ? 100 : 30 + (7 * terms))), Length.FromPoints(last ? 6 : 3));

    // One after the other, each with the number of its sines.
    double start = 1.4 + (1.7 * step);
    _ = Animate(slide, curve, AnimationPreset.Wipe, start, 1.5, AnimationVariant.Left);
    VectorShape count = Text(slide, Box(72 + (300 * step), 660, 280, 44), terms == 1 ? "1 sine" : $"{terms} sines", 26, last ? "FFA37F" : "C9B8E8");
    _ = Animate(slide, count, AnimationPreset.Fade, start, 0.4);
}

_ = Text(slide, Box(72, 50, 1100, 80), "A square wave, made of round ones", 46, "FFFFFF");

// LaTeX in, an equation that PowerPoint can edit out.
EquationItem formula = EquationItem.FromLatex(@"f(x) = \sum_{n=1,3,5\ldots} \frac{4}{n\pi} \sin(nx)", display: true);
VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(60, 150, 1160, 190), "");
_ = box.TextBody!.InsertMathParagraph(0, formula);
foreach (Paragraph paragraph in box.TextBody.Paragraphs)
{
    paragraph.Properties.DefaultRunProperties.Size = Length.FromPoints(54);
    paragraph.Properties.DefaultRunProperties.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF"));
}

_ = Animate(slide, box, AnimationPreset.FadeAndZoom, 0.2, 0.8);

deck.Save("wave.pptx");
Console.WriteLine(formula.ToUnicodeMath());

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
