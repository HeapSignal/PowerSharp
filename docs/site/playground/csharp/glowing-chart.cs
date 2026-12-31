using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(60, "0B0B14", "191433"));

string[] months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
double[] thisYear = [1.9, 2.3, 2.1, 2.8, 2.6, 3.3, 3.1, 3.9, 3.6, 4.4, 4.1, 4.3];
double[] lastYear = [1.5, 1.6, 1.8, 1.7, 2.0, 1.9, 2.1, 2.2, 2.0, 2.3, 2.2, 2.5];

_ = Text(slide, Box(72, 54, 620, 60), "Night radio, hours heard", 28, "A9A6C9");
// The number counts with the line: one text for each month. All but the last wait above the slide, where nobody sees them.
const double Seconds = 4;
for (int month = 1; month <= 12; month++)
{
    bool last = month == 12;
    double start = Seconds * (month - 1) / 12;
    VectorShape total = Text(slide, Box(66, last ? 92 : -308, 900, 170), $"{thisYear.Take(month).Sum():0.0} million", 112, "FFFFFF");
    if (last)
    {
        _ = Animate(slide, total, AnimationPreset.Fade, start, 0.02);
        Animate(slide, total, AnimationPreset.GrowShrink, Seconds + 0.1, 0.2, kind: EffectClass.Emphasis, options: new EffectOptions { Amount = Ratio.FromPercent(106) }).Timing.AutoReverse = true;
    }
    else
    {
        _ = Animate(slide, total, AnimationPreset.MotionUser, start, 0.01, kind: EffectClass.MotionRoute, options: new EffectOptions { Path = new MotionPathBuilder().MoveTo(SlidePoint.Zero).LineTo(new SlidePoint(0, 400 / 720.0)).End().Build() });
        _ = Animate(slide, total, AnimationPreset.Fade, start + (Seconds / 12), 0.02, kind: EffectClass.Exit);
    }
}

ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.Line, Box(44, 268, 1192, 420), new NewChartData(
    months, [new NewChartSeries("This year", [.. thisYear]), new NewChartSeries("Last year", [.. lastYear])]));
_ = Animate(slide, frame, AnimationPreset.Wipe, 0, Seconds, AnimationVariant.Left);
Chart chart = frame.Chart;
chart.RemoveTitle();
chart.HideLegend();
chart.TextFormat.DefaultRun.Size = Length.FromPoints(17);
chart.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromHex("8C89AD"));

Style(chart.Series[0], "FF5C39", 7);
Style(chart.Series[1], "57547A", 4);
// The light around the line.
chart.Series[0].Format.Effects = new EffectList
{
    Glow = new Glow(ColorSpec.FromHex("FF5C39").WithAlpha(Ratio.FromPercent(45)), Length.FromPoints(16)),
};

foreach (ChartAxis axis in chart.PlotArea.Axes)
{
    axis.Format.Line = new LineProperties { Fill = Fill.None };
    if (axis.Kind == AxisKind.Value)
    {
        axis.MajorUnit = 1;
    }

    axis.MajorGridlines?.Format.Line = LineProperties.Solid(ColorSpec.FromHex("2A2747"), Length.FromPoints(1));
}

deck.Save("radio.pptx");

static void Style(DataSeries series, string color, double width)
{
    series.Smooth = true;
    series.Format.Line = LineProperties.Solid(ColorSpec.FromHex(color), Length.FromPoints(width));
    series.Marker?.Symbol = MarkerSymbol.None;
}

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
