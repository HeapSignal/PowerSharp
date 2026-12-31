// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Slides that are read at the first access to their content (T21.21.02, FR-PPTX-035, D-179): what reads them, what a save writes for those that nobody read, and what happens with errors and threads.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-035")]
public sealed class DeferredSlideLoaderTests
{
    private const string Password = "Test-Password-1";
    private static readonly Rect2D s_box = new(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(100));
    private static readonly TestClock s_clock = new();
    private static readonly bool[] s_onlySlide2IsRead = [true, false, true, true, true, true];
    private static readonly string[] s_changedSlide1 = ["Changed", "Text 2", "Text 3", "Text 4", "Text 5", "Text 6"];
    private static readonly string[] s_changedSlide2 = ["Text 1", "Changed", "Text 3", "Text 4", "Text 5", "Text 6"];
    private static readonly Lazy<byte[]> s_deck = new(CreateDeck);

    // ---- what does not need the content -----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_ReadsNoSlide_AndTheListOfSlidesNeedsNone()
    {
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        using Presentation deck = Load(s_deck.Value);

        CollectionAssert.AreEqual(Facts(eager), Facts(deck));
        Assert.AreEqual(0, Loader(deck).ReadCount);
        Assert.AreEqual(6, Loader(deck).Count);
        Assert.IsNull(eager.SourcePackage!.Content.DeferredSlides, "Without the option nothing waits.");

        static string[] Facts(Presentation deck)
        {
            return
            [
                .. deck.Slides.Select(static slide => string.Join(' ', slide.Id, slide.Number, slide.Hidden, slide.Layout!.Name, slide.IsAttached)),
                .. deck.Sections.Select(static section => section.Name + " " + string.Join(',', section.Slides.Select(static slide => slide.Id))),
                .. deck.CustomShows.Select(static show => show.Name + " " + string.Join(',', show.Slides.Select(static slide => slide.Id))),
                deck.Masters.Count + " " + deck.Masters[0].Layouts.Count + " " + (deck.NotesMaster is not null),
            ];
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AnAccess_ReadsThatSlideOnce()
    {
        using Presentation deck = Load(s_deck.Value);

        Assert.AreEqual("Text 2", TextOf(deck.Slides[1]));
        Assert.AreEqual("Text 2", TextOf(deck.Slides[1]));

        Assert.AreEqual(1, Loader(deck).ReadCount);
        CollectionAssert.AreEqual(s_onlySlide2IsRead, deck.Slides.Select(static slide => slide.IsDeferred).ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Comments_Notes_AndTheTheme_AreReadOnlyWhenTheSlideHasThem()
    {
        using Presentation deck = Load(s_deck.Value);

        Assert.IsNull(deck.Slides[1].Notes);
        Assert.IsEmpty(deck.Slides[1].Comments);
        Assert.IsNull(deck.Slides[1].ThemeOverride);
        Assert.AreEqual(0, Loader(deck).ReadCount);

        Assert.AreEqual("Notes 1", deck.Slides[0].Notes!.Text);
        Assert.AreEqual(1, Loader(deck).ReadCount);
        Assert.HasCount(1, deck.Slides[2].Comments);
        Assert.AreEqual(2, Loader(deck).ReadCount);
    }

    // Every reader of the whole deck finds what it finds in a deck that was read at once.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheWholeDeck_IsTheDeckOfALoadWithoutTheOption()
    {
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        using Presentation deck = Load(s_deck.Value);

        Assert.HasCount(eager.Images.Count, deck.Images);
        Assert.AreEqual(eager.PreservedContent.Parts.Count, deck.PreservedContent.Parts.Count);
        Assert.HasCount(eager.Commenters.Count, deck.Commenters);
        Assert.AreEqual(View(eager), View(deck));
        Assert.AreEqual(6, Loader(deck).ReadCount);
        Assert.AreEqual(eager.LoadReport.Repairs.Count, deck.LoadReport.Repairs.Count);
        CollectionAssert.AreEqual(Entries(Save(eager)), Entries(Save(deck)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("images")]
    [DataRow("external resources")]
    [DataRow("media")]
    public void AListOfTheWholeDeck_ReadsEverySlide(string list)
    {
        using Presentation deck = Load(s_deck.Value);

        _ = list switch
        {
            "images" => deck.Images.Count(image => image.Usages.Count > 0),
            "external resources" => deck.GetExternalResources().Count,
            _ => deck.Media.Count,
        };

        Assert.AreEqual(0, Loader(deck).Count);
    }

    // ---- save ---------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_WithoutAnAccess_CopiesEveryPart_AndReadsNoSlide()
    {
        using Presentation deck = Load(s_deck.Value);

        byte[] saved = Save(deck);

        AssertSameParts(s_deck.Value, saved);
        Assert.AreEqual(0, Loader(deck).ReadCount);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_AfterAnEdit_WritesThatSlide_AndCopiesTheOthers()
    {
        using Presentation deck = Load(s_deck.Value);
        SetText(deck.Slides[1], "Changed");

        byte[] saved = Save(deck, StatisticsPolicy.Preserve);

        Assert.AreEqual(1, Loader(deck).ReadCount);
        AssertSameParts(s_deck.Value, saved, "ppt/slides/slide2.xml", "docProps/core.xml");
        using Presentation again = Load(saved, isDeferred: false);
        CollectionAssert.AreEqual(s_changedSlide2, again.Slides.Select(TextOf).ToArray());
        Assert.AreEqual("Notes 1", again.Slides[0].Notes!.Text);
        Assert.HasCount(1, again.Slides[2].Comments);
    }

    // The statistics of a changed deck count the words of every slide, so the save reads them; the parts are still copied.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_WithStatistics_ReadsEverySlide_AndCopiesTheOthers()
    {
        using Presentation deck = Load(s_deck.Value);
        SetText(deck.Slides[1], "Changed");

        byte[] saved = Save(deck);

        Assert.AreEqual(6, Loader(deck).ReadCount);
        AssertSameParts(s_deck.Value, saved, "ppt/slides/slide2.xml", "docProps/core.xml", "docProps/app.xml");
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        SetText(eager.Slides[1], "Changed");
        CollectionAssert.AreEqual(Entries(Save(eager)), Entries(saved));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_TwoTimes_AndAfterALaterRead_GivesTheSame()
    {
        using Presentation deck = Load(s_deck.Value);

        byte[] first = Save(deck);
        _ = View(deck);
        byte[] second = Save(deck);

        AssertSameParts(first, second);
    }

    // Slide 5 has a link to slide 2.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void RemovingTheTargetOfALink_ReadsTheSlideOfTheLink()
    {
        AssertSameAsEager(
            static deck => deck.Slides.RemoveAt(1),
            static deck => Assert.IsFalse(deck.Slides[3].IsDeferred, "The slide with the link."));
    }

    // The link of slide 1 names the show by its number, and slide 2 refers to the part. Neither can be read after the removal as it was before.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-PPTX-035")]
    public void RemovingACustomShowOrCustomXml_ReadsTheSlidesThatReferToIt(bool clears)
    {
        using var built = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            _ = built.Slides.Add(built.Layouts[0]).Shapes.Shapes.AddTextBox(s_box, "Text");
        }

        CustomShow show = built.CustomShows.Add("Short", [built.Slides[2]]);
        built.Slides[0].Shapes.Shapes[^1].ClickAction = Hyperlink.ToCustomShow(show, returnAfter: true);
        built.Slides[1].AppData.AddPart(built.CustomXmlParts.Add("<data xmlns=\"urn:example\"/>"));
        byte[] package = Save(built, StatisticsPolicy.Preserve);

        AssertSameAsEager(
            deck =>
            {
                if (clears)
                {
                    deck.CustomShows.Clear();
                    deck.CustomXmlParts.Clear();
                }
                else
                {
                    _ = deck.CustomShows.Remove(deck.CustomShows[0]);
                    _ = deck.CustomXmlParts.Remove(deck.CustomXmlParts[0]);
                }

                Assert.AreEqual(Hyperlink.None, deck.Slides[0].Shapes.Shapes[^1].ClickAction);
                Assert.IsEmpty(deck.Slides[1].AppData.Parts);
            },
            static _ => { },
            package);
    }

    // Slide 6 shows its number, slide 4 and the others do not.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ANewNumber_ReadsTheSlidesThatShowTheirNumber()
    {
        AssertSameAsEager(
            static deck => deck.Slides.Move(deck.Slides[0], 5),
            static deck =>
            {
                Assert.IsFalse(deck.Slides[4].IsDeferred, "The slide with the field.");
                Assert.IsTrue(deck.Slides[2].IsDeferred, "A slide without a field.");
            });
    }

    // The bytes of a part in UTF-16 do not tell without a parse whether it has a field.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(true)]
    [DataRow(false)]
    public void ANewNumber_ReadsASlideInUtf16(bool isBigEndian)
    {
        const string Name = "ppt/slides/slide6.xml";
        using var stream = new MemoryStream();
        stream.Write(s_deck.Value);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            string xml = Encoding.UTF8.GetString(Read(s_deck.Value)[Name]).TrimStart('\uFEFF').Replace("UTF-8", "UTF-16", StringComparison.OrdinalIgnoreCase);
            var encoding = new UnicodeEncoding(isBigEndian, byteOrderMark: true);
            zip.GetEntry(Name)!.Delete();
            using Stream entry = zip.CreateEntry(Name).Open();
            entry.Write([.. encoding.GetPreamble(), .. encoding.GetBytes(xml)]);
        }

        using Presentation deck = Load(stream.ToArray());
        deck.Slides.Move(deck.Slides[0], 5);
        byte[] saved = Save(deck, StatisticsPolicy.Preserve);

        Assert.IsFalse(deck.Slides[4].IsDeferred);
        Assert.IsTrue(deck.Slides[2].IsDeferred);
        Assert.Contains("<a:t>5</a:t>", Encoding.UTF8.GetString(Entry(saved, "/" + Name)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ANewLayout_IsWritten()
    {
        AssertSameAsEager(static deck => deck.Slides[3].Layout = deck.Masters[0].Layouts[0], static _ => { });
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void EditsOfTheStructure_GiveTheFileOfALoadWithoutTheOption()
    {
        AssertSameAsEager(static deck => deck.Slides[2].Hidden = true, static _ => { });
        AssertSameAsEager(static deck => deck.Slides[0].Notes = null, static _ => { });
        AssertSameAsEager(static deck => _ = deck.Slides.InsertCopy(1, deck.Slides[0]), static _ => { });
        AssertSameAsEager(static deck => _ = deck.Slides.Add(deck.Masters[0].Layouts[0]), static _ => { });
        AssertSameAsEager(static deck => deck.Commenters.Add("New", "N"), static _ => { });
        AssertSameAsEager(static deck => _ = deck.Slides[1].Comments.Add(deck.Commenters.Add("New", "N"), "Another"), static _ => { });
        AssertSameAsEager(static deck => deck.Slides[2].Comments[0].Remove(), static _ => { });
        AssertSameAsEager(static deck => deck.Masters[0].Layouts[0].Name = "Renamed", static _ => { });
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("strict")]
    [DataRow("strict twice")]
    [DataRow("template")]
    [DataRow("subset")]
    [DataRow("comments")]
    [DataRow("normalized names")]
    [DataRow("new parts")]
    public void OtherSaveOptions_GiveTheFileOfALoadWithoutTheOption(string kind)
    {
        byte[] source = s_deck.Value;
        if (kind == "strict twice")
        {
            using Presentation first = Load(source, isDeferred: false);
            source = Save(first, Options(first));
        }

        using Presentation eager = Load(source, isDeferred: false);
        using Presentation deck = Load(source);
        if (kind == "comments")
        {
            eager.CommentStorage = CommentStorage.Modern;
            deck.CommentStorage = CommentStorage.Modern;
        }

        CollectionAssert.AreEqual(Entries(Save(eager, Options(eager), Format())), Entries(Save(deck, Options(deck), Format())));

        DocumentFormat Format()
        {
            return kind == "template" ? DocumentFormat.Potx : DocumentFormat.Pptx;
        }

        SaveOptions Options(Presentation of)
        {
            return kind switch
            {
                "strict" or "strict twice" => new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } },
                "normalized names" => new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } },
                "new parts" => new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } },
                "subset" => new SaveOptions { Slides = [of.Slides[0], of.Slides[4]] },
                _ => new SaveOptions(),
            };
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("odp")]
    [DataRow("ppt")]
    public void AnotherFormat_ReadsEverySlide(string name)
    {
        DocumentFormat format = name == "odp" ? DocumentFormat.Odp : DocumentFormat.Ppt;
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        using Presentation deck = Load(s_deck.Value);

        byte[] expected = Save(eager, new SaveOptions(), format);
        byte[] saved = Save(deck, new SaveOptions(), format);

        Assert.AreEqual(0, Loader(deck).Count);
        Assert.IsTrue(expected.AsSpan().SequenceEqual(saved));
    }

    // A chart part that two slides share: an edit through one slide must not reach the other, which was not read when the save began.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ASharedChart_IsNotChangedForTheOtherSlide()
    {
        byte[] source;
        using (Presentation original = CreateSlides(2))
        {
            _ = original.Slides[0].Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, s_box);
            source = Save(original);
        }

        source = ShareChart(source);
        using Presentation eager = Load(source, isDeferred: false);
        using Presentation deck = Load(source);
        Edit(eager);
        Edit(deck);

        CollectionAssert.AreEqual(Entries(Save(eager)), Entries(Save(deck)));

        static void Edit(Presentation deck)
        {
            deck.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single().Chart.RoundedCorners = true;
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Slides_AreImportedFromADeckThatIsNotRead()
    {
        using Presentation source = Load(s_deck.Value);
        using Presentation target = CreateSlides(1);

        Slide copy = target.Slides.AddCopy(source.Slides[2]);

        Assert.AreEqual("Text 3", TextOf(copy));
        Assert.AreEqual(1, Loader(source).ReadCount);
    }

    // ---- versions and history -----------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ARead_IsNoChange()
    {
        using var deck = Presentation.Load(s_deck.Value, Options(isDeferred: true) with { EnableHistory = true });
        long version = deck.Version;

        _ = View(deck);

        Assert.AreEqual(version, deck.Version);
        Assert.IsFalse(deck.History!.CanUndo);
        Assert.IsEmpty(deck.SourcePackage!.Content.Tracker!.DirtyParts);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Undo_AfterEditsAndReads_GivesTheOriginal()
    {
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        using var deck = Presentation.Load(s_deck.Value, Options(isDeferred: true) with { EnableHistory = true });

        SetText(deck.Slides[1], "Changed");
        deck.Slides.RemoveAt(3);
        deck.Slides[0].Name = "First";
        while (deck.History!.CanUndo)
        {
            _ = deck.History.Undo();
        }

        Assert.AreEqual(View(eager), View(deck));
    }

    // ---- lifetime ---------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(BlobStoreOptions.DefaultMaxInMemoryBytes)]
    [DataRow(1024L * 1024)]
    public void TheStream_CanBeClosedAfterTheLoad(long memory)
    {
        using var directory = new TestTempDirectory();
        byte[] package = [.. s_deck.Value];
        var stream = new MemoryStream(package);
        using var deck = Presentation.Load(
            stream,
            Options(isDeferred: true) with { Blobs = new BlobStoreOptions { MaxInMemoryBytes = memory == BlobStoreOptions.DefaultMaxInMemoryBytes ? memory : package.Length * 2L, TemporaryDirectory = directory.Path } });
        stream.Dispose();
        Array.Clear(package);

        Assert.AreEqual("Text 4", TextOf(deck.Slides[3]));
        AssertSameParts(s_deck.Value, Save(deck));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AFile_IsReadLater_AndCanBeSavedOverItself()
    {
        using var directory = new TestTempDirectory();
        string path = Path.Combine(directory.Path, "deck.pptx");
        File.WriteAllBytes(path, s_deck.Value);
        using (var deck = Presentation.Load(path, Options(isDeferred: true)))
        {
            SetText(deck.Slides[0], "Changed");
            deck.Save(path);
            Assert.AreEqual("Text 4", TextOf(deck.Slides[3]), "The source is still there after the save.");
        }

        using Presentation again = Load(File.ReadAllBytes(path), isDeferred: false);
        CollectionAssert.AreEqual(s_changedSlide1, again.Slides.Select(TextOf).ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AnEncryptedDeck_IsReadLater()
    {
        byte[] encrypted;
        using (Presentation original = Load(s_deck.Value, isDeferred: false))
        {
            original.Security.SetPassword(SecretValue.FromChars(Password), new EncryptionSettings { SpinCount = 10_000 });
            encrypted = Save(original);
        }

        using var stream = new MemoryStream(encrypted);
        using var deck = Presentation.Load(stream, Options(isDeferred: true) with { Password = SecretValue.FromChars(Password) });
        stream.Dispose();

        Assert.AreEqual(0, Loader(deck).ReadCount);
        Assert.AreEqual("Text 3", TextOf(deck.Slides[2]));
        deck.Security.RemovePassword();
        using Presentation again = Load(Save(deck), isDeferred: false);
        Assert.AreEqual("Text 6", TextOf(again.Slides[5]));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AfterDispose_ASlideThatWasNotRead_IsNotRead()
    {
        Presentation deck = Load(s_deck.Value);
        Slide slide = deck.Slides[0];
        deck.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => slide.Shapes);
        Assert.ThrowsExactly<ObjectDisposedException>(() => slide.Shapes);
    }

    // ---- errors -----------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ADamagedSlide_ThrowsAtEveryAccess_WithTheStrictPolicy()
    {
        byte[] package = new RepairDeck().With(RepairDeck.Slide2, RepairDeck.Broken("sld")).Build().Build();
        using var deck = Presentation.Load(package, Options(isDeferred: true) with { Repair = RepairPolicy.Strict });

        CorruptDocumentException first = Assert.ThrowsExactly<CorruptDocumentException>(() => deck.Slides[1].Shapes);
        CorruptDocumentException second = Assert.ThrowsExactly<CorruptDocumentException>(() => deck.Slides[1].Name);

        Assert.AreSame(first, second);
        Assert.AreEqual(1, Loader(deck).ReadCount);
        Assert.IsEmpty(deck.Slides[0].Shapes.Shapes, "Another slide is read as ever.");
        deck.Slides[0].Name = "Changed";
        CollectionAssert.AreEqual(Entry(package, RepairDeck.Slide2), Entry(Save(deck), RepairDeck.Slide2), "The save copies the part and does not fail.");
        deck.Slides.RemoveAt(1);
        Assert.IsNull(TryEntry(Save(deck), RepairDeck.Slide2));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ADamagedSlide_HasNoContent_WithTheRepairingPolicy()
    {
        byte[] package = new RepairDeck().With(RepairDeck.Slide2, RepairDeck.Broken("sld")).Build().Build();
        var sink = new RecordingDiagnosticsSink();
        using var deck = Presentation.Load(package, Options(isDeferred: true) with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.IsEmpty(sink.Diagnostics);
        Assert.IsEmpty(deck.LoadReport.Repairs);

        Assert.IsEmpty(deck.Slides[1].Shapes.Shapes);
        Assert.IsNotNull(deck.Slides[1].Layout);

        LoadRepair repair = deck.LoadReport.Repairs.Single();
        Assert.AreEqual(RepairDeck.Slide2, repair.PartName);
        CollectionAssert.Contains(sink.Codes.ToArray(), repair.Code.Value);
        Assert.AreEqual(1, deck.LoadDiagnostics.Entries.Single(entry => entry.Code == repair.Code).Count);
        AssertSameParts(package, Save(deck));

        deck.Slides[1].Name = "New";
        using Presentation again = Load(Save(deck), isDeferred: false);
        Assert.HasCount(2, again.Slides);
        Assert.AreEqual("New", again.Slides[1].Name);
    }

    // Half of a slide must not stay.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AReadThatTheLimitsStop_ThrowsAtEveryAccess()
    {
        byte[] package;
        using (Presentation original = CreateSlides(2))
        {
            for (int i = 0; i < 40; i++)
            {
                _ = original.Slides[1].Shapes.Shapes.AddTextBox(s_box, "Shape");
            }

            package = Save(original);
        }

        ResourceLimits limits = ResourceLimits.Server with { MaxShapesPerSlide = 20 };
        using var deck = Presentation.Load(package, Options(isDeferred: true) with { Limits = limits });

        Exception first = Assert.Throws<PowerSharpException>(() => deck.Slides[1].Shapes);
        Exception second = Assert.Throws<PowerSharpException>(() => deck.Slides[1].Shapes);

        Assert.AreSame(first, second);
        Assert.AreEqual(1, deck.Slides[0].Shapes.Shapes.Count);
        AssertSameParts(package, Save(deck));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(FixtureIds))]
    public void ARepairFixture_IsRepairedAsByTheLoad(string id)
    {
        byte[] package = RepairFixturePackages.Build(id);
        (string expected, int slides) = Outcome(isDeferred: false);
        (string actual, int deferred) = Outcome(isDeferred: true);

        if (slides == deferred)
        {
            Assert.AreEqual(expected, actual);
        }

        (string, int) Outcome(bool isDeferred)
        {
            try
            {
                using Presentation deck = Load(package, isDeferred);
                string view = View(deck);
                return (view + string.Join('\n', deck.LoadReport.Repairs.Select(static repair => repair.Code.Value + " " + repair.PartName + " " + repair.Occurrences).Order(StringComparer.Ordinal)), deck.Slides.Count);
            }
            catch (PowerSharpException exception)
            {
                return (exception.GetType() + exception.Message, 0);
            }
        }
    }

    public static IEnumerable<object[]> FixtureIds => RepairFixtureCatalog.Fixtures.Select(static fixture => new object[] { fixture.Id });

    // Two slides with one notes slide: the first slide gets it, which only the load can decide.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void SlidesThatShareTheirNotes_AreReadByTheLoad()
    {
        OpcBuilder builder = new RepairDeck().Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide2).AddRelationship(RepairDeck.R + "/notesSlide", "../notesSlides/notesSlide1.xml", id: "rId9");

        using Presentation deck = Load(builder.Build());

        Assert.IsTrue(deck.Slides.All(static slide => !slide.IsDeferred));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ClearContent_LeavesNothingOfTheContent()
    {
        // The state that is not content: the base classes, the place of the slide and what the load knew.
        string[] kept = ["_layout", "_hidden", "_pageId", "_deferred"];
        using Presentation deck = Load(s_deck.Value, isDeferred: false);
        Slide empty = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
        while (empty.Shapes.Shapes.Count > 0)
        {
            empty.Shapes.Shapes.RemoveAt(0);
        }

        foreach (Slide slide in deck.Slides.ToArray())
        {
            _ = slide.EnsureNotes();
            slide.Name = "Name";
            slide.DrawsMasterShapes = false;
            slide.ShowMasterPlaceholderAnimations = false;
            _ = slide.AppData;
            _ = slide.Timing;
            slide.ClearContent();
        }

        foreach (FieldInfo field in new[] { typeof(Slide), typeof(SlideBase) }
            .SelectMany(static type => type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(field => !kept.Contains(field.Name) && !field.Name.StartsWith('<')))
        {
            foreach (Slide slide in deck.Slides)
            {
                object? value = field.GetValue(slide);
                Assert.IsTrue(value is null or false or 0u || value is ShapeTree { Shapes.Count: 0 } || (field.Name.StartsWith("_showMaster", StringComparison.Ordinal) && value is true), field.Name + " is " + value);
            }
        }
    }

    // ---- threads ----------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ManyThreads_ReadEachSlideOnce_AndFindItComplete()
    {
        using Presentation eager = Load(s_deck.Value, isDeferred: false);
        string expected = View(eager);
        for (int round = 0; round < 3; round++)
        {
            using Presentation deck = Load(s_deck.Value);
            using var start = new Barrier(6);
            var failures = new List<string>();
            Thread[] threads =
            [
                .. Enumerable.Range(0, 6).Select(i => new Thread(() =>
                {
                    start.SignalAndWait();
                    string? failure = null;
                    try
                    {
                        // Some threads want one slide, some the lists of the deck, and some everything.
                        failure = (i % 3) switch
                        {
                            0 => View(deck) == expected ? null : "view",
                            1 => deck.Images.Count == eager.Images.Count && deck.Media.Count == eager.Media.Count && deck.GetExternalResources().Count == eager.GetExternalResources().Count ? null : "lists",
                            _ => Enumerable.Range(0, 6).All(at => TextOf(deck.Slides[5 - at]) == "Text " + (6 - at)) ? null : "text",
                        };
                    }
                    catch (Exception exception)
                    {
                        failure = exception.ToString();
                    }

                    if (failure is not null)
                    {
                        lock (failures)
                        {
                            failures.Add(failure);
                        }
                    }
                })),
            ];
            foreach (Thread thread in threads)
            {
                thread.Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }

            Assert.IsEmpty(failures, string.Join('\n', failures));
            Assert.AreEqual(6, Loader(deck).ReadCount);
        }
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------------

    // Six slides: notes on 1, a picture and a hidden 2, a comment on 3, a link from 5 to 2, a slide number on 6, two sections and a custom show.
    private static byte[] CreateDeck()
    {
        using Presentation deck = CreateSlides(6);
        deck.Slides[0].EnsureNotes().Text = "Notes 1";
        _ = deck.Slides[1].Shapes.Shapes.AddPicture(deck.Images.Add(ObjectDecks.Png).Reference);
        deck.Slides[1].Hidden = true;
        _ = deck.Slides[2].Comments.Add(deck.Commenters.Add("Ada", "A"), "A comment");
        deck.Slides[4].Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(deck.Slides[1]);
        _ = ((VectorShape)deck.Slides[5].Shapes.Shapes.AddTextBox(s_box, string.Empty)).TextBody!.Paragraphs[0].AppendField(TextFieldKind.SlideNumber);
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = deck.Sections.Add("Two", deck.Slides[3]);
        _ = deck.CustomShows.Add("Short", [deck.Slides[0], deck.Slides[2]]);
        return Save(deck);
    }

    private static Presentation CreateSlides(int count)
    {
        var deck = Presentation.Create();
        for (int i = 0; i < count; i++)
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
            while (slide.Shapes.Shapes.Count > 0)
            {
                slide.Shapes.Shapes.RemoveAt(0);
            }

            _ = slide.Shapes.Shapes.AddTextBox(s_box, "Text " + (i + 1));
        }

        return deck;
    }

    // Does the same to both decks, and expects the same file from both: the slides that were not read give what a read of them gives.
    private static void AssertSameAsEager(Action<Presentation> edit, Action<Presentation> check, byte[]? package = null)
    {
        using Presentation eager = Load(package ?? s_deck.Value, isDeferred: false);
        using Presentation deck = Load(package ?? s_deck.Value);
        edit(eager);
        edit(deck);

        byte[] expected = Save(eager, StatisticsPolicy.Preserve);
        byte[] saved = Save(deck, StatisticsPolicy.Preserve);

        check(deck);
        CollectionAssert.AreEqual(Entries(expected), Entries(saved));
        AssertSameParts(expected, saved);
    }

    // Slide 2 gets the frame and the chart part of slide 1.
    private static byte[] ShareChart(byte[] package)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (string name in new[] { "ppt/slides/slide{0}.xml", "ppt/slides/_rels/slide{0}.xml.rels" })
            {
                byte[] content;
                using (Stream entry = zip.GetEntry(name.Replace("{0}", "1", StringComparison.Ordinal))!.Open())
                using (var copy = new MemoryStream())
                {
                    entry.CopyTo(copy);
                    content = copy.ToArray();
                }

                string second = name.Replace("{0}", "2", StringComparison.Ordinal);
                zip.GetEntry(second)!.Delete();
                using Stream target = zip.CreateEntry(second).Open();
                target.Write(content);
            }
        }

        return stream.ToArray();
    }

    // The writer cuts coordinates at 32 bits, except those that the file had. The slide has to tell them to the save, also when it is read after the load.
    [TestMethod]
    [Requirement("FR-PPTX-035")]
    [Requirement("FR-CORE-252")]
    public void AWideCoordinate_OfASlideThatIsReadLater_IsKeptThroughAChange()
    {
        const string Wide = "<a:off x=\"12884901882\"";
        using var built = Presentation.Create();
        _ = built.Slides.Add(built.Layouts[0]).Shapes.Shapes.AddTextBox(new Rect2D(new Length(914400), new Length(914400), new Length(914400), new Length(914400)), "wide");
        using var file = new MemoryStream();
        built.Save(file, DocumentFormat.Pptx);
        byte[] package = EditSlide(file.ToArray(), static xml => xml.Replace("<a:off x=\"914400\"", Wide, StringComparison.Ordinal));

        using Presentation deck = Load(package);
        Assert.AreEqual(0, Loader(deck).ReadCount);
        deck.Slides[0].Shapes.Shapes[^1].Name = "Changed";
        using var saved = new MemoryStream();
        deck.Save(saved, DocumentFormat.Pptx);

        string slide = string.Empty;
        _ = EditSlide(saved.ToArray(), xml => slide = xml);
        Assert.Contains("name=\"Changed\"", slide);
        Assert.Contains(Wide, slide);
    }

    // A zoom whose slide is gone holds the number of that slide. A new slide with the number would be shown by the zoom.
    [TestMethod]
    [Requirement("FR-PPTX-035")]
    public void ANewSlide_DoesNotGetTheNumberInAZoomThatWasNotRead_AndTheOtherSlidesWait()
    {
        using var built = Presentation.Create();
        Slide first = built.Slides.Add(built.Masters[0].Layouts[0]);
        _ = built.Slides.Add(built.Masters[0].Layouts[0]);
        Slide last = built.Slides.Add(built.Masters[0].Layouts[0]);
        uint lost = last.Id;
        _ = first.Shapes.Shapes.AddSlideZoom(last, new Rect2D(new Length(914400), new Length(914400), new Length(914400), new Length(914400)));
        built.Slides.Remove(last);
        using var file = new MemoryStream();
        built.Save(file, DocumentFormat.Pptx);

        using Presentation deck = Load(file.ToArray());
        Slide added = deck.Slides.Add(deck.Masters[0].Layouts[0]);

        Assert.AreNotEqual(lost, added.Id);
        Assert.AreEqual(1, Loader(deck).ReadCount);
        Assert.IsTrue(deck.Slides[1].IsDeferred);
    }

    private static byte[] EditSlide(byte[] package, Func<string, string> change)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open());
            writer.Write(change(xml));
        }

        return stream.ToArray();
    }

    private static DeferredSlideLoader Loader(Presentation deck)
    {
        return deck.SourcePackage!.Content.DeferredSlides!;
    }

    private static LoadOptions Options(bool isDeferred)
    {
        return new LoadOptions { DeferSlideParsing = isDeferred, TimeProvider = s_clock };
    }

    private static Presentation Load(byte[] package, bool isDeferred = true)
    {
        return Presentation.Load(package, Options(isDeferred));
    }

    private static string TextOf(Slide slide)
    {
        return ((VectorShape)slide.Shapes.Shapes[0]).TextBody!.GetPlainText();
    }

    private static void SetText(Slide slide, string text)
    {
        ((VectorShape)slide.Shapes.Shapes[0]).TextBody!.SetText(text);
    }

    private static string View(Presentation deck)
    {
        // The version counts what the load itself wrote, which is less when slides wait.
        string view = deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson().ToString()!;
        return view[..view.LastIndexOf(",\"version\":", StringComparison.Ordinal)];
    }

    private static byte[] Save(Presentation deck, StatisticsPolicy statistics = StatisticsPolicy.UpdateIfModified)
    {
        return Save(deck, new SaveOptions { Statistics = statistics });
    }

    private static byte[] Save(Presentation deck, SaveOptions options, DocumentFormat? format = null)
    {
        using var target = new MemoryStream();
        deck.Save(target, format ?? DocumentFormat.Pptx, options with { TimeProvider = s_clock });
        return target.ToArray();
    }

    // The name and a hash of every entry.
    private static string[] Entries(byte[] package)
    {
        return [.. Read(package).Select(static entry => entry.Key + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(entry.Value))).Order(StringComparer.Ordinal)];
    }

    private static void AssertSameParts(byte[] expected, byte[] actual, params string[] changed)
    {
        SortedDictionary<string, byte[]> before = Read(expected);
        SortedDictionary<string, byte[]> after = Read(actual);
        CollectionAssert.AreEqual(before.Keys, after.Keys);
        foreach ((string name, byte[] content) in before)
        {
            if (!changed.Contains(name))
            {
                Assert.AreEqual(Encoding.UTF8.GetString(content), Encoding.UTF8.GetString(after[name]), name);
                CollectionAssert.AreEqual(content, after[name], name);
            }
        }
    }

    private static byte[] Entry(byte[] package, string part)
    {
        return Read(package)[part[1..]];
    }

    private static byte[]? TryEntry(byte[] package, string part)
    {
        return Read(package).GetValueOrDefault(part[1..]);
    }

    private static SortedDictionary<string, byte[]> Read(byte[] package)
    {
        var entries = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package));
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream content = entry.Open();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            entries.Add(entry.FullName, copy.ToArray());
        }

        return entries;
    }
}
