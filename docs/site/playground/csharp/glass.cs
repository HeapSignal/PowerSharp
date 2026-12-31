using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(35, "FFD9C2", "FFC4DC", "BFD4FF"));

// Soft lights drift behind the glass. The last two numbers say how far.
Light(180, 120, 420, "FF8A3D", 420, 160);
Light(1120, 640, 480, "2B6BFF", -460, -120);
Light(820, 90, 380, "FF4F9A", -260, 380);
Light(300, 690, 380, "FFD23D", 420, -260);

double electric = 34;

Card(72, 64, 660, 330);
_ = Text(slide, Box(104, 88, 560, 50), "Bikes out this morning", 28, "4A4458");
_ = Text(slide, Box(98, 134, 620, 170), "12,480", 142, "17161C");
_ = Text(slide, Box(104, 318, 580, 50), $"{electric:0} of 100 are electric", 28, "4A4458");

Card(764, 64, 444, 592);
ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.Doughnut, Box(790, 84, 392, 392), new NewChartData(
    ["Electric", "Pedal"], [new NewChartSeries("Share", [electric, 100 - electric])]));
_ = Animate(slide, frame, AnimationPreset.Wheel, 0.3, 1.6, AnimationVariant.Wheel1);
Chart ring = frame.Chart;
ring.RemoveTitle();
ring.HideLegend();
((DoughnutChartGroup)ring.PlotArea.Groups[0]).HoleSize = 72;
ring.Series[0].Points[0].GetOrCreateFormat().Format.Fill = Gradient(60, "FF3D7F", "FF8A3D");
ring.Series[0].Points[1].GetOrCreateFormat().Format.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF"));
VectorShape share = Text(slide, Box(790, 226, 392, 110), $"{electric:0}%", 92, "17161C");
_ = Animate(slide, share, AnimationPreset.FadeAndZoom, 1.6, 0.5);
share.TextBody!.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Center;
_ = Text(slide, Box(800, 510, 372, 130), "Batteries are swapped at night, when power costs least", 27, "4A4458");

Card(72, 426, 660, 230);
double[] hours = [18, 34, 62, 96, 128, 104, 70, 52, 48, 60, 82, 74];
for (int i = 0; i < hours.Length; i++)
{
    VectorShape bar = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(108 + (50 * i), 606 - hours[i], 30, hours[i]));
    bar.Format.Fill = hours[i] == hours.Max() ? Gradient(90, "FF3D7F", "FF8A3D") : Fill.Solid(ColorSpec.FromHex("2B2A33"));
    bar.Format.Line = new LineProperties { Fill = Fill.None };
    _ = Animate(slide, bar, AnimationPreset.Wipe, 0.8 + (0.12 * i), 0.6, AnimationVariant.Bottom);
}

deck.Save("bikes.pptx");

void Light(double x, double y, double radius, string color, double right, double down)
{
    VectorShape light = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
    var center = new RelativeRect(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50));
    light.Format.Fill = Fill.PathGradient(PathShadeKind.Circle, center,
        new GradientStop(Ratio.Zero, See(color, 0.9)), new GradientStop(Ratio.FromPercent(68), See(color, 0)), new GradientStop(Ratio.One, See(color, 0)));
    light.Format.Line = new LineProperties { Fill = Fill.None };

    MotionRoute path = new MotionPathBuilder().MoveTo(SlidePoint.Zero).LineTo(new SlidePoint(right / 1280, down / 720)).End().Build();
    EffectTiming drift = Animate(slide, light, AnimationPreset.MotionUser, 0, 5, kind: EffectClass.MotionRoute, options: new EffectOptions { Path = path }).Timing;
    (drift.AutoReverse, drift.Repeat) = (true, EffectRepeat.UntilEndOfSlide);
}

void Card(double x, double y, double width, double height)
{
    VectorShape card = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(x, y, width, height));
    card.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(9000 * 330 / Math.Min(width, height)));
    card.Format.Fill = Fill.LinearGradient(
        Angle.FromDegrees(60), new GradientStop(Ratio.Zero, See("FFFFFF", 0.82)), new GradientStop(Ratio.One, See("FFFFFF", 0.52)));
    card.Format.Line = LineProperties.Solid(See("FFFFFF", 0.9), Length.FromPoints(1.5));
}

static ColorSpec See(string color, double alpha) => ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(alpha));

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
