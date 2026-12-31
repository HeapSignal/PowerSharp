using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Transitions;

// When it leaves, where to, from which track, and how many minutes late. Add a train.
(TimeOnly Leaves, string To, int Track, int Late)[] trains =
[
    (new(22, 05), "Lisbon", 4, 0),
    (new(22, 40), "Vienna", 11, 0),
    (new(23, 15), "Stockholm", 2, 0),
    (new(23, 50), "Rome", 7, 20),
    (new(00, 20), "Warsaw", 9, 0),
];

using var deck = Presentation.Create();
Board(new(21, 48), 0);
for (int gone = 1; gone <= trains.Length; gone++)
{
    // A minute after a train has left, the board changes.
    Board(trains[gone - 1].Leaves.AddMinutes(trains[gone - 1].Late + 1), gone);
}

deck.Save("trains.pptx");

void Board(TimeOnly now, int gone)
{
    Slide slide = deck.Slides.Add(deck.Layouts.First(l => l.LayoutType == SlideLayoutKind.Blank));
    slide.Background.SetFill(Fill.Solid(ColorSpec.FromHex("0A1F1A")));
    _ = Text(slide, Box(72, 46, 800, 90), "Night trains", 62, "FFFFFF");
    _ = Text(slide, Box(1050, 58, 180, 60), $"{now:HH:mm}", 46, "FFD84A");
    SlideTransition flip = slide.GetOrCreateTransition();
    flip.Set(TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Horizontal));
    flip.Duration = TimeSpan.FromSeconds(0.6);
    flip.AdvanceAfter = TimeSpan.FromSeconds(gone == 0 ? 3 : 2);
    if (gone == trains.Length)
    {
        _ = Text(slide, Box(72, 340, 1100, 110), "All gone. Good night.", 84, "5BF0B0");
        flip.AdvanceAfter = TimeSpan.FromSeconds(4);
        return;
    }

    // Rows of text become a table.
    string[][] rows = [.. trains.Skip(gone).Select(t => (string[])[$"{t.Leaves:HH:mm}", t.To, $"{t.Track}",
        t.Late > 0 ? $"{t.Late} min late" : (t.Leaves - now).TotalMinutes <= 20 ? "Boarding" : "On time"])];
    Table table = slide.Shapes.Shapes.AddTableFromData(rows, Box(72, 150, 1136, 102 * rows.Length));
    double[] widths = [196, 470, 140, 330];
    var none = new LineProperties { Fill = Fill.None };

    for (int row = 0; row < rows.Length; row++)
    {
        for (int column = 0; column < widths.Length; column++)
        {
            table.Columns[column].Width = Pixels(widths[column]);
            TableCell cell = table[row, column];
            cell.Format.Fill = Fill.None;
            cell.Format.Anchor = TextAnchor.Center;
            cell.Format.BorderLeft = cell.Format.BorderRight = cell.Format.BorderTop = none;
            cell.Format.BorderBottom = LineProperties.Solid(ColorSpec.FromHex("1F4A3F"), Length.FromPoints(1.5));

            // The remark says which color it gets.
            string color = (column, rows[row][column]) switch
            {
                (0, _) => "FFD84A",
                (< 3, _) => "FFFFFF",
                (_, "Boarding") => "5BF0B0",
                (_, "On time") => "8FB8AB",
                _ => "FF8A5C",
            };
            foreach (Run run in cell.TextBody!.Paragraphs[0].Runs)
            {
                run.Properties.Size = Pixels(column == 1 ? 46 : 30);
                run.Properties.Bold = column == 1;
                run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
                run.Properties.Latin = new TextFont(column == 1 ? "Archivo" : "JetBrains Mono");
            }
        }
    }
}

// Places and sizes in pixels, on a slide of 1280 by 720.
static Length Pixels(double value) => Length.FromInches(value / 96);

static Rect2D Box(double x, double y, double width, double height) =>
    new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));

static VectorShape Text(Slide slide, Rect2D place, string text, double size, string color)
{
    VectorShape box = slide.Shapes.Shapes.AddTextBox(place, text);
    foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
    {
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(86));
        foreach (Run run in paragraph.Runs)
        {
            run.Properties.Size = Pixels(size);
            run.Properties.Bold = size > 40;
            run.Properties.Fill = Fill.Solid(ColorSpec.FromHex(color));
            run.Properties.Latin = new TextFont("Archivo");
        }
    }

    return box;
}
