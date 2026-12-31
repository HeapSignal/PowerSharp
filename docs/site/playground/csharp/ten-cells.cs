using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// How many cells live at the start. Every number tells another story: try 7, 9 or 12.
const int Cells = 10;
const int Rows = 11, Columns = 20;

using var deck = Presentation.Create();
int[,] ages = new int[Rows, Columns];
for (int i = 0; i < Cells; i++)
{
    ages[Rows / 2, ((Columns - Cells) / 2) + i] = 1;
}

var seen = new List<string> { Picture(ages) };
Slide slide = Generation(ages, stay: 1.8);
_ = Text(slide, Box(64, 56, 1150, 130), "Three rules. No plan.", 100, "FFFFFF");
_ = Text(slide, Box(70, 184, 1150, 48), "Fewer than 2 neighbors: die. More than 3: die. Exactly 3: be born.", 26, "B8F35A", "JetBrains Mono");

// It goes on until a picture comes back.
int back;
while ((back = seen.IndexOf(Picture(ages = Live(ages)))) < 0 && seen.Count < 40)
{
    seen.Add(Picture(ages));
    slide = Generation(ages, stay: 0.35);
}

// The end is not written here. It is what happened.
int period = seen.Count - back;
string end = !seen[^1].Contains('#') ? "Nobody is left." : back < 0 ? "And it goes on." : period == 1 ? "Peace, forever." : $"Again every {period} steps, forever.";
_ = Animate(slide, Text(slide, Box(64, 580, 1180, 110), end, 80, "FFFFFF"), AnimationPreset.Fade, 0.3, 0.4);
slide.GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(3.2);

deck.Save("ten-cells.pptx");

// One slide with one table. Each living cell of the game is a cell of the table with a color.
Slide Generation(int[,] ages, double stay)
{
    Slide slide = Blank(deck, "0D1B2A");
    Table table = slide.Shapes.Shapes.AddTable(Rows, Columns, Box(0, 0, 1280, 720));
    table.Options = table.Options with { FirstRow = false, BandedRows = false };
    LineProperties gap = Line("0D1B2A", 5);
    foreach (TableRow row in table.Rows)
    {
        row.Height = Pixels(720.0 / Rows);
        foreach (TableCell cell in row.Cells)
        {
            int age = ages[cell.RowIndex, cell.ColumnIndex];
            cell.Format.Fill = Solid(age switch { 0 => "13263A", 1 => "B8F35A", 2 => "7BD85B", 3 => "46BB5D", _ => "1E9E6A" });
            (cell.Format.BorderLeft, cell.Format.BorderTop, cell.Format.BorderRight, cell.Format.BorderBottom) = (gap, gap, gap, gap);
        }
    }

    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(TransitionKind.Fade);
    (transition.Duration, transition.AdvanceAfter) = (TimeSpan.FromSeconds(0.15), TimeSpan.FromSeconds(stay));
    return slide;
}

// The three rules of the Game of Life.
static int[,] Live(int[,] ages)
{
    int[,] next = new int[Rows, Columns];
    for (int row = 0; row < Rows; row++)
    {
        for (int column = 0; column < Columns; column++)
        {
            int neighbors = 0;
            for (int r = Math.Max(0, row - 1); r <= Math.Min(Rows - 1, row + 1); r++)
            {
                for (int c = Math.Max(0, column - 1); c <= Math.Min(Columns - 1, column + 1); c++)
                {
                    neighbors += ages[r, c] > 0 && (r, c) != (row, column) ? 1 : 0;
                }
            }

            next[row, column] = neighbors == 3 || (neighbors == 2 && ages[row, column] > 0) ? ages[row, column] + 1 : 0;
        }
    }

    return next;
}

static string Picture(int[,] ages) => string.Concat(ages.Cast<int>().Select(age => age > 0 ? '#' : '.'));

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

static LineProperties Line(string color, double width) => new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };

// An effect that starts at a second of the slide and takes some seconds.
static AnimationEffect Animate(Slide slide, Shape shape, AnimationPreset type, double start, double seconds, EffectClass kind = EffectClass.Entrance, EffectOptions? options = null) =>
    slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: kind), EffectTrigger.WithPrevious,
        (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(start), Duration = TimeSpan.FromSeconds(seconds) });
