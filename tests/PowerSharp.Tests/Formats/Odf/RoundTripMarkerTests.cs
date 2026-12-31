// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of what the round-trip markers bring back that ODF has no place for (T23.19.03, FR-ODP-089): the placeholders of a master, the kind and index of a placeholder, the order of the
/// shapes on masters and layouts, the type of a layout, and the date, footer and slide number of a slide as the shapes that they were.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-089")]
[Requirement("TR-ODP-005")]
public sealed class RoundTripMarkerTests
{
    private static readonly Rect2D s_box = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(4));

    private static byte[] Save(Presentation presentation, OdfExtensions extensions = OdfExtensions.PowerSharpRoundTrip)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = extensions } });
        OdfSchemaValidation.AssertValidWhenCached(stream.ToArray(), extensions == OdfExtensions.None);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file));
    }

    private static string[] Describe(SlideBase page)
    {
        return [.. page.Shapes.Shapes.Select(static shape => shape.Name + "|" + shape.Placeholder?.Type + "|" + shape.Placeholder?.Index + "|" + shape.Placeholder?.Size)];
    }

    private static string Entry(byte[] file, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    [Requirement("FR-ODP-084")]
    [Requirement("FR-ODP-201")]
    public void EmptyFooterOfTheMaster_ShowsTheFooterOfTheSlides()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(master.Layouts[0]);
        TextBody place = FooterOf(master);
        Assert.IsEmpty(place.Paragraphs[0].Items);
        place.ListStyle.GetOrCreateLevel(0).Alignment = ParagraphAlignment.Right;
        slide.HeaderFooter.FooterText = "Quarter";

        // Without the field in the master page, no program shows the footer that the slides declare.
        byte[] plain = Save(presentation, OdfExtensions.None);
        string styles = Entry(plain, "styles.xml");
        Assert.AreEqual(CountOf(styles, "presentation:class=\"footer\""), CountOf(styles, "<presentation:footer"));

        using Presentation first = Load(Save(presentation));
        using Presentation back = Load(Save(first));
        foreach (Presentation read in (Presentation[])[first, back])
        {
            TextBody again = FooterOf(read.Masters[0]);
            Assert.IsEmpty(again.Paragraphs[0].Items);
            Assert.AreEqual(ParagraphAlignment.Right, again.ListStyle.GetLevel(0)!.Alignment);
        }

        Shape footer = back.Slides[0].Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Footer);
        TextBody text = ((VectorShape)footer).TextBody!;
        Assert.AreEqual("Quarter", ((Run)text.Paragraphs[0].Items[0]).Text);
        Assert.AreEqual(ParagraphAlignment.Right, text.Paragraphs[0].GetEffective().Alignment);
    }

    [TestMethod]
    [Requirement("FR-ODP-035")]
    [Requirement("FR-ODP-113")]
    public void ConnectorOfTheMaster_KeepsItsEndsInEveryMasterPage()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        _ = presentation.Slides.Add(master.Layouts[0]);
        _ = presentation.Slides.Add(master.Layouts[1]);
        Shape from = master.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(2), Length.FromCentimeters(1)));
        Shape to = master.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(6), Length.FromCentimeters(1), Length.FromCentimeters(2), Length.FromCentimeters(1)));
        _ = master.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(from, 3), ConnectorEndpoint.To(to, 1));

        byte[] file = Save(presentation);

        // Each master page repeats the shapes of the master, and an identifier is unique in its file.
        string styles = Entry(file, "styles.xml");
        string[] ids = [.. styles.Split("xml:id=\"").Skip(1).Select(static rest => rest[..rest.IndexOf('"', StringComparison.Ordinal)])];
        Assert.IsGreaterThanOrEqualTo(4, ids.Length);
        CollectionAssert.AllItemsAreUnique(ids);
        Assert.AreEqual(ids.Length, CountOf(styles, "draw:start-shape=") + CountOf(styles, "draw:end-shape="));
        using Presentation back = Load(file);
        Assert.IsFalse(back.LoadDiagnostics.Entries.Any(static entry => entry.Code.ToString() == "PS2306"));
    }

    [TestMethod]
    [Requirement("FR-ODP-206")]
    [Requirement("FR-ODP-023")]
    public void DatesOfAMasterAndASlide_HaveStylesOfTheirOwnInAFlatDocument()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        Slide slide = presentation.Slides.Add(master.Layouts[0]);
        foreach (SlideBase page in (SlideBase[])[master, slide])
        {
            VectorShape box = page.Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(5), Length.FromCentimeters(1)));
            _ = box.TextBody!.Paragraphs[0].AppendField(TextFieldKind.DateTimeFormat(4));
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Fodp);

        using Presentation back = Load(stream.ToArray());
        foreach (SlideBase page in (SlideBase[])[back.Masters[0], back.Slides[0]])
        {
            Assert.IsTrue(page.Shapes.Shapes.OfType<VectorShape>().Any(static shape => shape.TextBody?.Paragraphs[0].Items.OfType<TextField>().Any(static field => field.Type.DateTimeFormatNumber == 4) == true));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-206")]
    public void DateFormatOfAPlaceholder_OutlivesASecondSave()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.HeaderFooter.DateTime = DateTimeItem.Auto(TextFieldKind.DateTimeFormat(4));

        using Presentation first = Load(Save(presentation));
        using Presentation back = Load(Save(first));

        foreach (Presentation read in (Presentation[])[first, back])
        {
            Shape date = read.Slides[0].Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.DateTime);
            Assert.AreEqual(4, ((TextField)((VectorShape)date).TextBody!.Paragraphs[0].Items[0]).Type.DateTimeFormatNumber);
        }
    }

    [TestMethod]
    [DataRow(OdfExtensions.PowerSharpRoundTrip)]
    [DataRow(OdfExtensions.None)]
    [Requirement("FR-ODP-192")]
    public void ParagraphOutsideLists_HasNoBullet(OdfExtensions extensions)
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout layout = master.Layouts.First(static layout => layout.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type == PlaceholderRole.Object));
        TextBody body = BodyOf(presentation.Slides.Add(layout));
        body.SetText("With\nWithout");
        body.Paragraphs[1].Properties.Bullet = new Bullet.None();
        Assert.AreEqual(BulletKind.Character, body.Paragraphs[0].GetEffective().Bullet.Kind);

        // ODF gives a bullet to list items only; in the model the paragraph would inherit that of the master.
        using Presentation back = Load(Save(presentation, extensions));

        TextBody read = BodyOf(back.Slides[0]);
        Assert.AreEqual(BulletKind.Character, read.Paragraphs[0].GetEffective().Bullet.Kind);
        Assert.AreEqual(BulletKind.None, read.Paragraphs[1].GetEffective().Bullet.Kind);

        static TextBody BodyOf(Slide slide)
        {
            return ((VectorShape)slide.Shapes.Shapes.First(static shape => shape.Placeholder?.Type is PlaceholderRole.Object or PlaceholderRole.Body)).TextBody!;
        }
    }

    private static int CountOf(string text, string part)
    {
        return text.Split(part).Length - 1;
    }

    private static TextBody FooterOf(SlideBase page)
    {
        return ((VectorShape)page.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Footer)).TextBody!;
    }

    [TestMethod]
    [DataRow("ctrTitle", null)]
    [DataRow("obj", 13u)]
    [DataRow("sldNum", 4294967295u)]
    [DataRow("cameo", 2u)]
    public void Marker_FormatsAndParses(string token, uint? index)
    {
        foreach (bool prompt in (bool[])[false, true])
        {
            var placeholder = Placeholder.FromTypeToken(token, index, PlaceholderOrientation.Vertical, PlaceholderExtent.Quarter, prompt);
            Assert.AreEqual(placeholder, PlaceholderMarker.Parse(PlaceholderMarker.Format(placeholder)));
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("obj")]
    [DataRow("obj -1 horz full")]
    [DataRow("obj 1 sideways full")]
    [DataRow("obj 1 horz tiny")]
    [DataRow("obj 1 horz full other")]
    [DataRow(" 1 horz full")]
    [DataRow("obj 99999999999 horz full")]
    public void Marker_InvalidValueIsNone(string? value)
    {
        Assert.IsNull(PlaceholderMarker.Parse(value));
    }

    [TestMethod]
    public void MastersAndLayouts_ComeBackWithTheirPlaceholdersInOrder()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout layout = master.Layouts.First(static item => item.LayoutType == SlideLayoutKind.TwoObjects);
        master.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, s_box).Name = "Band";
        layout.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, s_box).Name = "Dot";
        _ = presentation.Slides.Add(layout);

        using Presentation loaded = Load(Save(presentation));

        Assert.AreSequenceEqual(Describe(master), Describe(loaded.Masters[0]));
        SlideLayout read = loaded.Masters[0].Layouts.Single();
        Assert.AreEqual((layout.Name, layout.LayoutType), (read.Name, read.LayoutType));
        Assert.AreSequenceEqual(Describe(layout), Describe(read));
        Assert.AreSequenceEqual(Describe(presentation.Slides[0]), Describe(loaded.Slides[0]));
    }

    [TestMethod]
    public void HeaderFooterItems_ComeBackAsTheShapesThatTheyWere()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.HeaderFooter.FooterText = "Own footer";
        slide.HeaderFooter.SetSlideNumberVisible(true);
        slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, s_box).Name = "Last";
        Shape footer = slide.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Footer);
        footer.Name = "My footer";
        footer.DeclaredTransform = new DeclaredTransform(s_box.Location, s_box.Size, null, null, null);

        byte[] file = Save(presentation);
        using Presentation loaded = Load(file);

        Assert.AreSequenceEqual(Describe(slide), Describe(loaded.Slides[0]));
        Shape read = loaded.Slides[0].Shapes.FindByName("My footer").Single();
        Assert.AreEqual(3.0, read.GetEffectiveFrame().Value.Y.ToCentimeters(), 0.01);
        Assert.AreEqual("Own footer", loaded.Slides[0].HeaderFooter.FooterText);
        Assert.Contains("footer-decl", Entry(file, "content.xml"), "another program reads the declaration");
    }

    [TestMethod]
    public void TextOfTheFooterOfAMaster_ComesBackInPlaceOfTheField()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        var footer = (VectorShape)layout.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderRole.Footer);
        _ = footer.TextBody!.Paragraphs[0].AppendRun("Company");
        _ = presentation.Slides.Add(layout);

        byte[] marked = Save(presentation);
        using Presentation loaded = Load(marked);
        using Presentation plain = Load(Save(presentation, OdfExtensions.None));

        Assert.AreEqual("Company", TextOf(loaded));
        Assert.AreEqual(string.Empty, TextOf(plain));
        Assert.Contains("<presentation:footer ", Entry(marked, "styles.xml"), "another program shows the footer of the slide");

        static string TextOf(Presentation deck)
        {
            return AgentText.GetText(((VectorShape)deck.Masters[0].Layouts[0].Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderRole.Footer)).TextBody!);
        }
    }

    // PowerPoint makes such placeholders, and a sound without a name, of an OpenDocument file.
    [TestMethod]
    public void PlaceholdersThatAreTextBoxes_AndShapesWithoutAName_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.First(static layout => layout.Shapes.Descendants().Any(static shape => shape.Placeholder?.Type == PlaceholderRole.Title)));
        SlideBase[] pages = [presentation.Masters[0], slide];
        foreach (SlideBase page in pages)
        {
            VectorShape[] placeholders = PlaceholdersOf(page);
            placeholders[0].IsTextBox = true;
            placeholders[^1].Name = string.Empty;
        }

        byte[] file = Save(presentation);
        using Presentation loaded = Load(file);
        using Presentation again = Load(Save(loaded));

        foreach (Presentation read in (Presentation[])[loaded, again])
        {
            CollectionAssert.AreEqual(PlaceholdersOf(pages[0]).Select(Show).ToArray(), PlaceholdersOf(read.Masters[0]).Select(Show).ToArray());
            CollectionAssert.AreEqual(PlaceholdersOf(pages[1]).Select(Show).ToArray(), PlaceholdersOf(read.Slides[0]).Select(Show).ToArray());
        }

        static VectorShape[] PlaceholdersOf(SlideBase page)
        {
            return [.. page.Shapes.Descendants().OfType<VectorShape>().Where(static shape => shape.Placeholder is not null)];
        }

        static string Show(VectorShape shape)
        {
            return shape.Placeholder!.Value.Type + " " + shape.Kind + " '" + shape.Name + "'";
        }
    }

    [TestMethod]
    public void WithoutMarkers_NothingOfThemIsWritten()
    {
        using var presentation = Presentation.Create();
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).HeaderFooter.FooterText = "Footer";

        byte[] file = Save(presentation, OdfExtensions.None);

        Assert.DoesNotContain("urn:powersharp", Entry(file, "content.xml"));
        Assert.DoesNotContain("urn:powersharp", Entry(file, "styles.xml"));
        using Presentation loaded = Load(file);
        Assert.AreEqual("Footer", loaded.Slides[0].HeaderFooter.FooterText);
    }

    // A picture may be gray and then black and white: both are draw:color-mode, which an element has once.
    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void Picture_WithTwoEffectsForOneProperty_IsSaved()
    {
        using var presentation = Presentation.Create();
        PictureShape picture = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(new ImageReference(presentation.Images.Add(TestPng.Create(4, 2)).Id), s_box);
        picture.Fill = picture.Fill with { Blip = picture.Fill.Blip.WithEffects([new GrayscaleEffect(), new BiLevelEffect(Ratio.FromPercent(50))]) };

        byte[] file = Save(presentation);

        Assert.Contains("draw:color-mode=\"mono\"", Entry(file, "content.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-382")]
    public void Table_HiddenTextOfAMergedCellIsKept()
    {
        using var presentation = Presentation.Create();
        Table table = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTable(2, 2, s_box);
        table[0, 0].EnsureTextBody().SetText("shown");
        table.MergeCells(new TableRange(0, 0, 1, 2));
        table[0, 1].EnsureTextBody().SetText("hidden");

        using Presentation loaded = Load(Save(presentation));

        Table read = loaded.Slides[0].Shapes.Descendants().OfType<Table>().Single();
        Assert.AreEqual(("shown", "hidden", 2), (read[0, 0].TextBody!.GetPlainText(), read[0, 1].TextBody!.GetPlainText(), read[0, 0].ColumnSpan));
    }
}
