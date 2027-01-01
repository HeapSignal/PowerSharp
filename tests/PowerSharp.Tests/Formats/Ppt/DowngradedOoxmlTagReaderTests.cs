// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;
using PowerSharp.Tests.Media.Models;
using PowerSharp.Tests.Pictures;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>The private tag gives back what the binary format cannot hold, while nobody has changed the slide (T22.23.02, FR-PPT-370).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-370")]
public sealed class DowngradedOoxmlTagReaderTests
{
    private static readonly EffectList s_glow = new(Glow: new Glow(ColorSpec.FromHex("FFC000"), new Length(63_500)));

    // One pixel; the byte at 13 is the red of its color.
    private static readonly byte[] s_gif = [.. "GIF89a"u8, 1, 0, 1, 0, 0x80, 0, 0, 1, 0, 0, 0xFF, 0xFF, 0xFF, 0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0, 0x3B];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Shape_ComesBackInItsPlace_WithItsId(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, "Behind");
        VectorShape glowing = AddShape(slide, "Glowing");
        glowing.Format.Effects = s_glow;
        glowing.TextBody!.SetText("text");
        _ = AddShape(slide, "Front");

        using Presentation read = Load(SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords), out string[] codes);

        ShapeList shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual("Behind Glowing Front", string.Join(' ', shapes.Select(static shape => shape.Name)));
        Assert.AreEqual(s_glow, EffectsOf(shapes[1]));
        Assert.AreEqual(glowing.Id, shapes[1].Id);
        Assert.AreEqual(glowing.DeclaredTransform, shapes[1].DeclaredTransform);
        Assert.AreEqual("text", ((VectorShape)shapes[1]).TextBody!.GetPlainText());
        Assert.DoesNotContain("PS2211", codes);
        Assert.DoesNotContain("PS2212", codes);
    }

    [TestMethod]
    public void ChangedSlide_IsReadFromItsRecords()
    {
        using var presentation = Presentation.Create();
        VectorShape glowing = AddShape(AddSlide(presentation), "Glowing");
        glowing.Format.Effects = s_glow;
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);

        using Presentation read = Load(Replace(file, "Glowing", "Changed"), out string[] codes);

        Shape shape = read.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual("Changed", shape.Name);
        Assert.IsNull(EffectsOf(shape)?.Glow);
        Assert.Contains("PS2211", codes);
    }

    [TestMethod]
    public void ChangedHash_AndBrokenPackage_LeaveTheRecords()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);
        int data = file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) + (DowngradedOoxmlTagWriter.TagName.Length * 2) + RecordHeader.Size;

        byte[] otherHash = [.. file];
        otherHash[data] ^= 1;
        using Presentation first = Load(otherHash, out string[] codes);
        Assert.IsNull(EffectsOf(first.Slides[0].Shapes.Shapes.Single())?.Glow);
        Assert.Contains("PS2211", codes);

        byte[] noPackage = [.. file];
        noPackage.AsSpan(data + 32, 300).Fill(0xFF);
        using Presentation second = Load(noPackage, out codes);
        Assert.IsNull(EffectsOf(second.Slides[0].Shapes.Shapes.Single())?.Glow);
        Assert.Contains("PS2212", codes);
    }

    [TestMethod]
    public void WithoutTheRoundTripRecords_TheTagDoesNotCount()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;

        using Presentation read = LoadRecords(SaveFile(presentation));

        Assert.IsNull(EffectsOf(read.Slides[0].Shapes.Shapes.Single())?.Glow);
    }

    // The slide without the glow has the records that it had with it, so an old tag would bring the glow back.
    [TestMethod]
    public void LaterSaveWithoutTheOption_HasNoTag()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;
        using Presentation read = Load(SaveFile(presentation), out _);
        ((VectorShape)read.Slides[0].Shapes.Shapes.Single()).Format.Effects = null;

        byte[] file = SaveFile(read, isOn: false);

        Assert.IsLessThan(0, file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)));
        using Presentation again = Load(file, out _);
        Assert.IsNull(EffectsOf(again.Slides[0].Shapes.Shapes.Single())?.Glow);
    }

    [TestMethod]
    public void Links_Pictures_AndCharts_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        ChartShape chart = slide.Shapes.Shapes.AddChart(ChartVariant.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));
        PictureShape picture = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Format.Effects = s_glow;
        picture.ClickAction = Hyperlink.ToSlide(second);
        VectorShape text = AddShape(slide, "Text");
        text.Format.Effects = s_glow;
        text.TextBody!.SetText("go");
        text.TextBody.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToSlide(second);

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeList shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual(chart.Chart.Series.Count, ((ChartShape)shapes[0]).Chart.Series.Count);
        var image = (PictureShape)shapes[1];
        Assert.AreEqual(s_glow, image.Format.Effects);
        Assert.AreSame(read.Slides[1], image.ClickAction!.TargetSlide);
        CollectionAssert.AreEqual(PictureDeck.Png(1, 1), read.Images.FindForUse(image.Fill.Blip.Image!.Value)!.ReadAllBytes().ToArray());
        Assert.AreSame(read.Slides[1], ((VectorShape)shapes[2]).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink!.TargetSlide);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        Assert.HasCount(3, saved.Slides[0].Shapes.Shapes);
    }

    // The format has no form for a GIF, and nothing here converts it. What a picture loses is known when its own slide is written, not when the first one is.
    [TestMethod]
    public void PicturesWithoutABinaryForm_ComeBackOnEverySlide()
    {
        using var presentation = Presentation.Create();
        for (byte i = 1; i <= 3; i++)
        {
            byte[] image = [.. s_gif];
            image[13] = i;
            _ = AddSlide(presentation).Shapes.Shapes.AddPicture(presentation.Images.Add(image).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        }

        using Presentation read = Load(SaveFile(presentation), out _);

        for (int i = 0; i < 3; i++)
        {
            PictureShape picture = Assert.IsInstanceOfType<PictureShape>(read.Slides[i].Shapes.Shapes.Single(), "slide " + (i + 1));
            Assert.AreEqual(i + 1, read.Images.FindForUse(picture.Fill.Blip.Image!.Value)!.ReadAllBytes().Span[13], "slide " + (i + 1));
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PicturesOfMastersAndLayouts_ComeBack(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout title = master.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Title);
        _ = presentation.Slides.Add(title);
        foreach (SlideBase page in new SlideBase[] { master, title })
        {
            _ = page.Shapes.Shapes.AddPicture(presentation.Images.Add(s_gif).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
            AddShape(page, "Glowing").Format.Effects = s_glow;
        }

        using Presentation read = Load(SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords), out string[] codes);

        foreach (SlideBase page in new SlideBase[] { read.Masters[0], read.Slides[0].Layout! })
        {
            PictureShape picture = page.Shapes.Shapes.OfType<PictureShape>().Single();
            CollectionAssert.AreEqual(s_gif, read.Images.FindForUse(picture.Fill.Blip.Image!.Value)!.ReadAllBytes().ToArray());
            Assert.AreEqual(s_glow, EffectsOf(ShapeOf(page, "Glowing")));
        }

        CollectionAssert.AreEqual(RolesOf(master), RolesOf(read.Masters[0]));
        Assert.DoesNotContain("PS2211", codes);
        using Presentation later = Load(SaveFile(read, isOn: false), out _);
        Assert.IsEmpty(later.Masters[0].Shapes.Shapes.OfType<PictureShape>());

        static PlaceholderRole[] RolesOf(SlideBase page)
        {
            return [.. page.Shapes.Shapes.Where(static shape => shape.Placeholder is not null).Select(static shape => shape.Placeholder!.Value.Type)];
        }
    }

    [TestMethod]
    public void PictureWithoutAnImage_ComesBackAsAPicture()
    {
        using var presentation = Presentation.Create();
        PictureShape picture = AddSlide(presentation).Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Name = "Empty";
        picture.Fill = new PictureFill(new Blip());

        using Presentation read = Load(SaveFile(presentation), out _);

        PictureShape found = Assert.IsInstanceOfType<PictureShape>(read.Slides[0].Shapes.Shapes.Single());
        Assert.AreEqual("Empty", found.Name);
        Assert.IsNull(found.Fill.Blip.Image);
    }

    [TestMethod]
    public void ShapeInAGroup_ComesBackInTheGroup_AndConnectorsStayGlued()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        VectorShape first = AddShape(slide, "First");
        VectorShape glowing = AddShape(slide, "Glowing");
        glowing.Format.Effects = s_glow;
        VectorShape free = AddShape(slide, "Free");
        free.Format.Effects = s_glow;
        ShapeGroup group = slide.Shapes.Group([first, glowing]);
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(free, 1), ConnectorEndpoint.At(new Point2D(Length.Zero, Length.Zero)));
        Assert.AreEqual(new ConnectionEnd(free.Id, 1), connector.Start);

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeList shapes = read.Slides[0].Shapes.Shapes;
        ShapeGroup restored = shapes.OfType<ShapeGroup>().Single();
        Assert.AreEqual(group.Id, restored.Id);
        Assert.AreEqual(s_glow, EffectsOf(restored.Shapes.Single(static shape => shape.Name == "Glowing")));
        Assert.AreEqual(new ConnectionEnd(free.Id, 1), shapes.OfType<Connector>().Single().Start);
        Assert.AreEqual(s_glow, EffectsOf(read.Slides[0].Shapes.FindById(free.Id)!));
        Shape added = read.Slides[0].Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 914_400, 914_400));
        Assert.AreEqual(1, read.Slides[0].Shapes.Descendants().Count(shape => shape.Id == added.Id));
    }

    // The policy leaves out what can only be approximated, so the slide has no records for some of the shapes.
    [TestMethod]
    public void ShapeWithoutRecords_GoesWhereItWas()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, "Behind");
        _ = slide.Shapes.Shapes.AddChart(ChartVariant.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));
        _ = AddShape(slide, "Front");
        byte[] file = SaveFile(presentation, policy: ConversionLossPolicy.DropAndReport);
        using (Presentation records = LoadRecords(file))
        {
            Assert.IsFalse(records.Slides[0].Shapes.Shapes.Any(static shape => shape is ChartShape));
        }

        using Presentation read = Load(file, out _);

        CollectionAssert.AreEqual(
            slide.Shapes.Shapes.Select(static shape => (shape.Name, shape.Id, shape.GetType())).ToArray(),
            read.Slides[0].Shapes.Shapes.Select(static shape => (shape.Name, shape.Id, shape.GetType())).ToArray());
    }

    [TestMethod]
    public void TransitionAndComments_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
        Commenter ada = presentation.Commenters.Add("Ada", "A");
        Comment comment = slide.Comments.Add(ada, "question", new CommentOptions { Storage = CommentStorage.Modern });
        _ = comment.AddReply(presentation.Commenters.Add("Ben", "B"), "answer");
        Slide second = AddSlide(presentation);
        _ = second.Comments.Add(ada, "other", new CommentOptions { Storage = CommentStorage.Modern }).AddReply(ada, "same");

        using Presentation read = Load(SaveFile(presentation), out string[] codes);

        Assert.AreEqual(TransitionKind.Vortex, read.Slides[0].Transition!.Kind);
        Comment restored = read.Slides[0].Comments.Single();
        Assert.AreEqual("question", restored.Text);
        Assert.AreEqual(CommentStorage.Modern, restored.Storage);
        Assert.AreEqual("answer", restored.Replies.Single().Text);
        Assert.AreEqual("Ben", restored.Replies.Single().Author.Name);
        Assert.AreEqual("same", read.Slides[1].Comments.Single().Replies.Single().Text);
        Assert.AreSame(restored.Author, read.Slides[1].Comments.Single().Author);
        Assert.AreEqual("Ada Ben", string.Join(' ', read.Commenters.Select(static author => author.Name)));
        Assert.DoesNotContain("PS2212", codes);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        Assert.AreEqual(TransitionKind.Vortex, saved.Slides[0].Transition!.Kind);
        Assert.AreEqual("answer", saved.Slides[0].Comments.Single().Replies.Single().Text);
    }

    [TestMethod]
    public void SecondRoundTrip_IsTheSame()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        AddShape(slide, "Glowing").Format.Effects = s_glow;
        slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
        slide.AppData.Tags.Add("KEY", "value");
        slide.Shapes.Shapes[0].AppData.Tags.Add("SHAPE", "tag");
        using Presentation read = Load(SaveFile(presentation), out _);

        using Presentation again = Load(SaveFile(read), out _);

        Assert.AreEqual(s_glow, EffectsOf(again.Slides[0].Shapes.Shapes.Single()));
        Assert.AreEqual("tag", again.Slides[0].Shapes.Shapes.Single().AppData.Tags["SHAPE"]);
        Assert.AreEqual("value", again.Slides[0].AppData.Tags["KEY"]);
        Assert.AreEqual(TransitionKind.Vortex, again.Slides[0].Transition!.Kind);
    }

    // The package of the tag is gone after the load, so the media is in the presentation by then.
    [TestMethod]
    public void Media_ComesBackWithItsBytes()
    {
        byte[] bytes = OdfPackageRun.Mp4();
        using var presentation = Presentation.Create();
        VideoShape video = AddSlide(presentation).Shapes.Shapes.AddVideo(bytes, PictureDeck.Box(0, 0, 914_400, 914_400));
        video.Name = "Clip";

        using Presentation read = Load(SaveFile(presentation), out _);

        var restored = (VideoShape)read.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual("Clip", restored.Name);
        CollectionAssert.AreEqual(bytes, ReadMedia(restored));
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        CollectionAssert.AreEqual(bytes, ReadMedia((VideoShape)saved.Slides[0].Shapes.Shapes.Single()));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Sections_ComeBack_AndGoWithTheOption(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        Slide[] slides = [AddSlide(presentation), AddSlide(presentation), AddSlide(presentation)];
        Section first = presentation.Sections.Add("First", slides[0]);
        Section second = presentation.Sections.Add("Second & <last>", slides[1]);
        _ = presentation.Sections.Append("Empty");

        byte[] file = SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords);
        using Presentation read = Load(file, out string[] codes);

        CollectionAssert.AreEqual(
            presentation.Sections.Select(static section => (section.Name, section.Id, section.Slides.Count)).ToArray(),
            read.Sections.Select(static section => (section.Name, section.Id, section.Slides.Count)).ToArray());
        Assert.AreSame(read.Slides[1], read.Sections[1].FirstSlide);
        Assert.AreEqual(first.Id, read.Sections[0].Id);
        Assert.AreEqual(second.Id, read.Sections[1].Id);
        Assert.DoesNotContain("PS2211", codes);
        Assert.DoesNotContain("PS2212", codes);

        using Presentation later = Load(SaveFile(read, isOn: false), out codes);
        Assert.IsEmpty(later.Sections);
        Assert.DoesNotContain("PS2211", codes);
    }

    [TestMethod]
    public void SectionsOfAnotherSlideList_DoNotCount()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Sections.Add("First", AddSlide(presentation));
        byte[] file = SaveFile(presentation);
        int data = file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) + (DowngradedOoxmlTagWriter.TagName.Length * 2) + RecordHeader.Size;
        file[data] ^= 1;

        using Presentation read = Load(file, out string[] codes);

        Assert.IsEmpty(read.Sections);
        Assert.Contains("PS2211", codes);
    }

    // PowerPoint makes such placeholders of an OpenDocument file.
    [TestMethod]
    public void PlaceholdersThatAreTextBoxes_ComeBack_AndGoWithTheOption()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.First(static layout => layout.Shapes.Descendants().Any(static shape => shape.Placeholder?.Type == PlaceholderRole.Title)));
        PlaceholdersOf(slide)[0].IsTextBox = true;
        PlaceholdersOf(presentation.Masters[0])[1].IsTextBox = true;
        SlideLayout[] layouts = [.. presentation.Masters[0].Layouts];
        PlaceholdersOf(layouts[1])[1].IsTextBox = true;
        PlaceholdersOf(layouts[^1])[^1].IsTextBox = true;

        byte[] file = SaveFile(presentation);
        using Presentation read = Load(file, out string[] codes);

        CollectionAssert.AreEqual(KindsOf(slide), KindsOf(read.Slides[0]));
        CollectionAssert.AreEqual(KindsOf(presentation.Masters[0]), KindsOf(read.Masters[0]));
        CollectionAssert.AreEqual(layouts.SelectMany(KindsOf).ToArray(), read.Masters[0].Layouts.SelectMany(KindsOf).ToArray());
        Assert.DoesNotContain("PS2211", codes);
        using Presentation again = Load(SaveFile(read), out _);
        CollectionAssert.AreEqual(KindsOf(slide), KindsOf(again.Slides[0]));

        using Presentation later = Load(SaveFile(read, isOn: false), out _);
        Assert.DoesNotContain(ShapeKind.TextBox, KindsOf(later.Slides[0]));

        static VectorShape[] PlaceholdersOf(SlideBase page)
        {
            return [.. page.Shapes.Descendants().OfType<VectorShape>().Where(static shape => shape.Placeholder is not null)];
        }

        static ShapeKind[] KindsOf(SlideBase page)
        {
            return [.. PlaceholdersOf(page).Select(static shape => shape.Kind)];
        }
    }

    [TestMethod]
    public void SoundWithoutAnAction_HasNoneAfterTheRoundTrip()
    {
        using var presentation = Presentation.Create();
        AudioShape sound = AddSlide(presentation).Shapes.Shapes.AddAudio(new byte[] { 1, 2, 3 }, PictureDeck.Box(0, 0, 914_400, 914_400), "audio/mpeg");
        sound.ClickAction = null;

        using Presentation read = Load(SaveFile(presentation), out _);

        Assert.IsNull(((AudioShape)read.Slides[0].Shapes.Shapes[0]).ClickAction);
    }

    // What is read on the first use, and what has a part of its own: both have to outlive the package of the tag.
    [TestMethod]
    public void ModelsAndInk_ComeBack_AndAreWrittenToOtherFiles()
    {
        byte[] glb = AddModel3DTests.Glb("0,0,0", "1,1,0");
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = slide.Shapes.Shapes.AddModel3D(new MemoryStream(glb), PictureDeck.Box(0, 0, 914_400, 914_400));
        InkPoint[] points = [new(new Length(100_000), new Length(200_000), null, null), new(new Length(460_000), new Length(920_000), null, null)];
        var pen = new InkPen(null, ColorSpec.FromHex("FF0000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
        InkShape ink = slide.Shapes.Shapes.AddInk([new InkStroke(null, pen, points, null, null)]);

        using Presentation read = Load(SaveFile(presentation), out _);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());

        foreach (Presentation item in (Presentation[])[read, saved])
        {
            var model = (Model3DShape)item.Slides[0].Shapes.Shapes[0];
            using Stream content = item.Blobs.Get(model.Model).OpenRead();
            using var bytes = new MemoryStream();
            content.CopyTo(bytes);
            CollectionAssert.AreEqual(glb, bytes.ToArray());
            var restored = (InkShape)item.Slides[0].Shapes.Shapes[1];
            Assert.AreEqual(ink.Name, restored.Name);
            CollectionAssert.AreEqual(ink.Traces.Single().Points.ToArray(), restored.Traces.Single().Points.ToArray());
        }
    }

    // None of these is reported as a loss, because the slide looks the same.
    [TestMethod]
    public void SilentReductions_ComeBackToo()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Table table = slide.Shapes.Shapes.AddTable(2, 2, PictureDeck.Box(0, 0, 1_828_800, 914_400));
        table.DeclaredTransform = table.DeclaredTransform! with { Rotation = Angle.FromDegrees(30), FlipHorizontal = true };
        table.HasReadRotation = true;
        AddShape(slide, "Date").TextBody!.Paragraphs[0].AppendField(TextFieldKind.DateTimeFormat(1)).CachedText = "1/2/2003";

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeList shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual(table.DeclaredTransform, shapes[0].DeclaredTransform);
        Assert.IsTrue(shapes[0].HasReadRotation);
        TextField field = ((VectorShape)shapes[1]).TextBody!.Paragraphs[0].Items.OfType<TextField>().Single();
        Assert.AreEqual("1/2/2003", field.CachedText);
        Assert.AreEqual(FieldKind.DateTime, field.Type.Kind);
    }

    /// <summary>The records give the shapes of a group its fill, and a line without text the kind of a connector.</summary>
    [TestMethod]
    public void FillOfAGroup_Line_AndAdjustValues_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        VectorShape line = slide.Shapes.Shapes.AddGeometry(PresetShape.Line, PictureDeck.Box(0, 0, 914_400, 914_400));
        VectorShape hexagon = slide.Shapes.Shapes.AddGeometry(PresetShape.Hexagon, PictureDeck.Box(0, 0, 2_592_288, 576_064));
        hexagon.Geometry = ((PresetGeometry)hexagon.Geometry!).WithAdjustment("vf", 100_000);
        VectorShape filled = AddShape(slide, "Filled by its group");
        filled.Format.Fill = Fill.Group;
        filled.Format.Effects = s_glow;
        ShapeGroup group = slide.Shapes.Group([filled, AddShape(slide, "Other")]);
        group.Format.Fill = Fill.Solid(ColorSpec.FromHex("C00000"));

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeList shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual(PresetShape.Line, Assert.IsInstanceOfType<PresetGeometry>(Assert.IsInstanceOfType<VectorShape>(shapes[0]).Geometry).Preset);
        PresetGeometry preset = Assert.IsInstanceOfType<PresetGeometry>(((VectorShape)shapes[1]).Geometry);
        Assert.AreEqual(PresetShape.Hexagon, preset.Preset);
        Assert.AreEqual(100_000, preset.GetAdjustment("vf"));
        ShapeGroup again = Assert.IsInstanceOfType<ShapeGroup>(shapes[2]);
        Assert.AreEqual(group.Format.Fill, again.Format.Fill);
        VectorShape child = Assert.IsInstanceOfType<VectorShape>(again.Shapes[0]);
        Assert.AreEqual(Fill.Group, child.Format.Fill);
        Assert.AreEqual(s_glow, EffectsOf(child));
    }

    /// <summary>A placeholder without a counterpart in the layout keeps its type, and a frame its difference from that of the layout, however small.</summary>
    [TestMethod]
    public void PlaceholdersOfNoLayout_AndFramesNearTheLayout_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Title));
        Shape subtitle = slide.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Subtitle);
        _ = slide.Shapes.Shapes.Remove(subtitle);
        Shape title = slide.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderRole.CenteredTitle);
        ShapePlacement place = title.GetEffectiveFrame().Value;
        title.Transform = new DeclaredTransform(new Point2D(new Length(place.X.Emu + 800), place.Y), place.Extent, null, null, null);
        VectorShape orphan = AddShape(slide, "Orphan");
        orphan.Placeholder = new Placeholder(PlaceholderRole.Object, 4_294_967_295);

        using Presentation read = Load(SaveFile(presentation), out _);

        Assert.AreEqual(title.DeclaredTransform!.Offset, ShapeOf(read.Slides[0], title.Name).DeclaredTransform!.Offset);
        Assert.AreEqual(orphan.Placeholder, ShapeOf(read.Slides[0], "Orphan").Placeholder);
    }

    // The shapes of the group that stands for a summary zoom are not on the slide, so their identifiers must not get in the way of those that are.
    [TestMethod]
    public void SummaryZoom_ReplacesTheGroupThatStoodForIt()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Section section = presentation.Sections.Add("First", slide);
        _ = AddShape(slide, "Before");
        Shape zoom = slide.Shapes.Shapes.AddSummaryZoom([section], PictureDeck.Box(0, 0, 1_828_800, 914_400));

        using Presentation read = Load(SaveFile(presentation), out _);

        CollectionAssert.AreEqual(
            slide.Shapes.Shapes.Select(static shape => (shape.Id, shape.Name, shape.GetType())).ToArray(),
            read.Slides[0].Shapes.Shapes.Select(static shape => (shape.Id, shape.Name, shape.GetType())).ToArray());
        Assert.AreEqual(zoom.Id, read.Slides[0].Shapes.Shapes[1].Id);
    }

    [TestMethod]
    public void Place_IsReadFromTheIdOfTheRelationship()
    {
        var place = new DowngradedShapePlace(12, 3, 4);

        Assert.AreEqual(place, DowngradedShapePlace.TryParse(place.ToString()));
        foreach (string id in (string[])["rId1", "shape1_2", "shape1_2_x", "shape-1_0_0", "shape1_2_3_4", string.Empty])
        {
            Assert.IsNull(DowngradedShapePlace.TryParse(id), id);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Controls_ComeBack_InsteadOfTheirPictures(bool hasPicture)
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, "Shape");
        ActiveXControl first = slide.Controls.AddWindowsMediaPlayer(PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000), new Uri("https://example.com/a.wmv"));
        _ = slide.Controls.AddWindowsMediaPlayer(PictureDeck.Box(2_540_000, 1_270_000, 2_540_000, 1_270_000), new Uri("https://example.com/b.wmv"));
        if (!hasPicture)
        {
            first.Fallback = null;
        }

        byte[] file = SaveFile(presentation);
        using Presentation read = Load(file, out _);
        using Presentation again = Load(SaveFile(read), out _);
        using Presentation plain = Load(SaveFile(presentation, isOn: false), out _);

        foreach (Presentation result in (Presentation[])[read, again])
        {
            Slide loaded = result.Slides[0];
            Assert.AreEqual("Shape", loaded.Shapes.Shapes.Single().Name);
            Assert.HasCount(2, loaded.Controls);
            Assert.AreEqual(first.ClassId, loaded.Controls[0].ClassId);
            Assert.AreEqual("https://example.com/a.wmv", loaded.Controls[0].Properties.Single(static property => property.Name == "URL").Value);
            Assert.AreEqual("https://example.com/b.wmv", loaded.Controls[1].Properties.Single(static property => property.Name == "URL").Value);
            Assert.AreEqual(hasPicture, loaded.Controls[0].Fallback is not null);
            if (hasPicture)
            {
                Assert.AreEqual(first.Frame, loaded.Controls[0].Frame);
            }
        }

        Assert.HasCount(0, plain.Slides[0].Controls);
        Assert.HasCount(hasPicture ? 3 : 2, plain.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void PlaceOfAControl_IsReadFromTheIdOfTheRelationship()
    {
        var place = new DowngradedControlPlace(1027, 2);

        Assert.AreEqual("control1027_2", place.ToString());
        Assert.AreEqual(place, DowngradedControlPlace.TryParse("control1027_2"));
        foreach (string id in (string[])["rId1", "control1027", "control_2", "control1027_-2", "control1027_2_3"])
        {
            Assert.IsNull(DowngradedControlPlace.TryParse(id), id);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Notes_ComeBack_WithTheirEquationsAndShapes(bool writesRoundTripRecords)
    {
        using Presentation presentation = CreateNotes();
        NotesPage notes = presentation.Slides[1].Notes!;

        using Presentation read = Load(SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords), out string[] codes);

        Assert.IsNull(read.Slides[0].Notes);
        NotesPage restored = read.Slides[1].Notes!;
        Assert.AreEqual(@"\frac{a}{b}", EquationOf(restored));
        Assert.AreEqual(s_glow, EffectsOf(ShapeOf(restored, "Glowing")));
        Assert.AreEqual(Describe(notes), Describe(restored));
        Assert.AreSame(restored.NotesText, restored.Shapes.Descendants().OfType<VectorShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Body).TextBody);

        // Another record than the tag reports that the text beside it has no equation. The tag adds no report.
        using Presentation without = Load(SaveFile(presentation, isOn: false, writesRoundTripRecords: writesRoundTripRecords), out string[] expected);
        Assert.IsNull(EquationOf(without.Slides[1].Notes!));
        CollectionAssert.AreEqual(expected, codes);

        using Presentation again = Load(SaveFile(read, writesRoundTripRecords: writesRoundTripRecords), out _);
        Assert.AreEqual(@"\frac{a}{b}", EquationOf(again.Slides[1].Notes!));
        Assert.AreEqual(Describe(notes), Describe(again.Slides[1].Notes!));

        // The number of the page is a placeholder in the round-trip records only.
        static string Describe(NotesPage page)
        {
            return string.Join('\n', page.Shapes.Descendants().Where(static shape => !shape.Name.StartsWith("Slide Number", StringComparison.Ordinal)).Select(static shape => $"{shape.Id} {shape.Name} {shape.Placeholder?.Type} {shape.DeclaredTransform}"));
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FlagsOfPages_ComeBackWithTheTag_AndAreReported(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        NotesPage notes = slide.EnsureNotes();
        SlideLayout layout = slide.Layout!;
        slide.ShowMasterPlaceholderAnimations = false;
        notes.ShowMasterPlaceholderAnimations = false;
        layout.ShowMasterPlaceholderAnimations = false;
        var background = new BackgroundProperties(Fill.Solid(ColorSpec.FromHex("FFC000")), null, shadeToTitle: true);
        foreach (SlideBase page in new SlideBase[] { slide, notes, layout, presentation.Masters[0] })
        {
            page.Background.Properties = background;
        }

        Slide plain = AddSlide(presentation);
        plain.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromHex("FFC000")));

        using Presentation read = Load(SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords), out string[] codes);

        Assert.IsFalse(read.Slides[0].ShowMasterPlaceholderAnimations);
        Assert.IsFalse(read.Slides[0].Notes!.ShowMasterPlaceholderAnimations);
        Assert.IsTrue(read.Slides[0].Background.Properties!.ShadeToTitle);
        Assert.IsTrue(read.Slides[0].Notes!.Background.Properties!.ShadeToTitle);
        Assert.IsTrue(read.Slides[1].ShowMasterPlaceholderAnimations);
        Assert.IsFalse(read.Slides[1].Background.Properties!.ShadeToTitle);
        Assert.DoesNotContain("PS2212", codes);
        if (writesRoundTripRecords)
        {
            Assert.IsFalse(read.Slides[0].Layout!.ShowMasterPlaceholderAnimations);
            Assert.IsTrue(read.Slides[0].Layout!.Background.Properties!.ShadeToTitle);
        }

        PptConversionPlan plan = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = writesRoundTripRecords }, DocumentFormat.Ppt);
        int layouts = writesRoundTripRecords ? 0 : 1;
        Assert.AreEqual(2 + layouts, plan.ElementLosses.Count(static loss => loss is { Code: "PS0102", Feature: "page.masterPlaceholderAnimations" }));
        Assert.AreEqual(3 + layouts, plan.ElementLosses.Count(static loss => loss is { Code: "PS0102", Feature: "background.shadeToTitle" }));
    }

    [TestMethod]
    public void NotesAndTheirSlide_HaveEachTheirOwnHash()
    {
        using Presentation presentation = CreateNotes();
        AddShape(presentation.Slides[1], "OfSlide").Format.Effects = s_glow;
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);

        using Presentation changedNotes = Load(Replace(file, "Glowing", "Changed"), out string[] codes);
        Assert.IsNull(EquationOf(changedNotes.Slides[1].Notes!));
        Assert.IsNull(EffectsOf(ShapeOf(changedNotes.Slides[1].Notes!, "Changed"))?.Glow);
        Assert.StartsWith("See ", changedNotes.Slides[1].Notes!.Text);
        Assert.AreEqual(s_glow, EffectsOf(ShapeOf(changedNotes.Slides[1], "OfSlide")));
        Assert.HasCount(1, codes.Where(static code => code == "PS2211"));

        using Presentation changedSlide = Load(Replace(file, "OfSlide", "Changed"), out codes);
        Assert.AreEqual(@"\frac{a}{b}", EquationOf(changedSlide.Slides[1].Notes!));
        Assert.IsNull(EffectsOf(ShapeOf(changedSlide.Slides[1], "Changed"))?.Glow);
        Assert.HasCount(1, codes.Where(static code => code == "PS2211"));
    }

    // Only the notes have a tag here, and its package can hold anything: the hash is that of the records beside it.
    [TestMethod]
    public void DamagedTagOfNotes_LeavesTheRecords_AndEndsInItsDiagnostics()
    {
        using Presentation presentation = CreateNotes();
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);
        int data = file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) + (DowngradedOoxmlTagWriter.TagName.Length * 2) + RecordHeader.Size;
        using Presentation whole = Load(file, out string[] before);

        byte[] otherHash = [.. file];
        otherHash[data] ^= 1;
        using Presentation first = Load(otherHash, out string[] codes);
        Assert.IsNull(EquationOf(first.Slides[1].Notes!));
        CollectionAssert.AreEqual((string[])["PS2211"], codes.Except(before).ToArray());

        byte[] noPackage = [.. file];
        noPackage.AsSpan(data + 32, 300).Fill(0xFF);
        using Presentation second = Load(noPackage, out codes);
        Assert.IsNull(EquationOf(second.Slides[1].Notes!));
        Assert.StartsWith("See ", second.Slides[1].Notes!.Text);
        CollectionAssert.AreEqual((string[])["PS2212"], codes.Except(before).ToArray());

        for (int at = data + 32; at < data + 1_000; at += 29)
        {
            byte[] damaged = [.. file];
            damaged[at] ^= 0x55;
            using Presentation read = Load(damaged, out codes);
            Assert.IsEmpty(codes.Except(before).Except(["PS2211", "PS2212"]), $"Byte {at - data}");
            Assert.IsNotNull(read.Slides[1].Notes);
        }
    }

    [TestMethod]
    public void TagOfNotes_GoesWithTheOptions()
    {
        using Presentation presentation = CreateNotes();
        byte[] file = SaveFile(presentation);
        byte[] name = Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName);
        Assert.IsGreaterThan(0, file.AsSpan().IndexOf(name));

        using Presentation records = LoadRecords(file);
        Assert.IsNull(EquationOf(records.Slides[1].Notes!));

        using Presentation read = Load(file, out _);
        byte[] later = SaveFile(read, isOn: false);
        Assert.IsLessThan(0, later.AsSpan().IndexOf(name));
        using Presentation again = Load(later, out _);
        Assert.IsNull(EquationOf(again.Slides[1].Notes!));
    }

    // The second slide has notes with an equation behind the text and a shape with a glow. The slides lose nothing.
    private static Presentation CreateNotes()
    {
        var presentation = Presentation.Create();
        _ = AddShape(AddSlide(presentation), "Plain");
        NotesPage notes = AddSlide(presentation).EnsureNotes();
        notes.Text = "See ";
        notes.NotesText!.Paragraphs[0].InsertItem(1, EquationItem.FromLatex(@"\frac{a}{b}"));
        AddShape(notes, "Glowing").Format.Effects = s_glow;
        return presentation;
    }

    private static string? EquationOf(NotesPage notes)
    {
        return notes.NotesText!.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<EquationItem>().SingleOrDefault()?.ToLatex();
    }

    private static Shape ShapeOf(SlideBase page, string name)
    {
        return page.Shapes.Descendants().Single(shape => shape.Name == name);
    }

    private static Slide AddSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutKind.Blank));
    }

    private static byte[] ReadMedia(VideoShape frame)
    {
        using Stream content = frame.Source.EmbeddedAsset!.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    private static VectorShape AddShape(SlideBase page, string name)
    {
        VectorShape shape = page.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000));
        shape.Name = name;
        return shape;
    }

    private static byte[] SaveFile(
        Presentation presentation, bool isOn = true, bool writesRoundTripRecords = true, ConversionLossPolicy policy = ConversionLossPolicy.ApproximateAndReport)
    {
        using var output = new MemoryStream();
        var options = new PptSaveOptions { PreserveDowngradedOoxml = isOn, WriteRoundTripRecords = writesRoundTripRecords, LossPolicy = policy };
        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = options });
        return output.ToArray();
    }

    private static Presentation Load(byte[] file, out string[] codes)
    {
        var sink = new CollectingDiagnosticsSink();
        var read = Presentation.Load(file, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        return read;
    }

    private static Presentation LoadRecords(byte[] file)
    {
        return Presentation.Load(file, new LoadOptions { Ppt = new PptLoadOptions { UseRoundTripRecords = false } });
    }

    private static EffectList? EffectsOf(Shape shape)
    {
        return shape switch
        {
            VectorShape automatic => automatic.Format.Effects as EffectList,
            PictureShape picture => picture.Format.Effects as EffectList,
            _ => null,
        };
    }

    // The name is in the records of the slide in UTF-16; the package is compressed.
    private static byte[] Replace(byte[] file, string text, string other)
    {
        byte[] changed = [.. file];
        int at = changed.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text));
        Assert.IsGreaterThan(0, at);
        Encoding.Unicode.GetBytes(other).CopyTo(changed.AsSpan(at));
        return changed;
    }
}
