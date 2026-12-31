using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// When the ball starts to roll, in seconds. Make it late, and everything after it is late too.
double ball = 0.6;
double toaster = ball + 1.25, toast = toaster + 0.25, seesaw = toast + 1.28, egg = seesaw + 0.04, pan = egg + 1.28, sign = pan + 0.9;

using var deck = Presentation.Create();
Slide slide = Blank(deck, "BDE7E3");
_ = Shape(slide, PresetShape.Rectangle, Box(0, 664, 1280, 56), Solid("1F5F5B"));

// The bed, the ramp, the shelf, the foot of the seesaw, the stove and the cord of the sign are one shape.
_ = Draw(slide, "M40 500 H58 V664 H40 Z M430 590 H448 V664 H430 Z M58 622 H430 V640 H58 Z M1190 234 H1196 V560 H1190 Z M36 176 L44 164 L300 262 L294 276 Z M330 330 H560 V346 H330 Z "
    + "M352 346 L372 346 L430 420 L430 440 Z M700 664 L740 590 L780 664 Z M980 560 H1220 V664 H980 Z M1130 520 H1262 V534 H1130 Z", Solid("264653"));
VectorShape bread = Shape(slide, PresetShape.Round2SameRectangle, Box(398, 176, 96, 96), Solid("C97B3D"), LineProperties.Solid(ColorSpec.FromHex("8A4B1F"), Length.FromPoints(6)));
VectorShape box = Shape(slide, PresetShape.Round2SameRectangle, Box(346, 216, 200, 114), Solid("EF476F"));
VectorShape plank = Shape(slide, PresetShape.RoundRectangle, Box(600, 582, 280, 16), Solid("EF476F"));
plank.Transform = plank.Transform! with { Rotation = Angle.FromDegrees(10) };
VectorShape whole = Shape(slide, PresetShape.Ellipse, Box(824, 538, 56, 70), Solid("FFFFFF"));
VectorShape white = Draw(slide, "M1010 520 Q1000 508 1030 506 Q1072 496 1114 506 Q1144 508 1134 520 Z", Solid("FFFFFF"));
VectorShape yolk = Draw(slide, "M1044 507 A28 24 0 0 1 1100 507 Z", Solid("FFC300"));
VectorShape iron = Draw(slide, "M984 520 H1160 L1140 560 H1004 Z", Solid("14272E"));
VectorShape yellow = Shape(slide, PresetShape.Ellipse, Box(36, 112, 56, 56), Solid("FFC300"));

// The sign is there twice, dark and lit, and so is the face: asleep and awake.
_ = Say(Shape(slide, PresetShape.RoundRectangle, Box(650, 64, 560, 170), Solid("264653")), "Good morning.", 48, "BDE7E3");
VectorShape lit = Say(Shape(slide, PresetShape.RoundRectangle, Box(650, 64, 560, 170), Solid("FFC300")), "Good morning.", 48, "264653");
lit.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("FFC300").WithAlpha(Ratio.FromPercent(50)), Length.FromPoints(24)));
_ = Shape(slide, PresetShape.RoundRectangle, Box(62, 566, 130, 58), Solid("FFFFFF"));
_ = Say(Shape(slide, PresetShape.Ellipse, Box(100, 496, 100, 100), Solid("FFD0B0")), "--", 30, "264653");
VectorShape awake = Say(Shape(slide, PresetShape.Ellipse, Box(100, 496, 100, 100), Solid("FFD0B0")), "oo", 30, "264653");
_ = Draw(slide, "M150 626 Q150 566 220 572 Q330 556 430 584 L430 626 Z", Solid("EF476F"));
VectorShape snore = Say(slide.Shapes.Shapes.AddTextBox(Box(196, 430, 200, 70)), "z z z", 36, "1F5F5B");

// What is not there from the start.
_ = Animate(slide, white, AnimationPreset.Fade, pan, 0.02);
_ = Animate(slide, yolk, AnimationPreset.Fade, pan, 0.02);
_ = Animate(slide, lit, AnimationPreset.Fade, sign, 0.1);
_ = Animate(slide, awake, AnimationPreset.Fade, sign + 0.6, 0.02);

// The machine runs. The ball gets faster on the ramp, and the toast and the egg fly on curves.
Shake(snore, AnimationPreset.Pulse, 0, 0.9).Timing.Repeat = EffectRepeat.Count(Math.Floor(sign / 0.9));
Move(slide, yellow, ball, 1.3, MotionPathBuilder.Line(At(0, 0), At(221, 88))).Timing.Accelerate = Ratio.One;
Spin(yellow, ball, 1.3, 360);
_ = Shake(box, AnimationPreset.Teeter, toaster, 0.4);
_ = Move(slide, bread, toast, 1.3, MotionPathBuilder.Bezier(At(0, 0), At(30, -230), At(190, -330), At(195, 310)));
Spin(bread, toast, 1.3, 350);
Spin(plank, seesaw, 0.12, -20);
_ = Move(slide, whole, egg, 1.3, MotionPathBuilder.Bezier(At(0, 0), At(40, -420), At(190, -420), At(220, -68)));
Spin(whole, egg, 1.3, 540);
_ = Animate(slide, whole, AnimationPreset.Fade, pan, 0.02, EffectClass.Exit);
_ = Shake(iron, AnimationPreset.Teeter, pan + 0.02, 0.5);
Shake(lit, AnimationPreset.GrowShrink, sign + 0.1, 0.2, new EffectOptions { Amount = Ratio.FromPercent(106) }).Timing.AutoReverse = true;
_ = Animate(slide, snore, AnimationPreset.Fade, sign, 0.2, EffectClass.Exit);

deck.Save("breakfast-machine.pptx");

AnimationEffect Shake(Shape shape, AnimationPreset type, double start, double seconds, EffectOptions? options = null) =>
    Animate(slide, shape, type, start, seconds, EffectClass.Emphasis, options);

void Spin(Shape shape, double start, double seconds, double degrees) =>
    Shake(shape, AnimationPreset.Spin, start, seconds, new EffectOptions { Angle = Angle.FromDegrees(degrees) });

// Puts words into a shape. The size is in points, as in PowerPoint.
static VectorShape Say(VectorShape shape, string text, double size, string color)
{
    shape.TextBody!.SetText(text);
    foreach (Run run in shape.TextBody.Paragraphs.SelectMany(paragraph => paragraph.Runs))
    {
        (run.Properties.Size, run.Properties.Bold) = (Length.FromPoints(size), true);
        (run.Properties.Fill, run.Properties.Latin) = (Solid(color), new TextFont("Archivo"));
    }

    return shape;
}

// Draws the path data of SVG over the whole slide.
static VectorShape Draw(Slide slide, string path, Fill fill)
{
    VectorShape shape = Shape(slide, PresetShape.Rectangle, Box(0, 0, 1280, 720), fill);
    shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
    return shape;
}

// A point of a path: pixels away from where the shape stands.
static SlidePoint At(double x, double y) => new(x / 1280, y / 720);

static AnimationEffect Move(Slide slide, Shape shape, double start, double seconds, MotionRoute path)
{
    AnimationEffect effect = Animate(slide, shape, AnimationPreset.MotionUser, start, seconds, EffectClass.MotionRoute, new EffectOptions { Path = path });
    (effect.Timing.Accelerate, effect.Timing.Decelerate) = (Ratio.Zero, Ratio.Zero);
    return effect;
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

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
