using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// Your name. Nobody will be able to read it, as with every signature.
const string Name = "Billie Fields";

// The pen. Try InkEffect.None, Lava, Galaxy, Gold or RainbowGlitter.
const InkEffect Effect = InkEffect.None;

using var deck = Presentation.Create();
Slide slide = Blank(deck, "F15BB5");
_ = Shape(slide, PresetShape.Rectangle, Box(0, 560, 1280, 160), Solid("9B2A73"));

VectorShape paper = Rounded(slide, Box(70, 50, 760, 620), 10, Solid("FFFDF7"));
paper.Format.Effects = Shadow("4A0D36", 0.45, 40, 16);
_ = Text(slide, Box(130, 96, 640, 60), "CONTRACT", 30, "9B2A73", "JetBrains Mono");
_ = Text(slide, Box(126, 160, 660, 220), "I will water\nthe plant.", 92, "2B0A20");
_ = Shape(slide, PresetShape.Rectangle, Box(136, 566, 630, 4), Solid("2B0A20"));
_ = Text(slide, Box(130, 612, 640, 44), Name, 26, "9B2A73", "JetBrains Mono");

// Ink is not a picture. It is points, and each has a place, a pressure and a time.
var pen = new InkPen(null, ColorSpec.FromHex("3A0CA3"), Pixels(9), Pixels(9), InkTip.Ellipse, Ratio.Zero, false, false, true, true, Effect, null);
var marker = pen with { Color = ColorSpec.FromHex("FEE440"), Width = Pixels(46), Height = Pixels(46), Transparency = Ratio.FromPercent(45), IsHighlighter = true, Effect = InkEffect.None };
double time = 0.7;
Write(marker, 0.45, [.. Enumerable.Range(0, 25).Select(i => (356 + (i * 8.6), 222 + (3 * Math.Sin(i * 0.4)), 0.8))]);
time += 0.4;

// Every letter is a loop: high for a tall one, low for one with a tail, and as wide as its number in the alphabet says.
double x = 170;
double scale = Math.Min(1.3, 520 / (Name.Length * 34.0));
List<(double X, double Y, double Pressure)[]> dots = [];
foreach (string word in Name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
{
    List<(double, double, double)> stroke = [];
    foreach (char letter in word)
    {
        bool capital = char.IsUpper(letter);
        double height = scale * (capital ? 118 : "bdfhklt".Contains(letter) ? 92 : "gjpqyz".Contains(letter) ? -70 : 36);
        double width = scale * (capital ? 52 : 24 + (letter % 4 * 5));
        double loop = scale * (capital ? 40 : "imnruvw".Contains(letter) ? -7 : 14);
        for (int step = 0; step < 24; step++)
        {
            double turn = step / 24.0;
            double wave = Math.Sin(turn * 2 * Math.PI);
            stroke.Add((x + (width * turn) + (loop * wave), 548 - (height * (1 - Math.Cos(turn * 2 * Math.PI)) / 2), 0.55 - (0.4 * wave)));
        }

        if (letter is 'i' or 'j')
        {
            dots.Add([(x + (width * 0.6), 482, 1), (x + (width * 0.6) + 5, 480, 1)]);
        }
        else if (letter is 't')
        {
            dots.Add([(x - 14, 486, 0.6), (x + 40, 480, 0.4)]);
        }

        x += width;
    }

    Write(pen, word.Length * 0.14, [.. stroke]);
    x += 26 * scale;
}

dots.ForEach(dot => Write(pen, 0.06, dot));
Write(pen, 0.45, [.. Enumerable.Range(0, 40).Select(i => (150 + ((x - 110) * i / 40), 600 - (18 * Math.Sin(i * 0.1)) - (i * 0.6), 0.9 - (i * 0.02)))]);

// The plant hangs its leaves until the contract is signed. A leaf turns around the middle of its frame, which is at the pot.
(double Hangs, double Stands, double Size)[] leaves = [(-118, -58, 0.7), (112, 56, 0.7), (-104, -28, 0.85), (100, 26, 0.85), (90, 0, 1)];
foreach ((double hangs, double stands, double length) in leaves)
{
    VectorShape leaf = Draw(slide, Box(750, 170, 560, 560), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M280 280 C{280 - (60 * length)} {280 - (90 * length)} {280 - (40 * length)} {280 - (190 * length)} 280 {280 - (230 * length)} C{280 + (40 * length)} {280 - (190 * length)} {280 + (60 * length)} {280 - (90 * length)} 280 280 Z"), Gradient(90, "00F5D4", "00A896"));
    leaf.Transform = leaf.Transform! with { Rotation = Angle.FromDegrees(hangs) };
    _ = Animate(slide, leaf, AnimationPreset.Spin, time + 0.3, 0.9, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(stands - hangs) });
}

_ = Draw(slide, Box(940, 440, 180, 190), "M0 0 L180 0 L180 44 L164 44 L146 176 Q144 190 128 190 L52 190 Q36 190 34 176 L16 44 L0 44 Z", Solid("FB5607"));
_ = Shape(slide, PresetShape.Rectangle, Box(956, 484, 148, 8), Solid("C63F00"));
VectorShape bubble = Draw(slide, Box(880, 40, 300, 130), "M36 0 L264 0 Q300 0 300 36 L300 64 Q300 100 264 100 L170 100 L148 128 L130 100 L36 100 Q0 100 0 64 L0 36 Q0 0 36 0 Z", Solid("FFFDF7"));
_ = Animate(slide, bubble, AnimationPreset.Zoom, time + 1.6, 0.25);
_ = Animate(slide, Text(slide, Box(880, 54, 300, 70), "Finally.", 52, "2B0A20", alignment: ParagraphAlignment.Center), AnimationPreset.Zoom, time + 1.6, 0.25);
Next(slide, TransitionKind.Fade, 0.5, time + 5);
deck.Save("sign-here.pptx");

// Each stroke is an ink shape that is wiped in as fast as the pen moved.
void Write(InkPen brush, double seconds, (double X, double Y, double Pressure)[] points)
{
    InkPoint[] samples = [.. points.Select((point, i) => new InkPoint(Pixels(point.X), Pixels(point.Y), (float)(point.Pressure * 32767), TimeSpan.FromSeconds(seconds * i / points.Length)))];
    InkShape ink = slide.Shapes.Shapes.AddInk([new InkStroke(null, brush, samples, TimeSpan.FromSeconds(time), TimeSpan.FromSeconds(seconds))]);
    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(ink, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Left, EffectClass.Entrance), EffectTrigger.WithPrevious,
        new EffectOptions { Delay = TimeSpan.FromSeconds(time), Duration = TimeSpan.FromSeconds(seconds) });
    time += seconds + 0.12;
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

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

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
