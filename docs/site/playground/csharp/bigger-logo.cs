using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// What the boss wants. The code understands bigger, smaller and six colors, and more so in CAPITALS. Write your own.
string[] wishes = ["Bigger.", "Bigger!", "Can it be blue?", "BIGGER."];
const string Happy = "Perfect. Can we see version 1 again?";

var colors = new Dictionary<string, string> { ["blue"] = "2D7DFF", ["green"] = "12B76A", ["red"] = "F03A47", ["orange"] = "FF8A1F", ["purple"] = "8B5CF6", ["black"] = "17171C" };
string color = "FF3D7F";
double size = 96;
const double Everything = 1480;

using var deck = Presentation.Create();
Commenter boss = deck.Commenters.Add("The boss", "TB");
Commenter designer = deck.Commenters.Add("The designer", "TD");

foreach (string wish in wishes)
{
    (Slide slide, VectorShape logo, VectorShape headline) = Version();

    // A real comment, as in PowerPoint. The bubble only shows it.
    Comment comment = slide.Comments.Add(boss, wish);
    Say(slide, comment.Text, Box(740, 56, 470, 130), "FFE45C", 0.5, 46);

    // Read what it wants.
    string text = comment.Text;
    double power = text == text.ToUpperInvariant() ? 4 : 2.1;
    double after = Has(text, "bigger") ? Math.Min(size * power, Everything) : Has(text, "smaller") ? size / power : size;
    string paint = colors.FirstOrDefault(c => Has(text, c.Key)).Value ?? color;
    bool understood = after != size || paint != color;

    // Do it, answer, and resolve the comment.
    _ = Animate(slide, logo, AnimationPreset.GrowShrink, 1.5, 0.7, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromFraction(after / size) });
    _ = Move(slide, logo, 1.5, 0.7, (X(after) - X(size), Y(after) - Y(size)));
    _ = Move(slide, headline, 1.5, 0.7, (after - size, 0));
    _ = Animate(slide, logo, AnimationPreset.ChangeFillColor, 1.5, 0.7, EffectClass.Emphasis, new EffectOptions { Color = ColorSpec.FromHex(paint) });
    (size, color) = (after, paint);

    Comment answer = comment.AddReply(designer, understood ? "Done." : "I will think about it.");
    comment.Status = understood ? CommentStatus.Resolved : CommentStatus.Active;
    Say(slide, answer.Text, Box(understood ? 1000 : 740, 214, understood ? 210 : 470, 80), "E9E9F2", 2.4, 32);
}

(Slide last, _, _) = Version();
_ = last.Comments.Add(boss, Happy);
Say(last, Happy, Box(220, 14, 840, 92), "FFE45C", 0.7, 42);

deck.Save("bigger-logo.pptx");

foreach (Comment comment in deck.Slides.SelectMany(slide => slide.Comments))
{
    Console.WriteLine($"{comment.Status,-8} {comment.Author.Name}: {comment.Text.Replace('\n', ' ')}");
    foreach (Comment reply in comment.Replies)
    {
        Console.WriteLine($"         {reply.Author.Name}: {reply.Text}");
    }
}

static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

// The middle of the logo. It grows to the right, until it is so large that it takes the middle of the slide.
static double X(double size) => Math.Min(80 + (size / 2), 640);
static double Y(double size) => 430 - (70 * size / Everything);

// A slide with the logo as it is now.
(Slide Slide, VectorShape Logo, VectorShape Headline) Version()
{
    Slide slide = Blank(deck, "FFFFFF");
    Next(slide, TransitionKind.Cut, 0.01, deck.Slides.Count > wishes.Length ? 4.2 : 3.5);
    _ = Text(slide, Box(74, 60, 300, 50), $"Version {deck.Slides.Count}", 28, "8A8A99");
    VectorShape headline = Text(slide, Box(80 + size + 36, 362, 900, 140), "Autumn plan", 104, "17171C");
    headline.TextBody!.Properties.Wrap = TextWrapping.None;

    // A smile in a circle. The eyes and the mouth are holes, because they go round the other way.
    VectorShape logo = Shape(slide, PresetShape.Ellipse, Box(X(size) - (size / 2), Y(size) - (size / 2), size, size), Solid(color));
    logo.Geometry = CustomGeometry.FromSvgPathData(
        "M50 0 A50 50 0 0 1 50 100 A50 50 0 0 1 50 0 Z M34 34 A6 7 0 0 0 34 48 A6 7 0 0 0 34 34 Z M66 34 A6 7 0 0 0 66 48 A6 7 0 0 0 66 34 Z M24 55 Q50 88 76 55 Q50 70 24 55 Z",
        new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100) });
    return (slide, logo, headline);
}

static void Say(Slide slide, string text, Rect2D place, string color, double start, double size)
{
    VectorShape bubble = Shape(slide, PresetShape.WedgeRoundRectangleCallout, place, Solid(color));
    VectorShape words = Text(slide, place, text, size, "17171C", alignment: ParagraphAlignment.Center);
    words.TextBody!.Properties.Anchor = TextAnchor.Center;
    foreach (VectorShape part in (VectorShape[])[bubble, words])
    {
        _ = Animate(slide, part, AnimationPreset.Zoom, start, 0.25);
    }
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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
