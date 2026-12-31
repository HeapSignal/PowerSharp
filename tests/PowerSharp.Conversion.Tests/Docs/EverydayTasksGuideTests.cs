// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Charts;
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
using PowerSharp.Testing;
using PowerSharp.Themes;
using PowerSharp.Transitions;

namespace PowerSharp.Conversion.Tests.Docs;

/// <summary>The code of docs/guides/everyday-tasks.md, block by block: it runs, and it does what the guide says. Keep the methods without a <c>TestMethod</c> attribute in step with the guide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-262")]
public sealed partial class EverydayTasksGuideTests : IDisposable
{
    private readonly TestTempDirectory _directory = new();
    private string _folder = string.Empty;
    private Presentation _deck = null!;
    private Presentation _other = null!;
    private Slide _slide = null!;

    public required TestContext TestContext { get; set; }

    [TestInitialize]
    public void Prepare()
    {
        _folder = _directory.Path;
        _deck = Presentation.Create();
        _slide = AddSlide(_deck, "Title and Content", "Offer for {{customer}}", "Dear {{cust");
        VectorShape content = Content(_slide);
        content.TextBody!.Paragraphs[0].AppendRun("omer}}, in {{year}}").Properties.Bold = true;
        _other = Presentation.Create();
        _ = AddSlide(_other, "Title Slide", "Another deck", "With one slide");
        File.WriteAllText(Path.Combine(_folder, "sales.csv"), "Region,Q1,Q2,Q3,Q4\nNorth,120,135,150,170\nSouth,80,95.5,90,110\n");
        File.WriteAllBytes(Path.Combine(_folder, "logo.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+M8AAAMBAQDJ/pLvAAAAAElFTkSuQmCC"));
    }

    public void Dispose()
    {
        _deck.Dispose();
        _other.Dispose();
        _directory.Dispose();
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestRuns()
    {
        string root = Testing.Corpus.Corpus.Default.RepositoryRoot;
        var lines = File.ReadAllLines(Path.Combine(root, "tests", "PowerSharp.Conversion.Tests", "Docs", "EverydayTasksGuideTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string guide = File.ReadAllText(Path.Combine(root, "docs", "guides", "everyday-tasks.md"));

        // The using directives are compiled with the guide by powersharp-doc-checks snippets.
        string[] code = [.. CodeBlock().Matches(guide).SelectMany(static match => match.Groups[1].Value.Split('\n')).Select(static line => line.Trim()).Where(static line => line.Length > 0 && !Directive().IsMatch(line))];

        Assert.IsNotEmpty(code);
        Assert.IsEmpty(code.Where(line => !lines.Contains(line)).ToArray(), "Lines of the guide that this test does not run.");
    }

    [TestMethod]
    public void Fill_SetsTitleAndContent()
    {
        FillTheTitleAndTheContentOfASlide(_folder);

        using var saved = Presentation.Load(Path.Combine(_folder, "agenda.pptx"));
        Assert.AreEqual("Sales 2026", saved.Slides[0].GetTitle());
        Assert.AreEqual("Agenda", saved.Slides[1].GetTitle());
        Assert.HasCount(3, Content(saved.Slides[1]).TextBody!.Paragraphs);
    }

    [TestMethod]
    public void CsvFile_GivesAChartAndATable_AndTheChartCanBeChanged()
    {
        AChartAndATableFromACsvFile(_folder, _deck, _slide);
        ReadAndChangeTheDataOfAChart(_deck);

        Chart chart = _slide.Shapes.Shapes.OfType<ChartShape>().Single().Chart;
        Assert.AreEqual(18, chart.Series[0].Values[3].Number);
        Assert.AreEqual(95.5, chart.Series[1].Values[1].Number);
        Table table = _deck.Slides[1].Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual("South", table[2, 0].TextBody!.GetPlainText());
        Assert.AreEqual("170", table[1, 4].TextBody!.GetPlainText());
    }

    [TestMethod]
    public void Template_IsFilled_AndKeepsItsRuns()
    {
        FillATemplate(_deck);

        Assert.AreEqual("Offer for Contoso", _slide.GetTitle());
        TextBody body = Content(_slide).TextBody!;
        Assert.AreEqual("Dear Contoso, in 2027", body.GetPlainText());
        Assert.IsTrue(body.Paragraphs[0].Items.OfType<Run>().Last().Properties.Bold);
        Assert.IsNull(body.Paragraphs[0].Items.OfType<Run>().First().Properties.Bold);
    }

    [TestMethod]
    public void Logo_IsDrawnOnTheSlides()
    {
        byte[] before = Pixels();

        ALogoOnEverySlide(_folder, _deck);

        Assert.IsFalse(before.AsSpan().SequenceEqual(Pixels()));
    }

    [TestMethod]
    public void Footer_IsOnTheSlides_AndOnThoseAddedLater()
    {
        AFooterAndSlideNumbers(_deck);

        Slide later = AddSlide(_deck, "Title and Content", "Later", "Text");
        foreach (Slide each in new[] { _slide, later })
        {
            Assert.AreEqual("Contoso", each.HeaderFooter.FooterText);
            Assert.IsTrue(each.HeaderFooter.IsSlideNumberVisible);
        }
    }

    [TestMethod]
    public void Steps_AreNumberedAndLinked()
    {
        NumbersLinksAndAlignmentInText(_slide);

        TextBody body = Content(_slide).TextBody!;
        Assert.HasCount(3, body.Paragraphs);
        Assert.IsInstanceOfType<Bullet.AutoNumber>(body.Paragraphs[1].Properties.Bullet);
        Assert.IsNotNull(body.Paragraphs[2].Items.OfType<Run>().Single().Properties.ClickHyperlink);
    }

    [TestMethod]
    public void Pictures_AndHiddenSlides_AreRemoved()
    {
        PresentationImage image = _deck.Images.AddFile(Path.Combine(_folder, "logo.png"));
        _ = _slide.Shapes.Shapes.AddPicture(image.Reference);
        _ = _slide.Shapes.Shapes.AddPicture(image.Reference);
        _deck.Slides.AddCopy(_slide).Hidden = true;

        RemoveShapesAndSlides(_deck, _slide);

        Assert.AreEqual(1, _deck.Slides.Count);
        Assert.IsEmpty(_slide.Shapes.Shapes.OfType<PictureShape>());
    }

    [TestMethod]
    public void Decks_AreMergedAndSplit()
    {
        MergeDecksAndSplitOne(_folder, _deck, _other);

        Assert.AreEqual(2, _deck.Slides.Count);
        using var second = Presentation.Load(Path.Combine(_folder, "slide-2.pptx"));
        Assert.AreEqual(1, second.Slides.Count);
        Assert.AreEqual("Another deck", second.Slides[0].GetTitle());
    }

    [TestMethod]
    public void Exports_AreWritten()
    {
        PdfAndPictures(_folder, _deck);

        Assert.IsGreaterThan(1000, new FileInfo(Path.Combine(_folder, "deck.pdf")).Length);
        Assert.IsTrue(File.Exists(Path.Combine(_folder, "slide-1.png")));
    }

    [TestMethod]
    public void NotesAndText_AreRead()
    {
        SpeakerNotes(_slide);
        AllTextWithNotes(_deck);

        Assert.AreEqual("Thank the team first.\nThen the numbers.", ExtractedText.Extract(_deck).Slides[0].NotesText);
    }

    [TestMethod]
    public void Translation_ReachesShapesAndTables()
    {
        _slide.Shapes.Shapes.AddTable(1, 1).SetText(0, 0, "cell");

        TranslateWithYourOwnFunction(_deck);

        Assert.AreEqual("OFFER FOR {{CUSTOMER}}", _slide.GetTitle());
        Assert.AreEqual("CELL", _slide.Shapes.Shapes.OfType<Table>().Single()[0, 0].TextBody!.GetPlainText());
    }

    [TestMethod]
    public void ThemeAndAnimation_SurviveASave()
    {
        ChangeColorsAndFontsOfTheTheme(_deck);
        ATransitionAndAnAnimation(_slide);

        using var stream = new MemoryStream();
        _deck.Save(stream, DocumentFormat.Pptx);
        using var saved = Presentation.Load(stream.ToArray());
        Assert.AreEqual("Georgia", saved.Masters[0].Theme.Fonts.Major.Latin.Typeface);
        Assert.AreEqual(TransitionKind.Fade, saved.Slides[0].Transition!.Kind);
        Assert.HasCount(1, saved.Slides[0].Timing!.MainSequence.Effects);
    }

    [TestMethod]
    public void PasswordAndMarkdown_Work()
    {
        APassword(_folder, _deck);
        MarkdownToADeck(_folder);

        Assert.ThrowsExactly<PowerSharp.Primitives.Diagnostics.EncryptedDocumentException>(() => Presentation.Load(Path.Combine(_folder, "secret.pptx")));
        using var plan = Presentation.Load(Path.Combine(_folder, "plan.pptx"));
        Assert.AreEqual("Goals", plan.Slides[1].GetTitle());
    }

    [TestMethod]
    public void Checks_Run()
    {
        _deck.Save(Path.Combine(_folder, "deck.pptx"));

        CheckADeckForProblems(_deck);
        CheckADeckForProblems2(_folder);
    }

    private static void FillTheTitleAndTheContentOfASlide(string folder)
    {
        using var agenda = Presentation.Create();
        _ = AddSlide(agenda, "Title Slide", "Sales 2026", "All regions");
        _ = AddSlide(agenda, "Title and Content", "Agenda", "Results\nPlans\nQuestions");
        agenda.Save(Path.Combine(folder, "agenda.pptx"));
    }

    private static void AChartAndATableFromACsvFile(string folder, Presentation deck, Slide slide)
    {
        string[][] rows = [.. File.ReadAllLines(Path.Combine(folder, "sales.csv")).Select(line => line.Split(','))];
        var box = new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(11), Length.FromInches(5));

        NewChartSeries[] series = [.. rows.Skip(1).Select(row => new NewChartSeries(row[0], [.. row.Skip(1).Select(value => (double?)double.Parse(value, CultureInfo.InvariantCulture))]))];
        Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, box, new NewChartData(rows[0][1..], series)).Chart;
        _ = chart.SetTitle("Revenue");
        _ = chart.ShowLegend(LegendPosition.Bottom);

        Slide numbers = deck.Slides.Add(deck.Masters[0].Layouts.FindByName("Title Only")!);
        Table table = numbers.Shapes.Shapes.AddTableFromData(rows, box);
    }

    private static void ReadAndChangeTheDataOfAChart(Presentation deck)
    {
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
    }

    private static void FillATemplate(Presentation deck)
    {
        foreach ((string mark, string value) in new Dictionary<string, string> { ["{{customer}}"] = "Contoso", ["{{year}}"] = "2027" })
        {
            Console.WriteLine($"{mark}: {deck.ReplaceText(mark, value).Replaced}");
        }
    }

    private static void ALogoOnEverySlide(string folder, Presentation deck)
    {
        using FileStream file = File.OpenRead(Path.Combine(folder, "logo.png"));
        PresentationImage logo = deck.Images.Add(file);
        var corner = new Rect2D(Length.FromInches(12), Length.FromInches(0.25), Length.FromInches(1), Length.FromInches(1));
        foreach (SlideMaster master in deck.Masters)
        {
            master.Shapes.Shapes.AddPicture(logo.Reference, corner, PictureFit.Contain).AltText = "Logo of Contoso";
        }
    }

    private static void AFooterAndSlideNumbers(Presentation deck)
    {
        deck.HeaderFooter.Apply(new HeaderFooterSettings { FooterText = "Contoso", SlideNumberVisible = true });
    }

    private static void NumbersLinksAndAlignmentInText(Slide slide)
    {
        var steps = (VectorShape)slide.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderRole.Object);
        steps.EnsureTextBody().SetText("Install\nWrite\nRun");
        foreach (Paragraph step in steps.TextBody!.Paragraphs)
        {
            step.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
            step.Properties.Alignment = ParagraphAlignment.Left;
        }

        steps.TextBody.Paragraphs[2].Items.OfType<Run>().First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com");
    }

    private static void RemoveShapesAndSlides(Presentation deck, Slide slide)
    {
        foreach (Shape picture in slide.Shapes.Shapes.Where(shape => shape is PictureShape).ToList())
        {
            _ = slide.Shapes.Shapes.Remove(picture);
        }

        foreach (Slide hidden in deck.Slides.Where(each => each.Hidden).ToList())
        {
            hidden.Remove();
        }
    }

    private static void MergeDecksAndSplitOne(string folder, Presentation deck, Presentation other)
    {
        _ = deck.Importer.ImportSlides(other, [.. other.Slides], deck.Slides.Count);

        foreach (Slide each in deck.Slides)
        {
            using var single = Presentation.Create();
            _ = single.Importer.ImportSlides(deck, [each], 0);
            single.Save(Path.Combine(folder, $"slide-{each.Number}.pptx"));
        }
    }

    private static void PdfAndPictures(string folder, Presentation deck)
    {
        _ = deck.SaveAsPdf(Path.Combine(folder, "deck.pdf"));
        foreach (Slide each in deck.Slides)
        {
            using RenderedImage image = each.RenderToImage(new RasterOptions { Width = 1280 });
            image.Save(Path.Combine(folder, $"slide-{each.Number}.png"));
        }
    }

    private static void AllTextWithNotes(Presentation deck)
    {
        foreach (SlideTextParts text in ExtractedText.Extract(deck).Slides)
        {
            Console.WriteLine($"{text.Number}: {text.Text}");
            Console.WriteLine($"Notes: {text.NotesText}");
        }
    }

    private static void SpeakerNotes(Slide slide)
    {
        slide.EnsureNotes().Text = "Thank the team first.\nThen the numbers.";
        Console.WriteLine(slide.Notes?.Text);
    }

    private static void TranslateWithYourOwnFunction(Presentation deck)
    {
        Func<string, string> translate = text => text.ToUpperInvariant();
        foreach (TextBody body in deck.GetTextBodies(includeMasters: false))
        {
            foreach (Run run in body.Paragraphs.SelectMany(paragraph => paragraph.Items).OfType<Run>())
            {
                run.Text = translate(run.Text);
            }
        }
    }

    private static void ChangeColorsAndFontsOfTheTheme(Presentation deck)
    {
        foreach (SlideMaster master in deck.Masters)
        {
            master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 120, 80);
            master.Theme.Fonts.Major.Latin = master.Theme.Fonts.Major.Latin with { Typeface = "Georgia" };
        }
    }

    private static void ATransitionAndAnAnimation(Slide slide)
    {
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromSeconds(1);
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.Shapes[^1], EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
    }

    private static void APassword(string folder, Presentation deck)
    {
        using var password = SecretValue.FromChars("correct horse battery staple");
        deck.Security.SetPassword(password);
        deck.Save(Path.Combine(folder, "secret.pptx"));
        using var opened = Presentation.Load(Path.Combine(folder, "secret.pptx"), new LoadOptions { Password = password });
    }

    private static void MarkdownToADeck(string folder)
    {
        MarkdownImportResult result = MarkdownImporter.Import("# Plan\n\nThe team\n\n## Goals\n\n- Grow\n- Save money\n");
        using Presentation plan = result.Presentation ?? throw new InvalidOperationException(result.Report.Errors[0].Message);
        plan.Save(Path.Combine(folder, "plan.pptx"));
    }

    private static void CheckADeckForProblems(Presentation deck)
    {
        LintReport report = new DeckLinter().Lint(deck);
        foreach (LintFinding finding in report.Findings)
        {
            Console.WriteLine($"{finding.Severity} {finding.RuleId} {finding.Ref}: {finding.Message}");
        }
    }

    private static void CheckADeckForProblems2(string folder)
    {
        using var checkedDeck = Presentation.Load(Path.Combine(folder, "deck.pptx"));
        foreach (LoadRepair repair in checkedDeck.LoadReport.Repairs)
        {
            Console.WriteLine($"{repair.PartName}: {repair.Description}");
        }
    }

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

    private static VectorShape Content(Slide page)
    {
        return page.Shapes.Shapes.OfType<VectorShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Object);
    }

    private byte[] Pixels()
    {
        using RenderedImage image = _slide.RenderToImage(new RasterOptions { Width = 320 });
        using var stream = new MemoryStream();
        image.Save(stream, RasterFormat.Png);
        return stream.ToArray();
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"^using [\w.]+;$")]
    private static partial Regex Directive();
}
