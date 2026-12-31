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
slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("08090F")));

// Each line hides what is behind it, so the rows look like hills. The day begins at the top, and a line takes a quarter of a second.
const double Beat = 0.25;
var random = new Random(3);
const int Rows = 30;
for (int row = 0; row < Rows; row++)
{
    double ground = 210 + (15.5 * row);
    double rush = Math.Exp(-Math.Pow((row - 9) / 4.0, 2)) + (0.9 * Math.Exp(-Math.Pow((row - 21) / 4.5, 2))) + 0.12;
    double shift = random.NextDouble() * 10;
    var path = new System.Text.StringBuilder($"M420 {ground:0.#}");
    for (int x = 430; x <= 1220; x += 10)
    {
        double middle = Math.Exp(-Math.Pow((x - 820) / 170.0, 2));
        double wave = Math.Abs(Math.Sin((x / 23.0) + shift) + (0.7 * Math.Sin((x / 11.0) - (shift * 2)))) + (random.NextDouble() * 0.5);
        path.Append($" L{x} {ground - (62 * rush * middle * wave) - (random.NextDouble() * 2):0.#}");
    }

    VectorShape line = Draw(slide, path.ToString(), Fill.Solid(ColorSpec.FromHex("08090F")),
        LineProperties.Solid(ColorSpec.FromHex(Mix("5EEAD4", "F472B6", (double)row / Rows)), Length.FromPoints(1.8)));
    _ = Animate(slide, line, AnimationPreset.Wipe, Beat * row, 1.1, AnimationVariant.Left);
}

_ = Text(slide, Box(56, 52, 1100, 90), "A day of noise on Mill Street", 58, "FFFFFF");
_ = Animate(slide, Text(slide, Box(60, 336, 320, 40), "08:40 school run", 21, "5EEAD4", "JetBrains Mono"), AnimationPreset.Fade, Beat * 9, 0.5);
_ = Animate(slide, Text(slide, Box(60, 520, 320, 40), "18:10 way home", 21, "F472B6", "JetBrains Mono"), AnimationPreset.Fade, Beat * 21, 0.5);
_ = Text(slide, Box(60, 632, 330, 60), "One line for each\n48 minutes", 21, "8A8FA3", "JetBrains Mono");

deck.Save("noise.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

// A shape from the path data of SVG, over the whole slide.
static VectorShape Draw(Slide slide, string path, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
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
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, AnimationVariant from = AnimationVariant.None, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, from, kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
