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

// The guests of a week. Change a number, and its column follows. The note reads the one of Thursday evening.
string[] days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
double?[] day = [120, 140, 180, 150, 210, 380, 410];
double?[] evening = [60, 80, 95, 470, 260, 300, 190];

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Gradient(60, (0, "06222A"), (1, "0F545A")));
_ = Text(slide, Box(0.7, 0.5, 11.5, 1.2), "Thursday nights fill the museum", 50, "F4FAF8");

ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(0.5, 1.9, 12.3, 5.2), new NewChartData(
    days, [new NewChartSeries("Day", day), new NewChartSeries("Evening", evening)]));
frame.AltText = "Visitors by day. Thursday evening is the busiest time of the week.";

// Take away what nobody needs to read: the title, the grid and the numbers at the side.
Chart chart = frame.Chart;
chart.RemoveTitle();
_ = chart.ShowLegend(LegendPosition.Bottom);
ChartAxis values = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
values.SetGridlines(major: false, minor: false);
values.TickLabelPosition = TickLabelPosition.None;

chart.TextFormat.DefaultRun.Size = Length.FromPoints(17);
chart.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromHex("9CC4C1"));
chart.TextFormat.DefaultRun.Latin = new TextFont("Archivo");

var columns = (BarChartGroup)chart.PlotArea.Groups[0];
columns.GapWidth = 60;
columns.Overlap = 0;
chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromHex("2F7F83"));
chart.Series[1].Format.Fill = Gradient(90, (0, "FFD9A0"), (0.5, "FF8A5C"), (1, "7A3F56"));

// The note stands over Thursday evening, and says its number.
VectorShape note = Text(slide, Box(5.49, 1.708, 2.917, 0.542), $"{evening[3]} guests", 24, "FFD9A0", ParagraphAlignment.Center);

// The columns grow, and then the note drops in.
_ = Animate(slide, frame, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), 0.3, 1.8);
_ = Animate(slide, note, EffectPresets.Resolve(AnimationPreset.Bounce), 2.1, 1.2);

deck.Save("chart.pptx");

// Places and sizes in inches, on a slide of 13.333 by 7.5.
static Rect2D Box(double x, double y, double width, double height) =>
    new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));

static Fill Gradient(double degrees, params (double Position, string Color)[] stops) => Fill.LinearGradient(
    Angle.FromDegrees(degrees), [.. stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), ColorSpec.FromHex(stop.Color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color, ParagraphAlignment alignment = ParagraphAlignment.Left)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.Alignment = alignment;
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
