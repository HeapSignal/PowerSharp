using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

// The traveler. Give it a name, and draw something else if paper is not your thing.
const string Name = "Little Boat";
const string Boat = "M150 20 L210 140 H90 Z M10 120 L90 140 H210 L290 120 L240 210 H60 Z";

using var deck = Presentation.Create();
Slide sea = Blank(deck, "98C1D9");
sea.Background.SetFill(Gradient(90, "7FB2D0", "DDF1F5"));
_ = Text(sea, Box(80, 60, 700, 200), "One boat.\nNine borders.", 76, "1D3148");
_ = Shape(sea, PresetShape.Ellipse, Box(960, 90, 150, 150), Solid("EE6C4D"));
Wave(480, "6FA3C4", 90, 3.2);
VectorShape boat = Draw(sea, Box(490, 280, 300, 230), Boat, Solid("F4F1DE"), Line("C9C3A3", 4));
VectorShape fold = Draw(sea, Box(490, 280, 300, 230), "M150 20 L210 140 H150 Z M150 140 H210 L290 120 L240 210 H150 Z", Solid("D8D2B4"));
Wave(500, "3D5A80", -80, 2.6);
Wave(590, "2B4263", 100, 3.6);

// The files go into the current folder. Download them below.
var drawing = new RenderOptions { Fonts = new FontOptions { Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false }, DefaultRegularFont = "Archivo" } };
_ = deck.SaveAsPdf("boat.pdf", new PdfExportOptions { Rendering = drawing });
_ = deck.SaveAsXps("boat.xps", new XpsExportOptions { Rendering = drawing });
Write("boat.svg", file => sea.SaveAsSvg(file, new SvgExportOptions { Rendering = drawing }));
Write("boat.html", file => deck.SaveAsHtml(file, new HtmlExportOptions { Rendering = drawing }));
Write("boat.gif", file => deck.SaveAsGif(file, new GifExportOptions { FrameSize = new(640, 360), AnimateShapes = false, Rendering = drawing }));
sea.RenderToImage(new RasterOptions { Width = 640 }, drawing).Save("boat.png");
File.WriteAllText("boat.md", deck.ToMarkdown());
deck.Save("boat.odp");
deck.Save("boat.ppt");

foreach (VectorShape part in (VectorShape[])[boat, fold])
{
    part.Transform = part.Transform! with { Rotation = Angle.FromDegrees(-5) };
    Forever(Animate(sea, part, AnimationPreset.Spin, 0, 1.7, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(10) }));
    Forever(Move(sea, part, 0, 1.3, (0, 12)));
}

Next(sea, TransitionKind.Fade, 0.6, 4.2);

Slide passport = Blank(deck, "7A1F2B");
VectorShape paper = Rounded(passport, Box(70, 40, 1140, 590), 18, Gradient(0, "FBF5E3", "FBF5E3", "E6DABB", "FBF5E3", "FBF5E3"));
paper.Format.Effects = Shadow("2A060B", 0.6, 40, 14);
PictureShape photo = passport.Shapes.Shapes.AddPicture(deck.Images.AddFile("boat.png").Reference, Box(110, 80, 170, 200), PictureFit.Cover);
photo.SetCrop(new CropInsets(Ratio.FromPercent(37), Ratio.FromPercent(35), Ratio.FromPercent(37), Ratio.FromPercent(11)));
_ = Text(passport, Box(300, 76, 320, 60), Name, 40, "1D3148");
_ = Text(passport, Box(300, 136, 320, 140), "Made of: paper\nSpeed: slow\nAfraid of: rain", 24, "7C6F57", "JetBrains Mono");

string[] ink = ["C1121F", "1D4E89", "2D6A4F", "6A4C93", "BC5A17", "0F7173", "B5306A", "3A5A40", "33415C"];
PresetShape[] forms = [PresetShape.Ellipse, PresetShape.RoundRectangle, PresetShape.Hexagon, PresetShape.Rectangle, PresetShape.Octagon];
(double X, double Y)[] places = [(90, 330), (356, 300), (240, 460), (680, 64), (934, 84), (664, 256), (944, 262), (690, 444), (948, 446)];
FileInfo[] files = [.. new DirectoryInfo(".").GetFiles("boat.*").OrderBy(file => file.Extension)];
var random = new Random(4);
for (int i = 0; i < files.Length; i++)
{
    (double x, double y) = places[i];
    VectorShape stamp = Shape(passport, forms[random.Next(forms.Length)], Box(x, y, 230, 164), Solid(ink[i], 0.08), Line(ink[i], 11) with { Compound = CompoundLine.Double });
    stamp.Transform = stamp.Transform! with { Rotation = Angle.FromDegrees(random.Next(-14, 15)) };
    stamp.TextBody!.SetText($"{files[i].Extension[1..].ToUpperInvariant()}\n{files[i].Length / 1024.0:0.0} KB");
    foreach ((Paragraph line, double size) in stamp.TextBody.Paragraphs.Zip((double[])[48, 26]))
    {
        Run run = line.Runs.First();
        (run.Properties.Size, run.Properties.Bold, run.Properties.Fill, run.Properties.Latin) = (Pixels(size), true, Solid(ink[i]), new TextFont("JetBrains Mono"));
    }

    // It comes from four times its size: that is how a stamp lands.
    var land = EffectPresets.Resolve(AnimationPreset.Zoom, AnimationVariant.Out, EffectClass.Entrance);
    _ = passport.GetOrCreateTiming().MainSequence.AddEffect(stamp, land, EffectTrigger.WithPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(0.8 + (i * 0.42)), Duration = TimeSpan.FromSeconds(0.2) });
}

_ = Animate(passport, Text(passport, Box(70, 650, 1140, 50), $"Nine countries, {files.Sum(file => file.Length) / 1024.0:0} KB of luggage.", 30, "FBF5E3", alignment: ParagraphAlignment.Center), AnimationPreset.Fade, 5, 0.5);
Next(passport, TransitionKind.Push, 0.7, 8.5);

deck.Save("nine-stamps.pptx");

static void Write(string name, Action<Stream> save)
{
    using FileStream file = File.Create(name);
    save(file);
}

// Hills of water that go on outside the slide, so it can move to the side.
void Wave(double y, string color, double way, double seconds)
{
    string hills = string.Concat(Enumerable.Range(0, 14).Select(i => $"q30 {(i % 2 == 0 ? -34 : 34)} 60 0 q30 0 60 0 "));
    VectorShape wave = Draw(sea, Box(-200, y, 1680, 260), $"M0 30 {hills} V260 H0 Z", Solid(color));
    Forever(Move(sea, wave, 0, seconds, (way, 0)));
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

// Goes on until the slide ends, there and back.
static void Forever(AnimationEffect effect, bool back = true)
{
    effect.Timing.AutoReverse = back;
    effect.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
}

// How the slide comes, and after how many seconds the next one follows.
static void Next(Slide slide, TransitionKind kind, double seconds, double stay, TransitionOptions? options = null)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(kind, options);
    transition.Duration = TimeSpan.FromSeconds(seconds);
    transition.AdvanceAfter = TimeSpan.FromSeconds(stay);
}
