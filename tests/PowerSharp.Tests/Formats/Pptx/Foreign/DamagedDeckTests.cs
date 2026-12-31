// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Foreign;

namespace PowerSharp.Tests.Formats.Pptx.Foreign;

/// <summary>Files with one damaged part: the rest of the deck is read, the damage is reported, and the deck can be described and saved.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-010")]
[Requirement("FR-PKG-061")]
[Requirement("FR-PPTX-240")]
public sealed class DamagedDeckTests
{
    private const string Slide2Part = ForeignDeck.Slide2;

    // A block type that Deflate does not have.
    private const string Slide3 = "ppt/slides/slide3.xml";

    private static readonly byte[] s_noDeflate = [0xFF, 0xFF, 0xFF, 0xFF];

    [TestMethod]
    [DataRow(ForeignDeck.Slide1)]
    [DataRow(ForeignDeck.Picture)]
    [DataRow("ppt/presentation.xml")]
    [DataRow("ppt/theme/theme1.xml")]
    public void Save_APartWithAWrongChecksum_KeepsTheDeck(string item)
    {
        byte[] deck = new ForeignDeck().Build((name, entry) =>
        {
            if (name == item)
            {
                entry.Crc32 = 0x0BADC0DE;
            }
        });

        byte[] saved = LoadAndSave(deck, 3, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(item == ForeignDeck.Picture || sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0606"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Save_APictureThatCannotBeDecompressed_KeepsTheRest()
    {
        byte[] saved = LoadAndSave(Damage(ForeignDeck.Picture), 3, out _);

        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Load_ASlideThatCannotBeDecompressed_IsLeftOutAndTheOthersAreRead()
    {
        byte[] saved = LoadAndSave(Damage(Slide2Part), 2, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0610"), string.Join('\n', sink.Diagnostics));
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2103"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 2);
    }

    [TestMethod]
    public void Load_ASlideOfZeroBytes_IsLeftOutAndTheOthersAreRead()
    {
        byte[] deck = new ForeignDeck().EditBytes(Slide2Part, static bytes => new byte[bytes.Length]).Build();

        byte[] saved = LoadAndSave(deck, 2, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2103"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 2);
    }

    [TestMethod]
    public void Load_ADeckWithoutASlideMaster_GetsTheDefaultOneAndCanBeSaved()
    {
        const int Slides = 3;
        var deck = new ForeignDeck();

        // Nothing leads to the master any more: neither the presentation nor a slide.
        _ = deck.Edit(ForeignDeck.MainRelationships, static text => Regex.Replace(text, "<Relationship [^>]*/slideMaster\"[^>]*>", string.Empty));
        foreach (string name in deck.Names.Where(static name => name.StartsWith("ppt/slides/_rels/", StringComparison.Ordinal)).ToArray())
        {
            _ = deck.Edit(name, static text => Regex.Replace(text, "<Relationship [^>]*/slideLayout\"[^>]*>", string.Empty));
        }

        byte[] saved = LoadAndSave(deck.Build(), Slides, out RecordingDiagnosticsSink sink);

        Assert.AreEqual("/ppt/presentation.xml", sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS2125").Location?.PartName);
        AssertWhole(saved, Slides);
        using var again = Presentation.Load(new MemoryStream(saved, writable: false));
        Assert.HasCount(1, again.Masters);
        Assert.HasCount(1, again.Masters[0].Layouts);
        Assert.IsTrue(again.Slides.All(slide => slide.Layout == again.Masters[0].Layouts[0]));
    }

    /// <summary>Without the relationships of the main part its slides cannot be found, and a save of an empty deck would write that loss over the file.</summary>
    [TestMethod]
    public void Load_WithoutTheMainRelationships_IsACorruptDocumentAndNoEmptyDeck()
    {
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(new ForeignDeck().Remove(ForeignDeck.MainRelationships).Build(), RepairPolicy.Repair, out _));

        Assert.Contains("presentation.xml", exception.Message);
    }

    /// <summary>A file that ends early, without its directory: the parts of the slides are there, those of the masters are not.</summary>
    [TestMethod]
    public void Load_ADeckCutOffBeforeItsMaster_CanBeSaved()
    {
        byte[] deck = new ForeignDeck().Build();
        int cut = deck.AsSpan().IndexOf("ppt/slideMasters/slideMaster1.xml"u8) - 30;

        byte[] saved = LoadAndSave(deck[..cut], 3, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2125"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 3);
    }

    // ---- Damaged relationships ----

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Load_MainRelationshipsDamagedBehindTheMasterAndASlide_GivesTheOtherSlidesBack(bool isCompressedDataDamaged)
    {
        // The relationships of the master and of the first slide are the first two of the part.
        var foreign = new ForeignDeck();
        string text = Encoding.UTF8.GetString(foreign[ForeignDeck.MainRelationships]);
        int cut = text.IndexOf("/>", text.IndexOf("slides/slide1.xml", StringComparison.Ordinal), StringComparison.Ordinal) + 4;
        byte[] deck = isCompressedDataDamaged
            ? foreign.Build((name, entry) => CutDeflate(name, ForeignDeck.MainRelationships, entry, cut))
            : foreign.Edit(ForeignDeck.MainRelationships, xml => xml[..(cut - 2)] + "&broken").Build();

        byte[] saved = LoadAndSave(deck, 3, out RecordingDiagnosticsSink sink);

        AssertPlaced(sink, "/ppt/slides/slide2.xml", "/ppt/slides/slide3.xml");
        CollectionAssert.AreEqual(SlidesOf(new ForeignDeck().Build()), SlidesOf(saved));
        Assert.IsTrue(HasCode(sink, "PS0636"), string.Join('\n', sink.Diagnostics));
        Assert.AreEqual(isCompressedDataDamaged, HasCode(sink, "PS0610"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    [DataRow("deflate")]
    [DataRow("text")]
    [DataRow("empty")]
    public void Load_MainRelationshipsThatCannotBeRead_AreRestoredFromThePartNamesButNotUnderStrict(string kind)
    {
        byte[] deck = kind switch
        {
            "deflate" => Damage(ForeignDeck.MainRelationships),
            "text" => new ForeignDeck().EditBytes(ForeignDeck.MainRelationships, static _ => "hello"u8.ToArray()).Build(),
            _ => new ForeignDeck().EditBytes(ForeignDeck.MainRelationships, static _ => []).Build(),
        };

        byte[] saved = LoadAndSave(deck, 3, out RecordingDiagnosticsSink sink);

        Assert.HasCount(1, PlacedByName(sink, "/ppt/slideMasters/"));
        Assert.HasCount(3, PlacedByName(sink, "/ppt/slides/"));
        CollectionAssert.AreEqual(SlidesOf(new ForeignDeck().Build()), SlidesOf(saved));
        AssertWhole(saved, 3);
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(deck, RepairPolicy.Strict, out _));
        Assert.Contains("presentation.xml", exception.Message);
    }

    [TestMethod]
    public void Load_MainRelationshipsWithoutASlideInAPackageWithoutSlides_IsACorruptDocumentAndNoEmptyDeck()
    {
        var foreign = new ForeignDeck();
        _ = foreign.Remove(ForeignDeck.Slide1).Remove(ForeignDeck.Slide2).Remove(Slide3);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(CutBefore(foreign, "slides/slide1.xml"), RepairPolicy.Repair, out _));

        Assert.Contains("slide parts", exception.Message);
    }

    [TestMethod]
    public void Load_LostSlides_AreOrderedByTheNumberAndNotByTheTextOfTheName()
    {
        // The third slide of the list is slide10.xml: as text its name comes before slide2.xml.
        ForeignDeck foreign = new ForeignDeck()
            .Rename(Slide3, "ppt/slides/slide10.xml")
            .Rename("ppt/slides/_rels/slide3.xml.rels", "ppt/slides/_rels/slide10.xml.rels")
            .Replace(ForeignDeck.ContentTypes, "/ppt/slides/slide3.xml", "/ppt/slides/slide10.xml");

        byte[] saved = LoadAndSave(CutBefore(foreign, "slides/slide1.xml"), 3, out RecordingDiagnosticsSink sink);

        AssertPlaced(sink, "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml", "/ppt/slides/slide10.xml");
        CollectionAssert.AreEqual(SlidesOf(new ForeignDeck().Build()), SlidesOf(saved));
    }

    [TestMethod]
    public void Load_FewerListEntriesThanLostSlides_AppendsTheSlidesUnderFreeIds()
    {
        // One of the two entries that lose their relationship is not in the list either: two parts for one entry.
        ForeignDeck foreign = new ForeignDeck().Edit(ForeignDeck.Main, static xml => WithoutListEntry(xml, 1));
        string[] whole = SlidesOf(new ForeignDeck().Build());
        uint[] listed = ListedIds(foreign);

        byte[] deck = CutBefore(foreign, "slides/slide2.xml");
        using Presentation presentation = Load(deck, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        AssertPlaced(sink, "/ppt/slides/slide2.xml", "/ppt/slides/slide3.xml");
        Assert.HasCount(3, presentation.Slides);
        Assert.AreEqual(listed[0], presentation.Slides[0].Id);
        Assert.IsFalse(listed.Contains(presentation.Slides[1].Id) || listed.Contains(presentation.Slides[2].Id), "A slide took an ID of the list.");
        Assert.AreNotEqual(presentation.Slides[1].Id, presentation.Slides[2].Id);
        byte[] saved = LoadAndSave(deck, 3, out _);
        CollectionAssert.AreEqual(whole, SlidesOf(saved));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Load_MoreListEntriesThanLostSlides_AppendsTheSlidesThatAreThere()
    {
        ForeignDeck foreign = new ForeignDeck().Remove(ForeignDeck.Slide2);
        string[] whole = SlidesOf(new ForeignDeck().Build());

        byte[] saved = LoadAndSave(CutBefore(foreign, "slides/slide2.xml"), 2, out RecordingDiagnosticsSink sink);

        AssertPlaced(sink, "/ppt/slides/slide3.xml");
        CollectionAssert.AreEqual(new[] { whole[0], whole[2] }, SlidesOf(saved));
        AssertWhole(saved, 2);
    }

    [TestMethod]
    [DataRow("p:sldId")]
    [DataRow("p:sldMasterId")]
    public void Load_AListEntryThatCannotBeMatched_KeepsTheSlides(string entry)
    {
        ForeignDeck foreign = new ForeignDeck().Edit(ForeignDeck.Main, xml => Regex.Replace(xml, $"(<{entry} [^>]*r:id=\")[^\"]*", "${1}1"));

        byte[] saved = LoadAndSave(CutBefore(foreign, "slideMasters/slideMaster1.xml"), 3, out RecordingDiagnosticsSink sink);

        AssertPlaced(sink, "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml", "/ppt/slides/slide3.xml");
        CollectionAssert.AreEqual(SlidesOf(new ForeignDeck().Build()), SlidesOf(saved));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Load_ASlideThatWholeRelationshipsDoNotName_StaysOut()
    {
        // Nothing is damaged here: the part is a leftover, as PS2113 says, and no lost slide.
        byte[] deck = new ForeignDeck()
            .Edit(ForeignDeck.MainRelationships, static xml => WithoutRelationship(xml, "slides/slide3.xml"))
            .Build();

        using Presentation presentation = Load(deck, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        Assert.HasCount(2, presentation.Slides);
        Assert.IsFalse(HasCode(sink, "PS2126"), string.Join('\n', sink.Diagnostics));
    }

    [TestMethod]
    public void Load_PackageRelationshipsDamagedBehindTheMainPart_KeepsTheDeck()
    {
        string text = Encoding.UTF8.GetString(new ForeignDeck()[ForeignDeck.PackageRelationships]);
        int cut = text.IndexOf("/>", text.IndexOf("ppt/presentation.xml", StringComparison.Ordinal), StringComparison.Ordinal) + 3;

        byte[] saved = LoadAndSave(new ForeignDeck().Build((name, entry) => CutDeflate(name, ForeignDeck.PackageRelationships, entry, cut)), 3, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(HasCode(sink, "PS0610"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    [DataRow(ForeignDeck.Slide1Relationships)]
    [DataRow("ppt/slideLayouts/_rels/slideLayout1.xml.rels")]
    [DataRow("ppt/slideMasters/_rels/slideMaster1.xml.rels")]
    public void Load_RelationshipsOfAPageThatCannotBeRead_KeepTheSlidesAndAreWrittenAnew(string item)
    {
        foreach (byte[] deck in (byte[][])[Damage(item), new ForeignDeck().EditBytes(item, static _ => "hello"u8.ToArray()).Build()])
        {
            byte[] saved = LoadAndSave(deck, 3, out RecordingDiagnosticsSink sink);

            Assert.IsTrue(HasCode(sink, "PS0636"), string.Join('\n', sink.Diagnostics));
            AssertWhole(saved, 3);
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(deck, RepairPolicy.Strict, out _), item);
        }
    }

    // ---- The strict policy ----

    [TestMethod]
    [Requirement("FR-DOM-304")]
    [DataRow(ForeignDeck.Slide1, true)]
    [DataRow(ForeignDeck.Slide1, false)]
    [DataRow("ppt/presentation.xml", true)]
    [DataRow("ppt/theme/theme1.xml", true)]
    [DataRow(ForeignDeck.PackageRelationships, true)]
    [DataRow(ForeignDeck.PackageRelationships, false)]
    [DataRow(ForeignDeck.ContentTypes, true)]
    [DataRow(ForeignDeck.ContentTypes, false)]
    public void LoadStrict_APartOfTheModelThatIsDamaged_IsACorruptDocument(string item, bool isOnlyTheChecksum)
    {
        byte[] deck = isOnlyTheChecksum ? WrongChecksum(item) : Damage(item);

        // The format is given, because the detection of the format needs the content types and would refuse the file before the load.
        var options = new LoadOptions { Repair = RepairPolicy.Strict, Format = DocumentFormat.Pptx };
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(deck, writable: false), options));

        Assert.AreEqual(isOnlyTheChecksum ? "PS0606" : "PS0610", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void SaveStrict_APictureThatIsDamaged_FailsAndKeepsTheSourceFile(bool isOnlyTheChecksum, bool readsThePictureFirst)
    {
        byte[] deck = isOnlyTheChecksum ? WrongChecksum(ForeignDeck.Picture) : Damage(ForeignDeck.Picture);
        using var folder = new TestTempDirectory();
        string path = folder.WriteAllBytes("deck.pptx", deck);

        // The load is lazy: it does not read the picture, so it does not know of the damage.
        using (var presentation = Presentation.Load(path, new LoadOptions { Repair = RepairPolicy.Strict }))
        {
            if (readsThePictureFirst)
            {
                _ = Assert.ThrowsExactly<CorruptDocumentException>(() => ReadAll(presentation.Images[0]));
            }

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => presentation.Save(path));
            Assert.AreEqual(isOnlyTheChecksum ? "PS0606" : "PS0610", exception.Code.Value);
            using var output = new MemoryStream();
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => presentation.Save(output, DocumentFormat.Pptx));
            Assert.AreEqual(0, output.Length, "Nothing may reach a stream that can be the source.");
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } }));
        }

        CollectionAssert.AreEqual(deck, File.ReadAllBytes(path));
        Assert.HasCount(1, Directory.GetFiles(folder.Path), "No temporary file stays.");
    }

    // The central directory is at the end of the archive: without it the entries are found by their local headers.
    [TestMethod]
    [DataRow(false, "PS0615")]
    [DataRow(true, "PS0616")]
    [Requirement("FR-DOM-304")]
    public void LoadStrict_AnArchiveThatIsCutOff_IsACorruptDocumentAndRepairReportsIt(bool isLastEntryCut, string code)
    {
        byte[] whole = new ForeignDeck().Build();
        int directory = whole.AsSpan().IndexOf("PK\u0001\u0002"u8);
        byte[] deck = whole[..(isLastEntryCut ? directory - 8 : directory)];

        using (Load(deck, RepairPolicy.Repair, out RecordingDiagnosticsSink sink))
        {
            Assert.IsTrue(HasCode(sink, code), string.Join('\n', sink.Diagnostics));
        }

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(deck, RepairPolicy.Strict, out _));
        Assert.AreEqual("PS0610", exception.Code.Value, "The missing directory is reported before the rebuilt one.");
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void LoadStrict_EntriesThatOverlap_AreACorruptDocumentAndRepairReportsThem()
    {
        // The directory gives the last entry the offset of the first one.
        byte[] deck = new ForeignDeck().Build();
        int last = deck.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        deck.AsSpan(last + 42, 4).Clear();

        using (Load(deck, RepairPolicy.Repair, out RecordingDiagnosticsSink sink))
        {
            Assert.IsTrue(HasCode(sink, "PS0611"), string.Join('\n', sink.Diagnostics));
        }

        Assert.AreEqual("PS0611", Assert.ThrowsExactly<CorruptDocumentException>(() => Load(deck, RepairPolicy.Strict, out _)).Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void LoadAndSaveStrict_AWholeDeck_Succeeds()
    {
        using Presentation presentation = Load(new ForeignDeck().Build(), RepairPolicy.Strict, out _);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        AssertWhole(output.ToArray(), 3);
    }

    // ---- What a save under Repair says and keeps ----

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void SaveOverTheSource_APictureDamagedInTheMiddle_KeepsTheReadableBytesAndTellsTheCaller(bool readsThePictureFirst, bool rewrites)
    {
        byte[] picture = new ForeignDeck()[ForeignDeck.Picture];
        const int Readable = 40;
        using var folder = new TestTempDirectory();
        string path = folder.WriteAllBytes("deck.pptx", new ForeignDeck().Build((name, entry) => CutDeflate(name, ForeignDeck.Picture, entry, Readable)));
        var saving = new RecordingDiagnosticsSink();

        using (var presentation = Presentation.Load(path))
        {
            if (readsThePictureFirst)
            {
                _ = ReadAll(presentation.Images[0]);
            }

            presentation.Save(path, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = rewrites }, Diagnostics = new DiagnosticsOptions { Sink = saving } });
        }

        Assert.IsTrue(HasCode(saving, "PS0606") || HasCode(saving, "PS0610"), string.Join('\n', saving.Diagnostics));
        byte[] saved = File.ReadAllBytes(path);
        using var zip = new ZipArchive(new MemoryStream(saved));
        using Stream content = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal)).Open();
        using var bytes = new MemoryStream();
        content.CopyTo(bytes);

        // The decompressor may lose the one byte at the damage.
        Assert.IsGreaterThanOrEqualTo(Readable - 1, (int)bytes.Length);
        CollectionAssert.AreEqual(picture[..(int)bytes.Length], bytes.ToArray());
        AssertWhole(saved, 3);
    }

    // The deck with the relationships of the main part cut off in the middle of the one with the given target.
    private static byte[] CutBefore(ForeignDeck foreign, string target)
    {
        int cut = Encoding.UTF8.GetString(foreign[ForeignDeck.MainRelationships]).IndexOf(target, StringComparison.Ordinal);
        return foreign.Build((name, entry) => CutDeflate(name, ForeignDeck.MainRelationships, entry, cut));
    }

    private static string WithoutRelationship(string xml, string target)
    {
        int at = xml.IndexOf(target, StringComparison.Ordinal);
        int start = xml.LastIndexOf('<', at);
        return xml.Remove(start, xml.IndexOf("/>", at, StringComparison.Ordinal) + 2 - start);
    }

    private static string WithoutListEntry(string xml, int index)
    {
        Match entry = Regex.Matches(xml, "<p:sldId [^>]*/>")[index];
        return xml.Remove(entry.Index, entry.Length);
    }

    private static uint[] ListedIds(ForeignDeck foreign)
    {
        return [.. Regex.Matches(Encoding.UTF8.GetString(foreign[ForeignDeck.Main]), "<p:sldId [^>]*?\\bid=\"(\\d+)\"").Select(static match => uint.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];
    }

    // The parts of one folder that PS2126 names, in the order of the reports.
    private static string[] PlacedByName(RecordingDiagnosticsSink sink, string folder)
    {
        return [.. sink.Diagnostics.Where(diagnostic => diagnostic.Code.Value == "PS2126").Select(static diagnostic => diagnostic.Location?.PartName ?? string.Empty).Where(name => name.StartsWith(folder, StringComparison.Ordinal))];
    }

    private static void AssertPlaced(RecordingDiagnosticsSink sink, params string[] slides)
    {
        CollectionAssert.AreEqual(slides, PlacedByName(sink, "/ppt/slides/"), string.Join('\n', sink.Diagnostics));
    }

    // What each slide of a deck shows, as text, in the order of the deck. The slide number is left out: the file has a wrong one stored, which a save corrects.
    private static string[] SlidesOf(byte[] deck)
    {
        using Presentation presentation = Load(deck, RepairPolicy.Repair, out _);
        return [.. presentation.Slides.Select(static slide => string.Join('|', slide.Shapes.Shapes.Select(static shape => shape.Name + ":" + string.Join("/", (shape as VectorShape)?.TextBody?.Paragraphs.Select(static paragraph => paragraph.Text).Where(static text => text is not ("1" or "2" or "3")) ?? []))))];
    }

    private static bool HasCode(RecordingDiagnosticsSink sink, string code)
    {
        return sink.Diagnostics.Any(diagnostic => diagnostic.Code.Value == code);
    }

    private static byte[] ReadAll(PresentationImage image)
    {
        using Stream content = image.OpenRead();
        using var bytes = new MemoryStream();
        content.CopyTo(bytes);
        return bytes.ToArray();
    }

    // The first bytes of an item as whole Deflate blocks, and then a block type that Deflate does not have.
    private static void CutDeflate(string name, string item, ZipEntrySpec entry, int readable)
    {
        if (name != item)
        {
            return;
        }

        using var output = new MemoryStream();
        using var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true);
        deflate.Write(entry.Data, 0, readable);
        deflate.Flush();
        entry.CompressedData = [.. output.ToArray(), .. s_noDeflate];
    }

    private static byte[] WrongChecksum(string item)
    {
        return new ForeignDeck().Build((name, entry) =>
        {
            if (name == item)
            {
                entry.Crc32 = 0x0BADC0DE;
            }
        });
    }

    private static Presentation Load(byte[] deck, RepairPolicy repair, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Repair = repair, Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    private static byte[] Damage(string item)
    {
        return new ForeignDeck().Build((name, entry) =>
        {
            if (name == item)
            {
                entry.CompressedData = s_noDeflate;
            }
        });
    }

    private static byte[] LoadAndSave(byte[] deck, int slides, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.HasCount(slides, presentation.Slides);
        Assert.IsGreaterThan(100, presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson().Length);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // The saved file has no damage left.
    private static void AssertWhole(byte[] saved, int slides)
    {
        var sink = new RecordingDiagnosticsSink();
        using var again = Presentation.Load(new MemoryStream(saved, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.HasCount(slides, again.Slides);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value is "PS0606" or "PS0607" or "PS0610" or "PS0636" or "PS2103" or "PS2126"), string.Join('\n', sink.Diagnostics));
        SchemaAssert.Valid(saved, SchemaAssert.RequireSchemas(), "the saved deck");
    }
}
