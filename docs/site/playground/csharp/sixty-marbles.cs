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
using PowerSharp.Transitions;

// The chance that a marble goes right at a pin. Try 0.7.
const double Right = 0.5;
const int Marbles = 60, Rows = 10;

using var deck = Presentation.Create();
Slide slide = Blank(deck, "101418");
Next(slide, TransitionKind.Fade, 0.5, 13.5);

// Every marble decides at every pin. The number of times it went right is its pile.
var random = new Random(44);
bool[][] turns = [.. Enumerable.Range(0, Marbles).Select(_ => Enumerable.Range(0, Rows).Select(_ => random.NextDouble() < Right).ToArray())];
int[] piles = [.. Enumerable.Range(0, Rows + 1).Select(pile => turns.Count(turn => turn.Count(right => right) == pile))];

const double Middle = 800, Step = 76, Top = 66, Fall = 27, Floor = 664;
double size = Math.Min(20, 300.0 / piles.Max());

// A real chart of the same numbers. One marble is as high as one unit of its axis, so the columns fit the piles.
const double Height = 340;
Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(Middle - (Step * 5.5), Floor - Height, Step * 11, Height), new NewChartData(
    [.. piles.Select((_, pile) => $"{pile}")], [new NewChartSeries("Marbles", [.. piles.Select(count => (double?)count)])])).Chart;
chart.RemoveTitle();
chart.HideLegend();
chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, X: 0, Y: 0, Width: 1, Height: 1);
foreach (ChartAxis axis in chart.PlotArea.Axes)
{
    axis.SetGridlines(false, false);
    axis.IsDeleted = true;
    if (axis.Kind == AxisKind.Value)
    {
        axis.Scaling = new AxisScaling(Minimum: 0, Maximum: Height / size);
    }
}

((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 40;
chart.Series[0].Format.Fill = Solid("FFFFFF", 0.25);
DataLabelSettings labels = chart.Series[0].GetOrCreateDataLabels();
(labels.ShowValue, labels.Position) = (true, DataLabelPosition.OutsideEnd);
(labels.TextFormat.DefaultRun.Size, labels.TextFormat.DefaultRun.Bold, labels.TextFormat.DefaultRun.Fill) = (Pixels(24), true, Solid("FFFFFF"));

for (int row = 0; row < Rows; row++)
{
    for (int pin = 0; pin <= row; pin++)
    {
        _ = Shape(slide, PresetShape.Ellipse, Box(Middle + ((pin - (row / 2.0)) * Step) - 5, Top + (row * Fall) - 5, 10, 10), Solid("D9A441"));
    }
}

_ = Rounded(slide, Box(Middle - (Step * 5.5), Floor, Step * 11, 8), 4, Solid("D9A441"));

string[] colors = ["FF5D5D", "4DD0E1", "FFF176"];
int[] height = new int[Rows + 1];
for (int i = 0; i < Marbles; i++)
{
    int pile = turns[i].Count(right => right);
    double endX = Middle + ((pile - (Rows / 2.0)) * Step), endY = Floor - (size * (height[pile]++ + 0.5));
    VectorShape marble = Shape(slide, PresetShape.Ellipse, Box(endX - (size / 2), endY - (size / 2), size, size), Solid(colors[i % 3]));

    // The marble stands where it ends. Its path begins above the first pin and hops from pin to pin.
    double x = Middle, y = Top - 14;
    var path = new MotionPathBuilder().MoveTo(At(x, -30)).LineTo(At(x, y));
    foreach (bool right in turns[i])
    {
        double next = x + (right ? Step / 2 : -Step / 2);
        path = path.CurveTo(At((x + next) / 2, y - 16), At(next, y - 8), At(next, y + Fall));
        (x, y) = (next, y + Fall);
    }

    double start = 0.2 + (i * 0.12);
    _ = Animate(slide, marble, AnimationPreset.Fade, start, 0.1);
    AnimationEffect fall = Animate(slide, marble, AnimationPreset.MotionUser, start, 1.7, EffectClass.MotionRoute, new EffectOptions { Path = path.LineTo(SlidePoint.Zero).End().Build() });
    (fall.Timing.Accelerate, fall.Timing.Decelerate) = (Ratio.FromFraction(0.3), Ratio.Zero);

    SlidePoint At(double px, double py) => new((px - endX) / 1280, (py - endY) / 720);
}

_ = Text(slide, Box(60, 60, 480, 40), $"{Marbles} marbles, {Rows} pins each", 26, "D9A441", "JetBrains Mono");
VectorShape title = Text(slide, Box(54, 104, 520, 360), "Nobody\ntold them\nto do this.", 86, "FFFFFF");
double done = 0.2 + (Marbles * 0.12) + 1.7;
AnimationSequence effects = slide.GetOrCreateTiming().MainSequence;
_ = effects.AddEffect(chart.Frame, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom, EffectClass.Entrance), EffectTrigger.WithPrevious,
    new EffectOptions { Delay = TimeSpan.FromSeconds(done), Duration = TimeSpan.FromSeconds(1) });
_ = Animate(slide, title, AnimationPreset.Fade, done + 0.8, 0.6);

deck.Save("sixty-marbles.pptx");

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static Slide Blank(Presentation deck, string color)
{
    Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
    slide.Background.SetFill(Solid(color));
    return slide;
}

static Fill Solid(string color, double opacity = 1) => Fill.Solid(ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)));

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color, string font = "Archivo", ParagraphAlignment alignment = ParagraphAlignment.Left)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.Alignment = alignment;
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Pixels(size);
            run.Properties.Bold = size > 40;
            run.Properties.Fill = Solid(color);
            run.Properties.Latin = new TextFont(font);
        }
    }

    return box;
}

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

static VectorShape Rounded(Slide slide, Rect2D place, double radius, Fill fill, LineProperties? line = null)
{
    VectorShape shape = Shape(slide, PresetShape.RoundRectangle, place, fill, line);
    double side = Math.Min(place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(100_000 * radius / side));
    return shape;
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
