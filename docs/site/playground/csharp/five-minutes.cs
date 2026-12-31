using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// Who says "five minutes", and how long it really took, seven times. Change the numbers of the programmer.
(string Who, double[] Minutes)[] people =
[
    ("Kettle", [3, 4, 4.6, 5, 5.4, 6, 7]),
    ("Train", [5, 6, 8, 10, 13, 16, 22]),
    ("Teenager", [12, 18, 22, 25, 31, 36, 44]),
    ("Parent at the door", [15, 21, 27, 34, 38, 46, 55]),
    ("Programmer", [18, 26, 38, 47, 56, 64, 76]),
];

using var deck = Presentation.Create();
Slide slide = Blank(deck, "FFF8E7");
Next(slide, TransitionKind.Fade, 0.5, 8.5);
_ = Text(slide, Box(56, 32, 1170, 100), "\"I will be there in five minutes.\"", 76, "2B2D42");
_ = Text(slide, Box(60, 128, 900, 44), "Who says it, and how many minutes it takes", 28, "6B6D80");

// A box and whisker chart takes every single number, and finds the middle, the box and the whiskers by itself.
var values = people.SelectMany(person => person.Minutes, (person, minutes) => (person.Who, minutes)).ToList();
Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.BoxAndWhisker, Box(40, 190, 1200, 510), new NewChartData(
    [.. values.Select(value => value.Who)], [new NewChartSeries("Minutes", [.. values.Select(value => (double?)value.minutes)])])).Chart;
chart.RemoveTitle();
chart.HideLegend();
(chart.TextFormat.DefaultRun.Size, chart.TextFormat.DefaultRun.Fill, chart.TextFormat.DefaultRun.Latin) = (Pixels(26), Solid("2B2D42"), new TextFont("Archivo"));
chart.Series[0].Format.Fill = Solid("FFB703");
chart.Series[0].Format.Line = Line("2B2D42", 4);
foreach (ChartAxis axis in chart.PlotArea.Axes)
{
    axis.SetGridlines(axis.Kind == AxisKind.Value, false);
    axis.MajorGridlines?.Format.Line = Line("EADFC4", 2);
    if (axis.Kind == AxisKind.Value)
    {
        (axis.Scaling, axis.MajorUnit) = (new AxisScaling(Minimum: 0, Maximum: 80), 20);
    }
}

// The layout says where the chart is drawn, so the red line lies exactly on 5.
ChartBox plot = chart.Frame.GetActualLayout().PlotAreaInner;
double left = 40 + plot.X.ToPixels(), five = 190 + plot.Y.ToPixels() + (plot.Height.ToPixels() * (1 - (5 / 80.0)));
VectorShape promise = Shape(slide, PresetShape.Rectangle, Box(left, five - 3, plot.Width.ToPixels(), 6), Solid("E63946"));
slide.Shapes.Shapes.SendToBack(promise);

WipeIn(promise, 0.6, 0.6);
WipeIn(chart.Frame, 1.4, 2.4);
VectorShape trust = Shape(slide, PresetShape.WedgeRoundRectangleCallout, Box(96, 392, 390, 104), Solid("E63946"));
trust.TextBody!.SetText("Trust the kettle.");
Run words = trust.TextBody.Paragraphs[0].Runs.First();
(words.Properties.Size, words.Properties.Bold, words.Properties.Fill, words.Properties.Latin) = (Pixels(46), true, Solid("FFFFFF"), new TextFont("Archivo"));
_ = Animate(slide, trust, AnimationPreset.Zoom, 4.4, 0.5);

deck.Save("five-minutes.pptx");

void WipeIn(Shape shape, double start, double seconds) => slide.GetOrCreateTiming().MainSequence.AddEffect(
    shape, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Left, EffectClass.Entrance), EffectTrigger.WithPrevious,
    new EffectOptions { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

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
