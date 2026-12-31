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
using PowerSharp.SmartArt;
using PowerSharp.Transitions;
using System.Text.Json;

// Each slide says in one word what it wants, and the library picks the effects. Swap two of the intents that move text.
using var deck = Presentation.Create();
Page(AnimationIntent.IntroduceTitle, "5B2EFF", "CBBCFF", slide => Text(slide, Box(66, 240, 1140, 300), "Ladies and gentlemen,\nthe title.", 76, "FFFFFF"), seconds: 1.5);
Page(AnimationIntent.RevealBulletsOneByOne, "FFD23F", "8A6400", slide => Text(slide, Box(66, 200, 1140, 420), "Get up\nGet coffee\nGet up again", 76, "3A2A00"), gap: 0.6);
Page(AnimationIntent.FadeEverythingIn, "10163A", "8E9BE8", Ghosts, seconds: 0.7);
Page(AnimationIntent.EmphasizeShape, "DFF5EA", "2F7D5B", Button, gap: 0.5, times: 3);
Page(AnimationIntent.FocusThenDim, "DCEBFF", "3563A8", slide => Text(slide, Box(66, 170, 1140, 480), "One sheep\nTwo sheep\nThree sheep\nZzz", 68, "10264D"), gap: 0.6);
Page(AnimationIntent.BuildChartBySeries, "0B3D3A", "7FD6C4", Pizza, seconds: 1.5, gap: 0.5);
Page(AnimationIntent.SequenceSmartArtNodes, "FFDCE5", "B0476B", Plant, gap: 0.5);
deck.Save("one-word.pptx");

// One slide: the name of the intent, something to look at, and the intent. A gap means that nobody has to click.
void Page(AnimationIntent intent, string background, string label, Func<Slide, Shape?> draw, double? seconds = null, double? gap = null, int times = 1)
{
    Slide slide = Blank(deck, background);
    string name = JsonNamingPolicy.CamelCase.ConvertName(intent.ToString());
    _ = Text(slide, Box(72, 56, 1130, 70), name, 40, label, "JetBrains Mono");
    Shape? target = draw(slide);
    var options = new AnimationIntentOptions
    {
        Duration = seconds is null ? null : TimeSpan.FromSeconds(seconds.Value),
        IsAutomatic = gap is not null,
        Gap = TimeSpan.FromSeconds(gap ?? 0),
    };
    Console.WriteLine($"{name}: {string.Join(", ", AnimationIntents.Expand(slide, intent, target, options).Select(effect => effect.Effect.Value))}");
    for (int i = 0; i < times; i++)
    {
        _ = AnimationIntents.Apply(slide, intent, target, options);
    }

    Next(slide, TransitionKind.Push, 0.7, 5, new SideDirectionOptions(SideDirection.Up));
}

// The intent of this slide is about everything on it, so there is no target.
static Shape? Ghosts(Slide slide)
{
    foreach ((double x, double y, double width) in ((double, double, double)[])[(130, 250, 234), (480, 330, 180), (720, 190, 306)])
    {
        VectorShape ghost = Shape(slide, PresetShape.Rectangle, Box(x, y, width, width * 210 / 180), Solid("F4F1FF"));
        ghost.Geometry = CustomGeometry.FromSvgPathData(
            "M10 200 V90 A80 80 0 0 1 170 90 V200 L143 176 L117 200 L90 176 L63 200 L37 176 Z M58 78 A11 15 0 1 0 58 108 A11 15 0 1 0 58 78 Z M122 78 A11 15 0 1 0 122 108 A11 15 0 1 0 122 78 Z",
            new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 180, 210) });
    }

    _ = Text(slide, Box(1030, 480, 220, 110), "Boo.", 56, "F4F1FF");
    return null;
}

static Shape Button(Slide slide)
{
    VectorShape button = Shape(slide, PresetShape.Ellipse, Box(400, 220, 480, 380), Solid("FF3B3F"), LineProperties.Solid(ColorSpec.FromHex("B3161F"), Length.FromPoints(14)));
    return Say(button, "Do not\npress", 56, "FFFFFF");
}

static Shape Pizza(Slide slide)
{
    ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(60, 150, 1160, 530), new NewChartData(
        ["Mon", "Tue", "Wed", "Thu", "Fri"], [new NewChartSeries("Pizza, planned", [1, 1, 1, 1, 1]), new NewChartSeries("Pizza, eaten", [1, 2, 2, 5, 8])]));
    frame.AltText = "Slices of pizza, planned and eaten. On Friday it is eight.";
    Chart chart = frame.Chart;
    chart.RemoveTitle();
    _ = chart.ShowLegend(LegendPosition.Bottom);
    (chart.TextFormat.DefaultRun.Size, chart.TextFormat.DefaultRun.Fill, chart.TextFormat.DefaultRun.Latin) = (Length.FromPoints(22), Solid("D9F5EE"), new TextFont("Archivo"));
    (chart.Series[0].Format.Fill, chart.Series[1].Format.Fill) = (Solid("3B8F82"), Solid("FFB627"));
    var columns = (BarChartGroup)chart.PlotArea.Groups[0];
    (columns.GapWidth, columns.Overlap) = (50, 0);
    ChartAxis values = chart.PlotArea.Axes.First(axis => axis.Kind == AxisKind.Value);
    values.SetGridlines(major: false, minor: false);
    values.TickLabelPosition = TickLabelPosition.None;
    return frame;
}

// The diagram takes its color from the theme of the deck.
Shape Plant(Slide slide)
{
    deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromHex("D6336C");
    return slide.Shapes.Shapes.AddSmartArt(Box(72, 170, 1136, 460), SmartArtLayout.BasicProcess, new SmartArtCreateOptions
    {
        Nodes = [new SmartArtNodeSpec("Buy a plant"), new SmartArtNodeSpec("Water it"), new SmartArtNodeSpec("Forget it")],
    });
}

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color, string font = "Archivo") =>
    Say(slide.Shapes.Shapes.AddTextBox(place), text, size, color, font);

// Puts words into a shape. The size is in points, as in PowerPoint.
static VectorShape Say(VectorShape shape, string text, double size, string color, string font = "Archivo")
{
    shape.TextBody!.SetText(text);
    foreach (Run run in shape.TextBody.Paragraphs.SelectMany(paragraph => paragraph.Runs))
    {
        (run.Properties.Size, run.Properties.Bold) = (Length.FromPoints(size), true);
        (run.Properties.Fill, run.Properties.Latin) = (Solid(color), new TextFont(font));
    }

    return shape;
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

static VectorShape Shape(Slide slide, PresetShape form, Rect2D place, Fill fill, LineProperties? line = null)
{
    VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, place);
    shape.Format.Fill = fill;
    shape.Format.Line = line ?? new LineProperties { Fill = Fill.None };
    return shape;
}

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
