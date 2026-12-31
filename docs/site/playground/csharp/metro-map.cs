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
slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("F7F5EE")));
_ = Text(slide, Box(56, 44, 760, 80), "How an idea gets out of the door", 46, "14213D");

// A line is a color and the points where it bends.
Line("E63946", "M80 230 L360 230 L520 390 L820 390 L940 270 L1200 270");
Line("1D7CF2", "M80 390 L300 390 L420 510 L700 510 L820 390 L1010 580 L1200 580");
Line("2A9D5B", "M190 640 L560 640 L700 510 L940 270 L1040 170 L1200 170");

Station(130, 230, "Sketch");
Station(280, 230, "Argue");
Station(130, 390, "Listen");
Station(290, 640, "Budget");
Station(470, 640, "Lawyers");
Station(560, 510, "Build");
Station(620, 390, "Name it");
Station(700, 510, "Test", big: true, right: 50, down: 36);
Station(820, 390, "Show it", big: true, right: -46);
Station(940, 270, "Decide", big: true, right: -46);
Station(1100, 170, "Paper");
Station(1100, 270, "Party");
Station(1100, 580, "Next idea");

// A train for each line. It starts at the first point and goes back and forth. The numbers are seconds.
Train("E63946", 9, (80, 230), (360, 230), (520, 390), (820, 390), (940, 270), (1200, 270));
Train("1D7CF2", 11, (80, 390), (300, 390), (420, 510), (700, 510), (820, 390), (1010, 580), (1200, 580));
Train("2A9D5B", 7, (190, 640), (560, 640), (700, 510), (940, 270), (1040, 170), (1200, 170));

deck.Save("metro.pptx");

void Line(string color, string path)
{
    LineProperties line = new()
    {
        Fill = Fill.Solid(ColorSpec.FromHex(color)),
        Width = Pixels(15),
        Join = LineJoin.Round,
        Cap = LineCap.Round,
    };
    _ = Draw(slide, path, Fill.None, line);
}

void Train(string color, double seconds, params (double X, double Y)[] stops)
{
    VectorShape train = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Box(stops[0].X - 24, stops[0].Y - 14, 48, 28));
    train.Format.Fill = Fill.Solid(ColorSpec.FromHex("14213D"));
    train.Format.Line = LineProperties.Solid(ColorSpec.FromHex(color), Pixels(6));

    // The path of a shape begins where the shape is, and its numbers are parts of the slide.
    var path = new MotionPathBuilder().MoveTo(SlidePoint.Zero);
    foreach ((double x, double y) in stops.Skip(1))
    {
        path = path.LineTo(new SlidePoint((x - stops[0].X) / 1280, (y - stops[0].Y) / 720));
    }

    AnimationEffect ride = slide.GetOrCreateTiming().MainSequence.AddEffect(
        train, EffectPresets.Resolve(AnimationPreset.MotionUser), EffectTrigger.WithPrevious, new EffectOptions { Path = path.End().Build(), Duration = TimeSpan.FromSeconds(seconds) });
    ride.Timing.AutoReverse = true;
    ride.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}

void Station(double x, double y, string name, bool big = false, double right = 0, double down = -58)
{
    double radius = big ? 19 : 12;
    VectorShape stop = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
    stop.Format.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF"));
    stop.Format.Line = LineProperties.Solid(ColorSpec.FromHex("14213D"), Pixels(big ? 6 : 5));
    VectorShape label = Text(slide, Box(x - 90 + right, y + down - (big ? 6 : 0), 180, 40), name, big ? 25 : 22, "14213D");
    label.TextBody!.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Center;
}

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
