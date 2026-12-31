using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// How high the knees go, in pixels.
const double Knees = 60;

using var deck = Presentation.Create();
Slide first = Blank(deck, "7A1E2C");
_ = Shape(first, PresetShape.Ellipse, Box(330, 40, 620, 640), Fill.PathGradient(PathShadeKind.Circle, GradientFocus.Center,
    new GradientStop(Ratio.Zero, ColorSpec.FromHex("FFE9B8")), new GradientStop(Ratio.FromPercent(38), ColorSpec.FromHex("FFE9B8")), new GradientStop(Ratio.FromPercent(70), ColorSpec.FromHex("FFE9B8").WithAlpha(Ratio.Zero)), new GradientStop(Ratio.One, ColorSpec.FromHex("FFE9B8").WithAlpha(Ratio.Zero))));
_ = Shape(first, PresetShape.Rectangle, Box(0, 640, 1280, 80), Solid("D9A05B"));
for (int i = 0; i < 6; i++)
{
    _ = Shape(first, PresetShape.Rectangle, Box(i < 3 ? i * 56 : 1112 + ((i - 3) * 56), 0, 56, 720), Gradient(0, "5E0F1C", "C22A40", "5E0F1C"));
}

// The puppet is circles, and lines that are tied to them.
var joints = new Dictionary<string, (double X, double Y)>
{
    ["cross left"] = (500, 60), ["cross"] = (640, 60), ["cross right"] = (780, 60),
    ["head"] = (640, 220), ["neck"] = (640, 290), ["hips"] = (640, 430),
    ["left elbow"] = (560, 340), ["left hand"] = (500, 270), ["right elbow"] = (720, 340), ["right hand"] = (780, 270),
    ["left knee"] = (600, 520), ["left foot"] = (590, 620), ["right knee"] = (680, 520), ["right foot"] = (690, 620),
};
var circles = new Dictionary<string, VectorShape>();
foreach ((string name, (double x, double y)) in joints)
{
    double size = name == "head" ? 96 : name.StartsWith("cross", StringComparison.Ordinal) ? 16 : name == "hips" ? 44 : 26;
    circles[name] = Shape(first, PresetShape.Ellipse, Box(x - (size / 2), y - (size / 2), size, size), Solid(name == "head" ? "FFF4E0" : "2B2D42"));
    circles[name].Name = name;
}

Tie("cross left", "cross", "8D5A3B", 14);
Tie("cross", "cross right", "8D5A3B", 14);
foreach ((string from, string to) in ((string, string)[])[("cross left", "left hand"), ("cross", "head"), ("cross right", "right hand"), ("cross left", "left knee"), ("cross right", "right knee")])
{
    Tie(from, to, "FFFFFF", 2);
}

foreach ((string from, string to) in ((string, string)[])[("head", "neck"), ("neck", "hips"), ("neck", "left elbow"), ("left elbow", "left hand"), ("neck", "right elbow"), ("right elbow", "right hand"), ("hips", "left knee"), ("left knee", "left foot"), ("hips", "right knee"), ("right knee", "right foot")])
{
    Tie(from, to, "2B2D42", 18);
}

_ = Text(first, Box(200, 646, 880, 60), "The code moves circles. The lines follow.", 34, "5E0F1C", alignment: ParagraphAlignment.Center);
Next(first, TransitionKind.Cut, 0.01, 0.09);

// A flip book: each slide is a copy of the first one, with the circles somewhere else.
const int Pages = 20;
for (int page = 1; page < Pages; page++)
{
    Slide slide = deck.Slides.AddCopy(first);
    double beat = 2 * Math.PI * page / Pages;
    double left = Math.Max(0, Math.Sin(beat));
    double right = Math.Max(0, -Math.Sin(beat));
    double sway = 22 * Math.Sin(beat);
    double bounce = 12 * Math.Abs(Math.Sin(beat));
    foreach ((string name, (double dx, double dy)) in new Dictionary<string, (double, double)>
    {
        ["cross left"] = (0, -left * 24), ["cross right"] = (0, -right * 24),
        ["head"] = (sway, bounce), ["neck"] = (sway * 0.8, bounce), ["hips"] = (-sway * 0.6, bounce),
        ["left elbow"] = (sway - (left * 14), -left * 40), ["left hand"] = (sway - (left * 26), (-left * 90) + (right * 70)),
        ["right elbow"] = (sway + (right * 14), -right * 40), ["right hand"] = (sway + (right * 26), (-right * 90) + (left * 70)),
        ["left knee"] = (-left * 40, -left * Knees), ["left foot"] = (-left * 20, -left * Knees * 1.3),
        ["right knee"] = (right * 40, -right * Knees), ["right foot"] = (right * 20, -right * Knees * 1.3),
    })
    {
        Shape circle = slide.Shapes.FindByName(name)[0];
        Point2D place = circle.Transform!.Offset!.Value;
        circle.Transform = circle.Transform with { Offset = new Point2D(place.X + Pixels(dx), place.Y + Pixels(dy)) };
    }
}

deck.Save("marionette.pptx");

void Tie(string from, string to, string color, double width)
{
    // Site 0 of a circle is at its top. The circles are small, so any site will do.
    Connector line = first.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(circles[from], from == "head" ? 4 : 0), ConnectorEndpoint.To(circles[to], 0));
    line.Format.Line = Line(color, width);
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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
