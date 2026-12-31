using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Inspection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// What nobody should read. Write your own secrets, or hide one more thing.
const string Comment = "Double the price?";
const string Note = "Smile and nod.";
const string Hidden = "We tell everyone that.";
const string Outside = "What was\ntheir name\nagain?";

// The card for the client is a deck of its own, with a small slide.
using var client = Presentation.Create();
client.SetSlideSize(new DeckSize(Pixels(800), Pixels(450)));
Slide card = Blank(client, "FFFFFF");
_ = Text(card, Box(56, 54, 730, 90), "Dear client,", 69, "12082B");
_ = Text(card, Box(56, 144, 730, 90), "you are our favorite.", 69, "12082B");
_ = Text(card, Box(56, 362, 300, 50), "Your friends", 32, "D6204E");

// These are in the file, but not on the slide.
_ = card.Comments.Add(client.Commenters.Add("Boss", "B"), Comment);
card.EnsureNotes().Text = Note;
Text(card, Box(336, 262, 420, 66), Hidden, 34, "12082B").IsHidden = true;
_ = Text(card, Box(822, 104, 200, 156), Outside, 34, "12082B");

using var deck = Presentation.Create();
Slide day = Blank(deck, "FFA98F");
Card(day, "FFFFFF");
_ = Text(day, Box(0, 614, 1280, 60), "Is that all? Switch off the light.", 38, "12082B", alignment: ParagraphAlignment.Center);
Next(day, TransitionKind.Fade, 0.5, 3);

var look = new InspectionOptions { Categories = [InspectionCategory.Comments, InspectionCategory.SpeakerNotes, InspectionCategory.HiddenShapes, InspectionCategory.OffSlideContent, InspectionCategory.TinyOrTransparentText] };
InspectionReport before = client.Inspect(look);
Night(before);

// Take out all that the inspection found, and look again.
_ = client.Sanitize(new SanitizeOptions { Categories = [.. before.Findings.Select(finding => finding.SanitizeCategory)] });
Night(client.Inspect(look));

deck.Save("black-light.pptx");

void Night(InspectionReport report)
{
    Slide slide = Blank(deck, "12082B");
    Card(slide, "211047", "57458F");

    const double Crossing = 4.5;
    VectorShape lamp = Shape(slide, PresetShape.Ellipse, Box(-460, 130, 460, 460), Solid("8B4DFF", 0.75));
    lamp.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Pixels(80)));
    AnimationEffect cross = Move(slide, lamp, 0.4, Crossing, (1760, 0));
    (cross.Timing.Accelerate, cross.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);

    long count = 0;
    foreach (InspectionFinding finding in report.Findings)
    {
        Console.WriteLine($"{finding.Category}: {finding.Detail}");
        count += finding.Count;
        foreach (ElementRef place in finding.Refs)
        {
            // The report says where something is, and never what. So the text comes from the deck.
            (string text, Rect2D box) = place.Resolve(client).Node switch
            {
                VectorShape shape => (shape.TextBody!.GetPlainText(), new Rect2D(shape.Transform!.Offset!.Value.X + Pixels(240), shape.Transform.Offset.Value.Y + Pixels(110), shape.Transform.Extent!.Value.Width, shape.Transform.Extent.Value.Height)),
                Slide with when finding.Category == InspectionCategory.Comments => (with.Comments[0].Text, Box(60, 24, 350, 66)),
                Slide with => (with.Notes!.Text, Box(240, 598, 300, 66)),
                _ => ("?", Box(60, 586, 60, 60)),
            };

            // It glows from the moment when the lamp is there.
            double when = 0.4 + (Crossing * (box.X.ToPixels() + (box.Width.ToPixels() / 2) + 230) / 1760);
            VectorShape frame = Rounded(slide, box, 14, Fill.None, Line("C6FF3D", 3));
            VectorShape words = Text(slide, box, text, 34, "C6FF3D", alignment: ParagraphAlignment.Center);
            words.TextBody!.Properties.Anchor = TextAnchor.Center;
            frame.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("C6FF3D").WithAlpha(Ratio.FromPercent(40)), Pixels(16)));
            _ = Animate(slide, frame, AnimationPreset.Fade, when - 0.4, 0.5);
            _ = Animate(slide, words, AnimationPreset.Fade, when - 0.4, 0.5);
        }
    }

    VectorShape sum = Text(slide, Box(640, 588, 400, 90), $"{count} findings.", 62, count == 0 ? "FFFFFF" : "C6FF3D", alignment: ParagraphAlignment.Right);
    _ = Animate(slide, sum, AnimationPreset.Fade, Crossing, 0.4);
    Next(slide, TransitionKind.Cut, 0.01, Crossing + 3);
}

// The card as the client sees it.
void Card(Slide slide, string paper, string? ink = null)
{
    Rounded(slide, Box(240, 110, 800, 450), 22, Solid(paper)).Format.Effects = Shadow("12082B", 0.3, 40, 14);
    foreach (VectorShape text in card.Shapes.Shapes.OfType<VectorShape>().Where(s => !s.IsHidden && s.Transform!.Offset!.Value.X.ToPixels() < 800))
    {
        Point2D place = text.Transform!.Offset!.Value;
        VectorShape copy = slide.Shapes.Shapes.InsertCopy(slide.Shapes.Shapes.Count, text, new Point2D(place.X + Pixels(240), place.Y + Pixels(110)));
        if (ink is not null)
        {
            copy.TextBody!.Paragraphs[0].Runs.First().Properties.Fill = Solid(ink);
        }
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

static VectorShape Rounded(Slide slide, Rect2D place, double radius, Fill fill, LineProperties? line = null)
{
    VectorShape shape = Shape(slide, PresetShape.RoundRectangle, place, fill, line);
    double side = Math.Min(place.Width.ToPixels(), place.Height.ToPixels());
    shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(100_000 * radius / side));
    return shape;
}

static EffectList Shadow(string color, double opacity, double blur, double down) => new(OuterShadow: new OuterShadow(
    ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(opacity)), Pixels(blur), Pixels(down), Angle.FromDegrees(90), Ratio.One, Ratio.One, default, default, RectAlignment.Center, false));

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

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
