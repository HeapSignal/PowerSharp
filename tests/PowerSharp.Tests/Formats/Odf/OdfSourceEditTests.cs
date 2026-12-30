// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Odf;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests that a save of an ODF file of LibreOffice says what was edited after the read, for each thing that the save otherwise takes from the file (T23.25.02, TR-ODP-002): tables, lists, charts,
/// formulas, pictures, media, comments, notes pages, settings and styles.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-371")]
public sealed partial class OdfSourceEditTests
{
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly SolidFill s_fill = new(ColorSpec.FromSrgb(1, 2, 3));

    private static readonly Dictionary<string, (string Deck, Action<Presentation> Edit, Func<Presentation, object?> Read)> s_edits = new()
    {
        ["cell text"] = ("odp-tables", static deck => Table(deck)[0, 0].EnsureTextBody().SetText("Edited"), static deck => Table(deck)[0, 0].TextBody!.GetPlainText()),
        ["cell fill"] = ("odp-tables", static deck => Table(deck)[0, 0].Format.Fill = s_fill, static deck => Table(deck)[0, 0].Format.Fill),
        ["first row"] = ("odp-tables", static deck => Table(deck).Options = Table(deck).Options with { FirstRow = !Table(deck).Options.FirstRow }, static deck => Table(deck).Options.FirstRow),
        ["row removed"] = ("odp-tables", static deck => Table(deck).DeleteRows(0, 1), static deck => Table(deck).Rows.Count),
        ["chart title"] = ("odp-charts", static deck => Find<ChartShape>(deck).Chart.SetTitle("Edited"), static deck => Find<ChartShape>(deck).Chart.Title?.GetEffectiveText()),
        ["picture"] = ("odp-pictures-objects", static deck => Picture(deck).ReplaceImage(new ImageReference(deck.Images.Add(PowerSharp.Tests.Agent.Builder.TestPng.Create(3, 2)).Id)), static deck => Picture(deck).Image!.Value.Resolve(deck).NaturalSize),
        ["notes text"] = ("odp-notes-comments-settings", static deck => deck.Slides[0].EnsureNotes().NotesText!.SetText("Edited"), static deck => deck.Slides[0].Notes!.NotesText!.GetPlainText()),
        ["comment text"] = ("odp-notes-comments-settings", static deck => Comment(deck).Text = "Edited", static deck => Comment(deck).Text),
        ["comment date"] = ("odp-notes-comments-settings", static deck => Comment(deck).Created = new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero), static deck => Comment(deck).Created?.DateTime),
        ["show"] = ("odp-notes-comments-settings", static deck => deck.SlideShow.ShowAnimation = deck.SlideShow.ShowAnimation == false, static deck => deck.SlideShow.ShowAnimation != false),
        ["master shape"] = ("odp-notes-comments-settings", static deck => deck.Masters[0].Shapes.Shapes.OfType<VectorShape>().First().Format.Fill = s_fill, static deck => deck.Masters[0].Shapes.Shapes.OfType<VectorShape>().First().Format.Fill),
        ["media loop"] = ("odp-animation-media", static deck => Media(deck).Playback = Media(deck).Playback with { Loop = !Media(deck).Playback.Loop }, static deck => Media(deck).Playback.Loop),
    };

    private static readonly ConditionalWeakTable<Presentation, byte[]> s_sources = [];

    private static IEnumerable<object[]> Edits => s_edits.Keys.Select(static name => new object[] { name });

    private static T Find<T>(Presentation deck)
        where T : Shape
    {
        return deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<T>().First();
    }

    private static Table Table(Presentation deck)
    {
        return Find<Table>(deck);
    }

    private static MediaShape Media(Presentation deck)
    {
        return Find<MediaShape>(deck);
    }

    private static PictureShape Picture(Presentation deck)
    {
        return deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<PictureShape>().First(static shape => shape is not MediaShape);
    }

    private static Comment Comment(Presentation deck)
    {
        return deck.Slides.SelectMany(static slide => slide.Comments).First();
    }

    private static Presentation Load(string name)
    {
        CorpusFile? file = CorpusApi.Default.Files.FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        byte[] bytes = file.ReadAllBytes();
        var presentation = Presentation.Load(bytes, new LoadOptions { Format = DocumentFormat.Odp });
        s_sources.Add(presentation, bytes);
        return presentation;
    }

    private static byte[] Save(Presentation presentation, OdpSaveOptions? options = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, options is null ? null : new SaveOptions { Odp = options });
        byte[] bytes = stream.ToArray();
        IReadOnlyList<string> findings = OdfPackageValidator.Validate(bytes);
        Assert.IsEmpty(findings, string.Join("; ", findings));
        AssertNoNewSchemaErrors(presentation, bytes);
        return bytes;
    }

    // LibreOffice leaves out attributes that the schemas require, templates of tables without their corners for example. What the save takes from the file has those errors too, and the save adds none.
    private static void AssertNoNewSchemaErrors(Presentation presentation, byte[] written)
    {
        if (!OdfSchemaValidation.IsCached)
        {
            return;
        }

        string[] known = s_sources.TryGetValue(presentation, out byte[]? source) ? [.. OdfSchemaValidation.Validate(source).Select(WithoutPlaces)] : [];
        string[] added = [.. OdfSchemaValidation.Validate(written).Select(WithoutPlaces).Except(known)];
        Assert.IsEmpty(added, string.Join("; ", added));
    }

    private static string WithoutPlaces(string error)
    {
        return PlacePattern().Replace(error, string.Empty);
    }

    [GeneratedRegex("\\[[0-9]+\\]| [0-9]+(?=/)", RegexOptions.CultureInvariant)]
    private static partial Regex PlacePattern();

    private static XDocument Part(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        using Stream part = archive.GetEntry(name)!.Open();
        return XDocument.Load(part);
    }

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void Save_Edited_IsReadAgain(string name)
    {
        (string deck, Action<Presentation> edit, Func<Presentation, object?> read) = s_edits[name];
        using Presentation presentation = Load(deck);
        object? before = read(presentation);

        // A save before the edit fills what the save remembers.
        _ = Save(presentation);
        edit(presentation);
        object? edited = read(presentation);
        Assert.AreNotEqual(before, edited);

        using var again = Presentation.Load(Save(presentation));

        Assert.AreEqual(edited, read(again));
    }

    [TestMethod]
    public void Save_ChartEdited_LeavesThePictureOfTheOldOne()
    {
        using Presentation presentation = Load("odp-charts");
        int before = Part(Save(presentation), "content.xml").Descendants(s_draw + "image").Count();
        ChartShape chart = Find<ChartShape>(presentation);
        _ = chart.Chart.SetTitle("Edited");
        string own = Path.GetFileName((string)Part(Save(presentation), "content.xml").Descendants(s_draw + "object").First().Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!);

        string[] images = [.. Part(Save(presentation), "content.xml").Descendants(s_draw + "image").Select(static image => (string)image.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!)];

        Assert.HasCount(before - 1, images);
        Assert.IsFalse(images.Any(image => Path.GetFileName(image) == own));
    }

    // The style of the cells of a template is that of the file only while the table style is.
    [TestMethod]
    public void Save_TableStyleReplaced_NamesNoTemplateOfTheFile()
    {
        using Presentation presentation = Load("odp-tables");
        Table table = presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Table>().First(static table => table.Style is not NoTableStyle);
        XElement[] kept = [.. Part(Save(presentation), "content.xml").Descendants(s_table + "table")];
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1Accent1);

        XElement[] written = [.. Part(Save(presentation), "content.xml").Descendants(s_table + "table")];

        int[] changed = [.. Enumerable.Range(0, kept.Length).Where(i => (string?)kept[i].Attribute(s_table + "template-name") != (string?)written[i].Attribute(s_table + "template-name"))];
        Assert.HasCount(1, changed);
    }

    [TestMethod]
    [Requirement("FR-ODP-018")]
    public void Save_Version_IsThatOfTheFileUnlessTheOptionsSayOne()
    {
        using Presentation presentation = Load("odp-tables");

        Assert.AreEqual("1.4", (string?)Part(Save(presentation), "content.xml").Root!.Attribute(s_office + "version"));
        Assert.AreEqual("1.3", (string?)Part(Save(presentation, new OdpSaveOptions { Version = OdfVersion.Odf13 }), "content.xml").Root!.Attribute(s_office + "version"));
        using var created = Presentation.Create();
        _ = created.Slides.Add(created.Masters[0].Layouts[0]);
        Assert.AreEqual("1.3", (string?)Part(Save(created), "content.xml").Root!.Attribute(s_office + "version"));
    }

    [TestMethod]
    public void Save_SlideCopied_HasTheContentTwice()
    {
        using Presentation presentation = Load("odp-pictures-objects");
        int count = presentation.Slides[0].Shapes.Descendants().Count();
        _ = presentation.Slides.AddCopy(presentation.Slides[0]);

        using var again = Presentation.Load(Save(presentation));

        Assert.AreEqual(count, again.Slides[0].Shapes.Descendants().Count());
        Assert.AreEqual(count, again.Slides[^1].Shapes.Descendants().Count());
    }
}
