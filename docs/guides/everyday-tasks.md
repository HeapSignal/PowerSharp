# Everyday tasks

Short answers to what most programs do with a deck. Each block stands alone.

<!-- snippet-context
static string folder = null!;
static Presentation deck = null!;
static Presentation other = null!;
static Slide slide = null!;
-->

The examples need the package `PowerSharp.Conversion` and these namespaces:

```csharp
using System.Globalization;
using PowerSharp;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Formats.Pptx;
using PowerSharp.Import.Markdown;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;
using PowerSharp.Transitions;
```

They use what your program has already: `folder` (`string`), `deck` and `other` (loaded decks, `Presentation`) and `slide` (a `Slide` of `deck`).

## Fill the title and the content of a slide

A new slide has the placeholders of its layout. The title of a title slide has a type of its own, `CenteredTitle`, and the content of the layout "Title and Content" is an `Object`. A line break in the text starts a new paragraph, here a new bullet. In a `Program.cs` without a class, leave the word `private` out.

```csharp
private static Slide AddSlide(Presentation deck, string layout, string title, string content)
{
    Slide added = deck.Slides.Add(deck.Masters[0].Layouts.FindByName(layout)!);
    Fill(added, title, PlaceholderRole.Title, PlaceholderRole.CenteredTitle);
    Fill(added, content, PlaceholderRole.Subtitle, PlaceholderRole.Object, PlaceholderRole.Body);
    return added;
}

private static void Fill(Slide slide, string text, params PlaceholderRole[] types)
{
    var placeholder = (VectorShape)slide.Shapes.Shapes.First(shape => shape.Placeholder is { } own && types.Contains(own.Type));
    placeholder.EnsureTextBody().SetText(text);
}
```

```csharp
using var agenda = Presentation.Create();
_ = AddSlide(agenda, "Title Slide", "Sales 2026", "All regions");
_ = AddSlide(agenda, "Title and Content", "Agenda", "Results\nPlans\nQuestions");
agenda.Save(Path.Combine(folder, "agenda.pptx"));
```

`slide.GetTitle()` reads the title.

## A chart and a table from a CSV file

The values of a series are `double?`, because a value can be missing. `AddTableFromData` makes a table from rows of text, with the first row as the header. For CSV text with quotes, `ChartDataBinding.FromCsv` binds a chart directly; see [Chart workbooks](../guide/chart-workbooks.md).

```csharp
string[][] rows = [.. File.ReadAllLines(Path.Combine(folder, "sales.csv")).Select(line => line.Split(','))];
var box = new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(11), Length.FromInches(5));

NewChartSeries[] series = [.. rows.Skip(1).Select(row => new NewChartSeries(row[0], [.. row.Skip(1).Select(value => (double?)double.Parse(value, CultureInfo.InvariantCulture))]))];
Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, box, new NewChartData(rows[0][1..], series)).Chart;
_ = chart.SetTitle("Revenue");
_ = chart.ShowLegend(LegendPosition.Bottom);

Slide numbers = deck.Slides.Add(deck.Masters[0].Layouts.FindByName("Title Only")!);
Table table = numbers.Shapes.Shapes.AddTableFromData(rows, box);
```

## Read and change the data of a chart

```csharp
Chart chart = deck.Slides.SelectMany(each => each.Shapes.Descendants()).OfType<ChartShape>().First().Chart;
foreach (DataSeries one in chart.Series)
{
    Console.Write($"{one.Name?.PlainText}:");
    foreach (ChartValue value in one.Values)
    {
        Console.Write($" {value.Number}");
    }

    Console.WriteLine();
}

chart.Series[0].SetValues([11, 13, 16, 18]);
```

## Fill a template

`ReplaceText` finds a text also when PowerPoint has split it into several runs, and keeps the formatting. To repeat slides or rows for a list of data, see [Template binding](template-binding.md).

```csharp
foreach ((string mark, string value) in new Dictionary<string, string> { ["{{customer}}"] = "Contoso", ["{{year}}"] = "2027" })
{
    Console.WriteLine($"{mark}: {deck.ReplaceText(mark, value).Replaced}");
}
```

## A logo on every slide

A picture on the master is on every slide that shows the shapes of its master, also on slides that are added later. The image can come from a stream, which may be closed afterwards. To put it on one slide, add it to `slide.Shapes.Shapes`.

```csharp
using FileStream file = File.OpenRead(Path.Combine(folder, "logo.png"));
PresentationImage logo = deck.Images.Add(file);
var corner = new Rect2D(Length.FromInches(12), Length.FromInches(0.25), Length.FromInches(1), Length.FromInches(1));
foreach (SlideMaster master in deck.Masters)
{
    master.Shapes.Shapes.AddPicture(logo.Reference, corner, PictureFit.Contain).AltText = "Logo of Contoso";
}
```

## A footer and slide numbers

`Apply` changes all slides and the slides that you add later. Set `ExcludeTitleSlides` to leave the title slides alone.

```csharp
deck.HeaderFooter.Apply(new HeaderFooterSettings { FooterText = "Contoso", SlideNumberVisible = true });
```

## Numbers, links and alignment in text

```csharp
var steps = (VectorShape)slide.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderRole.Object);
steps.EnsureTextBody().SetText("Install\nWrite\nRun");
foreach (Paragraph step in steps.TextBody!.Paragraphs)
{
    step.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
    step.Properties.Alignment = ParagraphAlignment.Left;
}

steps.TextBody.Paragraphs[2].Items.OfType<Run>().First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com");
```

## Remove shapes and slides

A collection cannot change while a loop reads it, so make a list first.

```csharp
foreach (Shape picture in slide.Shapes.Shapes.Where(shape => shape is PictureShape).ToList())
{
    _ = slide.Shapes.Shapes.Remove(picture);
}

foreach (Slide hidden in deck.Slides.Where(each => each.Hidden).ToList())
{
    hidden.Remove();
}
```

## Merge decks, and split one

`PresentationMerger.Merge` does the same as the first line for files.

```csharp
_ = deck.Importer.ImportSlides(other, [.. other.Slides], deck.Slides.Count);

foreach (Slide each in deck.Slides)
{
    using var single = Presentation.Create();
    _ = single.Importer.ImportSlides(deck, [each], 0);
    single.Save(Path.Combine(folder, $"slide-{each.Number}.pptx"));
}
```

## PDF and pictures

```csharp
_ = deck.SaveAsPdf(Path.Combine(folder, "deck.pdf"));
foreach (Slide each in deck.Slides)
{
    using RenderedImage image = each.RenderToImage(new RasterOptions { Width = 1280 });
    image.Save(Path.Combine(folder, $"slide-{each.Number}.png"));
}
```

`Converter.Convert("deck.pptx", "deck.pdf")` does it without loading the deck yourself; see [Conversion](conversion.md).

## All text, with notes

```csharp
foreach (SlideTextParts text in ExtractedText.Extract(deck).Slides)
{
    Console.WriteLine($"{text.Number}: {text.Text}");
    Console.WriteLine($"Notes: {text.NotesText}");
}
```

## Speaker notes

```csharp
slide.EnsureNotes().Text = "Thank the team first.\nThen the numbers.";
Console.WriteLine(slide.Notes?.Text);
```

## Translate with your own function

`GetTextBodies` gives the text of shapes, tables and SmartArt. Each run has one format, so its text can be exchanged alone. The texts of charts and the notes are not among them. For whole sentences and for translation tools use XLIFF; see [Localization](localization.md).

```csharp
Func<string, string> translate = text => text.ToUpperInvariant();
foreach (TextBody body in deck.GetTextBodies(includeMasters: false))
{
    foreach (Run run in body.Paragraphs.SelectMany(paragraph => paragraph.Items).OfType<Run>())
    {
        run.Text = translate(run.Text);
    }
}
```

## Change colors and fonts of the theme

```csharp
foreach (SlideMaster master in deck.Masters)
{
    master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 120, 80);
    master.Theme.Fonts.Major.Latin = master.Theme.Fonts.Major.Latin with { Typeface = "Georgia" };
}
```

## A transition and an animation

```csharp
SlideTransition transition = slide.GetOrCreateTransition();
transition.Set(TransitionKind.Fade);
transition.Duration = TimeSpan.FromSeconds(1);
_ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.Shapes[^1], EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
```

## A password

A `SecretValue` wipes its characters when you dispose it. Without a password the load throws `EncryptedDocumentException`, with a wrong one `WrongPasswordException`. [Security](../guide/security.md) has the rest.

```csharp
using var password = SecretValue.FromChars("correct horse battery staple");
deck.Security.SetPassword(password);
deck.Save(Path.Combine(folder, "secret.pptx"));
using var opened = Presentation.Load(Path.Combine(folder, "secret.pptx"), new LoadOptions { Password = password });
```

## Markdown to a deck

```csharp
MarkdownImportResult result = MarkdownImporter.Import("# Plan\n\nThe team\n\n## Goals\n\n- Grow\n- Save money\n");
using Presentation plan = result.Presentation ?? throw new InvalidOperationException(result.Report.Errors[0].Message);
plan.Save(Path.Combine(folder, "plan.pptx"));
```

## Check a deck for problems

The linter finds what a person would complain about: pictures without a description, empty placeholders, a missing title. With `PowerSharp.Rendering` it also finds text that does not fit; [Accessibility](accessibility.md) shows how the rules for that are added.

```csharp
LintReport report = new DeckLinter().Lint(deck);
foreach (LintFinding finding in report.Findings)
{
    Console.WriteLine($"{finding.Severity} {finding.RuleId} {finding.Ref}: {finding.Message}");
}
```

A damaged file is repaired while it is loaded, and slides that cannot be read are missing then. `LoadReport` says what was repaired. Load with `Repair = RepairPolicy.Strict` to get an exception instead.

```csharp
using var checkedDeck = Presentation.Load(Path.Combine(folder, "deck.pptx"));
foreach (LoadRepair repair in checkedDeck.LoadReport.Repairs)
{
    Console.WriteLine($"{repair.PartName}: {repair.Description}");
}
```
