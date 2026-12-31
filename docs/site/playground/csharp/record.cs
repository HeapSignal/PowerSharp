using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// The songs of your next release. Write your own.
(string Title, string Time)[] songs =
[
    ("Kitchen lights", "3:12"),
    ("Two left shoes", "2:48"),
    ("Rain on the tram", "4:05"),
    ("Call me Tuesday", "3:37"),
];
const string Label = "D7263D";
const string Wall = "F4B942";
const int Grooves = 4;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
slide.Background.SetFill(Fill.Solid(Color(Wall)));

// The record is black, with a stripe of light on it, so that you can see it turn.
VectorShape vinyl = Disc(9.3, Gradient(45, (0, "14110F"), (0.42, "1D1916"), (0.5, "5B524A"), (0.58, "1D1916"), (1, "14110F")));
vinyl.Format.Effects = new EffectList
{
    OuterShadow = OuterShadow.Default(Color("5A3A0099")) with { BlurRadius = Length.FromPoints(30), Distance = Length.FromPoints(10), Direction = Angle.FromDegrees(120) },
};
for (int groove = 0; groove < Grooves; groove++)
{
    Disc(8.3 - (4.8 * groove / Grooves), Fill.None).Format.Line = LineProperties.Solid(Color("FFFFFF2E"), Length.FromPoints(1.5));
}

_ = Disc(3.2, Fill.Solid(Color(Label)));
_ = Disc(0.3, Fill.Solid(Color(Wall)));

_ = Text(slide, Box(0.6, 0.5, 5.4, 2.9), "Side A,\nplay loud", 74, "14110F");
_ = Text(slide, Box(0.65, 4.5, 5, 2.4), string.Join('\n', songs.Select((song, i) => $"{i + 1}  {song.Title,-19}{song.Time}")), 19, "14110F", "JetBrains Mono");

// One turn takes 1.8 seconds, as it does at 33 turns in a minute.
AnimationEffect spin = slide.GetOrCreateTiming().MainSequence.AddEffect(
    vinyl, EffectPresets.Resolve(AnimationPreset.Spin), EffectTrigger.WithPrevious, new EffectOptions { Duration = TimeSpan.FromSeconds(1.8) });
spin.Timing.Repeat = EffectRepeat.UntilEndOfSlide;

deck.Save("record.pptx");

// Everything round has the same middle.
VectorShape Disc(double size, Fill fill)
{
    VectorShape disc = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(10.25 - (size / 2), 3.75 - (size / 2), size, size));
    disc.Format.Fill = fill;
    disc.Format.Line = new LineProperties { Fill = Fill.None };
    return disc;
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

static Fill Gradient(double degrees, params (double Position, string Color)[] stops) => Fill.LinearGradient(
    Angle.FromDegrees(degrees), [.. stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), Color(stop.Color)))]);

static VectorShape Text(Slide slide, Rect2D place, string text, double points, string color, string font = "Archivo")
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Length.FromPoints(points);
            run.Properties.Bold = points > 40;
            run.Properties.Fill = Fill.Solid(Color(color));
            run.Properties.Latin = new TextFont(font);
        }
    }

    return box;
}
