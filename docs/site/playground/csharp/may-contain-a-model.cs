using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Disclosure;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// Who made the jam? null is a person. Change one: AiChangeKind.Generated or AiChangeKind.Edited.
(string Name, string Color, string Lid, AiChangeKind? Model)[] jams =
[
    ("Plum", "6A0572", "D62839", null),
    ("Moon", "F6E27F", "3D5A80", AiChangeKind.Generated),
    ("Thunder", "3D5A80", "FFB703", AiChangeKind.Edited),
];

using var deck = Presentation.Create();
Slide all = Shelf();
_ = Text(all, Box(0, 36, 1280, 110), "Who made the jam?", 88, "4A2C2A", alignment: ParagraphAlignment.Center);
for (int i = 0; i < jams.Length; i++)
{
    ShapeGroup jar = Jar(all, i, 160 + (i * 350), 204, 1);
    _ = Animate(all, jar, AnimationPreset.GrowShrink, 0.6 + (i * 0.4), 0.2, EffectClass.Emphasis, new EffectOptions { Amount = Ratio.FromPercent(108) });
}

Next(all, TransitionKind.Fade, 0.5, 2.8);
for (int i = 0; i < jams.Length; i++)
{
    Slide slide = Shelf();
    ShapeGroup jar = Jar(slide, i, 130, 60, 1.42);
    Forever(Animate(slide, jar, AnimationPreset.Spin, 0.3, i == 2 ? 0.07 : 0.8, EffectClass.Emphasis, new EffectOptions { Angle = Angle.FromDegrees(i == 2 ? 1.5 : 3) }));
    _ = Text(slide, Box(590, 180, 670, 140), jams[i].Name, 124, "4A2C2A");
    string story = jams[i].Model switch { null => "A person made it.", AiChangeKind.Generated => "A model made it.", _ => "A model changed it." };
    _ = Animate(slide, Text(slide, Box(596, 320, 670, 70), story, 52, "6F4032"), AnimationPreset.Fade, 0.6, 0.3);
    Next(slide, TransitionKind.Push, 0.7, 3.4, new SideDirectionOptions(SideDirection.Left));

    // The record goes into the file. It names the model and the time, and what the model did to which shape.
    if (jams[i].Model is { } kind)
    {
        AiChange change = new(ElementRef.Of(jar), kind);
        _ = AiContentMarking.Mark(deck, new AiChangeSet("jam recipes", "jam-model-2", new DateTimeOffset(2026, 7, 1 + i, 9, 0, 0, TimeSpan.Zero), [change]));
    }
}

// Now the library reads the records and puts a text on the slides that have one, and only on those.
var label = new DisclosureOptions { Text = "May contain a model", Position = RectAlignment.Bottom, Margin = Pixels(30), FontSize = Pixels(60), Opacity = Ratio.One };
foreach ((Slide slide, VectorShape stamp) in AiContentMarking.FindSlides(deck).Zip(DisclosureStamper.Stamp(deck, label)))
{
    stamp.Format.Fill = Solid("FFD60A");
    stamp.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(stamp, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Left, EffectClass.Entrance), EffectTrigger.WithPrevious,
        new EffectOptions { Delay = TimeSpan.FromSeconds(1.3), Duration = TimeSpan.FromSeconds(0.5) });
}

// The last slide reads everything back from the records.
List<string[]> rows = [["Jam", "Model", "What it did", "When"]];
foreach (AiChangeSet record in AiContentMarking.GetChangeSets(deck))
{
    foreach (AiChange change in record.Changes)
    {
        string jam = ((Shape)change.Ref.Resolve(deck).Node!).Name!;
        rows.Add([jam, record.ModelId, $"{change.Kind}", $"{record.Time:MMMM d}"]);
    }
}

Console.WriteLine($"{AiContentMarking.FindSlides(deck).Count} of {deck.Slides.Count} slides have a record.");
Slide list = Blank(deck, "4A2C2A");
_ = Text(list, Box(80, 60, 1120, 110), "It is all in the file", 84, "FFD60A");
Table table = list.Shapes.Shapes.AddTableFromData(rows.ToArray(), Box(80, 220, 1120, 110 * rows.Count));
for (int row = 0; row < rows.Count; row++)
{
    for (int column = 0; column < 4; column++)
    {
        TableCell cell = table[row, column];
        cell.Format.Fill = Solid(row == 0 ? "FFD60A" : row % 2 == 1 ? "FFE5D9" : "FFF5EE");
        cell.Format.Anchor = TextAnchor.Center;
        Run words = cell.TextBody!.Paragraphs[0].Runs.First();
        (words.Properties.Size, words.Properties.Bold, words.Properties.Fill, words.Properties.Latin) =
            (Pixels(36), row == 0 || column == 0, Solid("4A2C2A"), new TextFont(column == 1 && row > 0 ? "JetBrains Mono" : "Archivo"));
    }
}

_ = Animate(list, table, AnimationPreset.Fade, 0.5, 0.5);
string others = string.Join(", ", jams.Select(jam => jam.Name).Except(rows.Select(row => row[0])));
if (others.Length > 0)
{
    _ = Animate(list, Text(list, Box(80, 590, 1120, 70), $"No record: {others}", 46, "FFCDB2"), AnimationPreset.Fade, 1.4, 0.4);
}

Next(list, TransitionKind.Cover, 0.6, 5, new EightDirectionOptions(EightDirection.Up));

deck.Save("may-contain-a-model.pptx");

Slide Shelf()
{
    Slide slide = Blank(deck, "FFCDB2");
    for (int i = 0; i < 8; i++)
    {
        _ = Shape(slide, PresetShape.Rectangle, Box(i * 160, 0, 80, 540), Solid("FFD9C4"));
    }

    _ = Shape(slide, PresetShape.Rectangle, Box(0, 580, 1280, 140), Solid("B5776A"));
    _ = Shape(slide, PresetShape.Rectangle, Box(0, 540, 1280, 44), Solid("8D5B4C"));
    _ = Shape(slide, PresetShape.Rectangle, Box(0, 540, 1280, 10), Solid("A97565"));
    return slide;
}

// A jar is a group of shapes. Its name is the name of the jam, so the record can be read later.
ShapeGroup Jar(Slide slide, int jam, double x, double y, double scale)
{
    (string name, string color, string lid, _) = jams[jam];
    List<VectorShape> parts =
    [
        Rounded(slide, Box(0, 62, 260, 278), 56, Solid("FFFFFF", 0.75)),
        Rounded(slide, Box(12, 96, 236, 232), 46, Solid(color)),
    ];
    switch (jam)
    {
        case 0:
            foreach ((double dx, double dy) in ((double, double)[])[(28, 116), (92, 108), (166, 118), (196, 270), (30, 268), (110, 280)])
            {
                parts.Add(Shape(slide, PresetShape.Ellipse, Box(dx, dy, 44, 40), Solid("9D4EDD")));
            }

            break;
        case 1:
            parts.Add(Draw(slide, Box(166, 104, 70, 62), "M44 2 C10 0 0 34 22 52 C38 64 58 58 66 44 C40 48 26 22 44 2 Z", Solid("FFFFFF")));
            foreach ((double dx, double dy, double size) in ((double, double, double)[])[(30, 112, 34), (92, 120, 20), (40, 276, 26), (190, 274, 36), (120, 286, 22)])
            {
                parts.Add(Shape(slide, PresetShape.Ellipse, Box(dx, dy, size, size), Solid("D9BF4B")));
            }

            break;
        default:
            foreach (double dx in (double[])[28, 104, 180])
            {
                parts.Add(Draw(slide, Box(dx, dx == 104 ? 98 : 106, 50, 60), "M30 0 L6 34 L24 34 L14 60 L46 22 L28 22 L42 0 Z", Solid("FFD60A")));
            }

            break;
    }

    parts.Add(Rounded(slide, Box(26, 166, 208, 96), 14, Solid("FFF5EE")));
    parts.Add(Text(slide, Box(26, 184, 208, 60), name, 42 * scale, "4A2C2A", alignment: ParagraphAlignment.Center));
    parts.Add(Draw(slide, Box(10, 0, 240, 84), "M34 10 Q120 -8 206 10 L240 66 Q224 88 206 70 Q190 90 172 72 Q154 92 138 74 Q120 92 104 74 Q86 92 70 72 Q52 90 36 70 Q16 88 0 66 Z", Solid(lid)));
    parts.Add(Draw(slide, Box(24, 40, 212, 16), "M2 10 Q106 -4 210 10", Fill.None, Line("FFF5EE", 6)));
    parts.Add(Draw(slide, Box(18, 116, 30, 190), "M16 4 L16 186", Fill.None, Line("FFFFFF", 9)));
    foreach (VectorShape part in parts)
    {
        // Drawn at its own size in the corner, and then put in its place.
        Rect2D frame = part.GetSlideBounds(BoundsKind.Frame);
        part.Transform = part.Transform! with
        {
            Offset = new Point2D(Pixels(x + (frame.X.ToPixels() * scale)), Pixels(y + (frame.Y.ToPixels() * scale))),
            Extent = new Size2D(frame.Width * scale, frame.Height * scale),
        };
    }

    ShapeGroup jar = slide.Shapes.Group(parts);
    jar.Name = name;
    return jar;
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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });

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
