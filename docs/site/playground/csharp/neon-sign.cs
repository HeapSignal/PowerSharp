using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// What the sign says, and when it flickers: from which second, how fast, and how often. Try a sign that is really broken.
const string Words = "OPEN\nLATE";
(double Start, double Seconds, int Times)[] flickers = [(1.55, 0.06, 5), (2.5, 0.09, 2), (6.5, 0.05, 3)];

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Fill.Pattern(PresetPattern.HorizontalBrick, Color("46284F"), Color("160B1C")));

// Two tubes of glass: a round frame, and a cocktail from the path data of SVG.
VectorShape frame = Tube(PresetShape.RoundRectangle, Box(1.1, 1, 7.9, 5.5), "7DF9FF", "00C2FF80", 22);
frame.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 9000);
VectorShape cocktail = Tube(PresetShape.Rectangle, Box(0, 0, 1280 / 96.0, 7.5), "D2FF72", "7CFF0070", 20);
cocktail.Geometry = CustomGeometry.FromSvgPathData(
    "M930 170 L1190 170 L1060 350 Z M1060 350 L1060 560 M985 560 L1135 560 M965 218 L1155 218 M1080 250 L1165 90",
    new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });

// The pink light on the wall is an ellipse with a very soft edge.
VectorShape light = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(0.9, 0.9, 8.3, 5.7));
light.Format.Fill = Fill.Solid(Color("FF1FA04D"));
light.Format.Line = new LineProperties { Fill = Fill.None };
light.Format.Effects = new EffectList { SoftEdge = new SoftEdge(Length.FromPoints(70)) };

VectorShape sign = Text(slide, Box(1.4, 1.3, 7.3, 4.9), Words, 158, "FF8FDC");
sign.TextBody!.Properties.Anchor = TextAnchor.Center;

// One part after the other goes on, and the words flicker together with their light.
EffectPresetKey on = EffectPresets.Resolve(AnimationPreset.Fade), dim = EffectPresets.Resolve(AnimationPreset.Transparency);
_ = Animate(slide, frame, on, 0.3, 0.02);
_ = Animate(slide, cocktail, on, 0.9, 0.02);
_ = Animate(slide, light, on, 1.5, 0.02);
_ = Animate(slide, sign, on, 1.5, 0.02);
foreach ((double start, double seconds, int times) in flickers)
{
    foreach (VectorShape part in (VectorShape[])[sign, light])
    {
        AnimationEffect flicker = Animate(slide, part, dim, start, seconds, new EffectOptions { Amount = Ratio.FromPercent(90) });
        flicker.Timing.AutoReverse = true;
        flicker.Timing.Repeat = EffectRepeat.Count(times);
    }
}

deck.Save("neon-sign.pptx");

// A line that glows. The glow has a color of its own.
VectorShape Tube(PresetShape form, Rect2D place, string color, string glow, double radius)
{
    VectorShape tube = slide.Shapes.Shapes.AddGeometry(form, place);
    tube.Format.Fill = Fill.None;
    tube.Format.Line = new LineProperties { Fill = Fill.Solid(Color(color)), Width = Length.FromPoints(6), Cap = LineCap.Round, Join = LineJoin.Round };
    tube.Format.Effects = new EffectList { Glow = new Glow(Color(glow), Length.FromPoints(radius)) };
    return tube;
}

// Places and sizes in inches, on a slide of 13.333 by 7.5.
static Rect2D Box(double x, double y, double width, double height) =>
    new(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));

// Six digits for red, green and blue. Two more, as in CSS, say how opaque the color is: 80 is half.
static ColorSpec Color(string hex)
{
    var color = ColorSpec.FromHex(hex[..6]);
    return hex.Length == 6 ? color : color.WithAlpha(Ratio.FromFraction(Convert.ToByte(hex[6..], 16) / 255.0));
}

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.Alignment = ParagraphAlignment.Center;
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(84));
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Length.FromPoints(points);
            run.Properties.Bold = true;
            run.Properties.Fill = Fill.Solid(Color(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, EffectPresetKey effect, double start, double seconds, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, effect, EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
