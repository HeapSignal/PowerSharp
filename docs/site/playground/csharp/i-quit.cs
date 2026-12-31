using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// What you see first, and what it turns into. Try your own.
(string Start, string End)[] lines =
[
    ("I quit", "e like Mondays."),
    ("This meeting is a waste", "land of opportunity."),
    ("You are fired", " up, I can tell!"),
];

using var deck = Presentation.Create();
Slide slide = Blank(deck, "EDE6FF");
VectorShape card = Rounded(slide, Box(110, 80, 1060, 560), 28, Solid("FFFFFF"));
card.Format.Effects = Shadow("7C4DFF", 0.35, 50, 18);
_ = Text(slide, Box(150, 112, 800, 40), "To: The boss", 24, "8A80A8");
VectorShape rule = Shape(slide, PresetShape.Rectangle, Box(158, 172, 964, 2), Solid("E4DDF5"));

const double Letter = 0.07;
double time = 0.6;
for (int i = 0; i < lines.Length; i++)
{
    VectorShape text = Text(slide, Box(150, 212 + (i * 104), 1010, 80), lines[i].Start, 35, "2A1E5C", "JetBrains Mono");
    time = Type(text, time) + 1.6;

    // The end is a text of its own. The letters of this font are all equally wide, so its place can be counted.
    VectorShape end = Text(slide, Box(150 + (21 * lines[i].Start.Length), 212 + (i * 104), 900, 80), lines[i].End, 35, "7C4DFF", "JetBrains Mono");
    time = Type(end, time) + 1;
}

VectorShape send = Shape(slide, PresetShape.RoundRectangle, Box(158, 544, 150, 60), Solid("7C4DFF"));
_ = Text(slide, Box(158, 552, 150, 44), "Send", 26, "FFFFFF", alignment: ParagraphAlignment.Center);
Animate(slide, send, AnimationPreset.GrowShrink, time, 0.25, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(115) }).Timing.AutoReverse = true;
_ = Animate(slide, Text(slide, Box(330, 554, 500, 44), "Saved as draft.", 24, "8A80A8"), AnimationPreset.Fade, time + 1.2, 0.5);

deck.Save("i-quit.pptx");

// One letter after the other. Returns when the last one is there.
double Type(VectorShape text, double start)
{
    text.TextBody!.Properties.Wrap = TextWrapping.None;
    _ = Animate(slide, text, AnimationPreset.Appear, start, 0.01, options: new EffectOptions { TextIteration = new TextIteration(IterationUnit.Letter, false, TimeValue.FromTimeSpan(TimeSpan.FromSeconds(Letter))) });
    return start + (Letter * text.TextBody.GetPlainText().Length);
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

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
