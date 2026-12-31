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

// What happens at the bus stop: the minute, the price that it leads to, and the news. Write your own news.
(int Minute, double Price, string News)[] events = [(0, 4, ""), (9, 9, "First drop"), (18, 15, "Someone sneezes"), (30, 38, "Hail"), (36, 30, ""), (42, 3, "Bus")];

using var deck = Presentation.Create();
Slide slide = Blank(deck, "1B263B");
Next(slide, TransitionKind.Fade, 0.6, 9);

// The rain: sheets of lines that fall by exactly their own height, again and again.
var random = new Random(8);
for (int sheet = 0; sheet < 2; sheet++)
{
    string drops = string.Concat(Enumerable.Range(0, 60).Select(_ => (X: random.Next(1280), Y: random.Next(660))).Select(drop => $"M{drop.X} {drop.Y} L{drop.X - 8} {drop.Y + 44} "));
    foreach (double top in (double[])[-720, 0])
    {
        VectorShape rain = Draw(slide, Box(0, top, 1280, 720), drops, Fill.None, Line(sheet == 0 ? "4A6FA5" : "6C93C7", sheet == 0 ? 2 : 3));
        AnimationEffect falling = Move(slide, rain, 0, sheet == 0 ? 1.1 : 0.7, (0, 720));
        (falling.Timing.Accelerate, falling.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
        Forever(falling, back: false);
        _ = Animate(slide, rain, AnimationPreset.Fade, 6.6, 1.4, EffectClass.Exit);
    }
}

_ = Text(slide, Box(56, 26, 1100, 100), "Price of one umbrella", 80, "FFFFFF");
_ = Text(slide, Box(60, 122, 900, 44), "Bus stop, 08:00 to 08:42, in coins", 28, "C9D8EE");

// One candle for every three minutes: open, high, low and close.
double[] prices = [.. Enumerable.Range(0, 15).Select(i => PriceAt(i * 3) + (random.NextDouble() * 1.6))];
NewChartSeries Series(string name, Func<int, double> value) => new(name, [.. Enumerable.Range(0, 14).Select(i => (double?)Math.Round(value(i), 1))]);
Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.OpenHighLowClose, Box(40, 170, 1200, 530), new NewChartData(
    [.. Enumerable.Range(0, 14).Select(i => $"08:{i * 3:00}")],
    [
        Series("Open", i => prices[i]), Series("High", i => Math.Max(prices[i], prices[i + 1]) + 1 + (random.NextDouble() * 2)),
        Series("Low", i => Math.Max(0.5, Math.Min(prices[i], prices[i + 1]) - 1 - random.NextDouble())), Series("Close", i => prices[i + 1]),
    ])).Chart;
chart.RemoveTitle();
chart.HideLegend();
(chart.TextFormat.DefaultRun.Size, chart.TextFormat.DefaultRun.Fill) = (Pixels(24), Solid("9DB4D3"));
foreach (ChartAxis axis in chart.PlotArea.Axes)
{
    axis.Format.Line = new LineProperties { Fill = Fill.None };
    axis.MajorGridlines?.Format.Line = Line("33435F", 2);
    if (axis.Kind != AxisKind.Value)
    {
        axis.TickLabelSkip = 3;
    }
    else
    {
        (axis.Scaling, axis.MajorUnit) = (new AxisScaling(Minimum: 0, Maximum: 50), 10);
    }
}

var stock = (StockChartGroup)chart.PlotArea.Groups[0];
stock.ShowHighLowLines().Format.Line = Line("FFFFFF", 4);
UpDownBars bars = stock.ShowUpDownBars();
bars.GapWidth = 60;
(bars.UpBars.Fill, bars.DownBars.Fill) = (Solid("06D6A0"), Solid("EF476F"));

AnimationSequence effects = slide.GetOrCreateTiming().MainSequence;
_ = effects.AddEffect(chart.Frame, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Left, EffectClass.Entrance), EffectTrigger.WithPrevious,
    new EffectOptions { Delay = TimeSpan.FromSeconds(0.8), Duration = TimeSpan.FromSeconds(5) });

// The layout of the chart says where each minute and each price is drawn.
ChartBox plot = chart.Frame.GetActualLayout().PlotAreaInner;
foreach ((int minute, _, string news) in events.Where(item => item.News != ""))
{
    double x = 40 + plot.X.ToPixels() + (plot.Width.ToPixels() * minute / 42);
    double high = chart.Series[1].Points[Math.Min(13, minute / 3)].Value.Number;
    double y = 170 + plot.Y.ToPixels() + (plot.Height.ToPixels() * (1 - (high / 50))), width = 56 + (news.Length * 15);
    VectorShape label = Rounded(slide, Box(Math.Min(x + 40, 1240) - width, y - 64, width, 52), 26, Solid("FFD166"));
    label.TextBody!.SetText(news);
    Run words = label.TextBody.Paragraphs[0].Runs.First();
    (words.Properties.Size, words.Properties.Bold, words.Properties.Fill, words.Properties.Latin) = (Pixels(26), true, Solid("1B263B"), new TextFont("Archivo"));
    _ = Animate(slide, label, AnimationPreset.Fade, 0.8 + (5.0 * minute / 42), 0.3);
}

// Then the sun comes out, and the market is somewhere else.
Slide sunny = Blank(deck, "4CC9F0");
sunny.Background.SetFill(Gradient(90, "4CC9F0", "BDEBFA"));
Next(sunny, TransitionKind.Fade, 1, 5.5);
VectorShape rays = Shape(sunny, PresetShape.Star24, Box(330, 150, 620, 620), Solid("FFE066"));
Forever(Animate(sunny, rays, AnimationPreset.Spin, 0, 3, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(30) }));
_ = Shape(sunny, PresetShape.Ellipse, Box(440, 260, 400, 400), Solid("FFB703"));
_ = Draw(sunny, Box(560, 540, 160, 60), "M10 10 Q80 70 150 10", Fill.None, Line("1B263B", 12));
VectorShape glasses = Draw(sunny, Box(450, 380, 380, 130), "M0 10 L380 10 L380 26 L364 26 C364 140 210 140 206 34 L174 34 C170 140 16 140 16 26 L0 26 Z", Solid("1B263B"));
_ = sunny.GetOrCreateTiming().MainSequence.AddEffect(glasses, EffectPresets.Resolve(AnimationPreset.Fly, AnimationVariant.Top, EffectClass.Entrance), EffectTrigger.WithPrevious,
    new EffectOptions { Delay = TimeSpan.FromSeconds(1.2), Duration = TimeSpan.FromSeconds(0.6) });
_ = Text(sunny, Box(0, 30, 1280, 120), "Now selling: sunglasses.", 88, "1B263B", alignment: ParagraphAlignment.Center);

deck.Save("umbrella-exchange.pptx");

double PriceAt(double minute)
{
    int next = Math.Max(1, Array.FindIndex(events, item => item.Minute >= minute));
    double part = (minute - events[next - 1].Minute) / (events[next].Minute - events[next - 1].Minute);
    return events[next - 1].Price + (part * (events[next].Price - events[next - 1].Price));
}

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

static GradientFill Gradient(double degrees, params string[] colors) => Fill.LinearGradient(
    Angle.FromDegrees(degrees),
    [.. colors.Select((color, i) => new GradientStop(Ratio.FromFraction((double)i / (colors.Length - 1)), ColorSpec.FromHex(color)))]);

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

// A shape from the path data of SVG. The numbers of the path are pixels in the frame of the shape.
static VectorShape Draw(Slide slide, Rect2D place, string path, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, place);
    var frame = new SvgViewBox(0, 0, place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = frame });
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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

// Moves a shape along points, which are pixels away from where it stands.
static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, params (double X, double Y)[] points)
{
    var path = new MotionPathBuilder().MoveTo(SlidePoint.Zero);
    foreach ((double x, double y) in points)
    {
        path = path.LineTo(new SlidePoint(x / 1280, y / 720));
    }

    return Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions { Path = path.End().Build() });
}

// Goes on until the slide ends, there and back.
static void Forever(AnimationEffect effect, bool back = true)
{
    effect.Timing.AutoReverse = back;
    effect.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
