// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Actions;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;
using PowerSharp.Tests.Formats.Ppt.Writer;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>
/// Tests of <see cref="PptSourceRecords"/> (T22.26.02, FR-PPT-290, TR-PPT-002) with files that are written the way PowerPoint 97 to 2003 and LibreOffice do: settings say which headers and footers
/// a slide shows, and the masters have more than one color scheme.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-290")]
public sealed class OldFileRecordsTests
{
    private const ushort SlidesInstance = 3;
    private const int Today = 2;
    private const int Number = 8;
    private const int Footer = 0x20;
    private const ushort ShowInfo = 0x03F9;

    private static PptDeck CreateDeck(params byte[][] masterExtras)
    {
        var deck = new PptDeck(masterExtras);
        deck.DocumentRecords.Add(PptDeck.HeadersFooters(SlidesInstance, 0, Today | Number | Footer, footer: "Of the document"));
        return deck;
    }

    private static byte[] BodyOf(WrittenRecord parent, RecordType type)
    {
        return parent.Children.First(child => child.Type == type).Body;
    }

    private static int ShapeCount(WrittenRecord slide)
    {
        return slide.All.Count(static record => record.Type == RecordType.OfficeArtClientAnchor);
    }

    [TestMethod]
    public void Save_FootersThatTheSettingsShow_StayInTheSettings()
    {
        PptDeck deck = CreateDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing());
        deck.AddSlide(257, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.HeadersFooters(0, 0, Today | Footer, footer: "Of the slide"), PptDeck.Drawing());
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(Today | Number | Footer, written.Document[RecordType.HeadersFooters, SlidesInstance][RecordType.HeadersFootersAtom].Body[2]);
        Assert.IsFalse(written.Slides[0].Has(RecordType.HeadersFooters));
        Assert.AreEqual(0, ShapeCount(written.Slides[0]));
        Assert.AreEqual(Today | Footer, written.Slides[1][RecordType.HeadersFooters][RecordType.HeadersFootersAtom].Body[2]);
        Assert.AreEqual(0, ShapeCount(written.Slides[1]));
        Assert.AreEqual("Of the document", written.Presentation.Slides[0].HeaderFooter.FooterText);
        Assert.IsTrue(written.Presentation.Slides[0].HeaderFooter.IsSlideNumberVisible);
        Assert.AreEqual("Of the slide", written.Presentation.Slides[1].HeaderFooter.FooterText);
        Assert.IsFalse(written.Presentation.Slides[1].HeaderFooter.IsSlideNumberVisible);
        written.Presentation.Dispose();
    }

    // The settings of the document would show the footer again on a slide from which it was taken.
    [TestMethod]
    public void Save_FooterTakenFromASlide_StaysAway()
    {
        PptDeck deck = CreateDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing());
        deck.AddSlide(257, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing());
        using Presentation presentation = deck.Load();
        presentation.Slides[1].HeaderFooter.FooterText = null;

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(Today, written.Slides[1][RecordType.HeadersFooters][RecordType.HeadersFootersAtom].Body[2]);
        Assert.AreEqual("Of the document", written.Presentation.Slides[0].HeaderFooter.FooterText);
        Assert.IsFalse(written.Presentation.Slides[1].HeaderFooter.IsFooterVisible);
        Assert.IsTrue(written.Presentation.Slides[1].HeaderFooter.IsSlideNumberVisible);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_OldMaster_KeepsItsSchemesAndPositions()
    {
        byte[] first = [1, 2, 3, 0, .. new byte[28]];
        byte[] second = [4, 5, 6, 0, .. new byte[28]];
        PptDeck deck = CreateDeck(PptRecords.Atom((ushort)RecordType.ColorSchemeAtom, first, 6), PptRecords.Atom((ushort)RecordType.ColorSchemeAtom, second, 6));
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing());
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);

        WrittenRecord master = written.MainMasters[0];
        WrittenRecord[] schemes = [.. master.Children.Where(static record => record is { Type: RecordType.ColorSchemeAtom, Instance: 6 })];
        Assert.HasCount(2, schemes);
        CollectionAssert.AreEqual(first, schemes[0].Body);
        CollectionAssert.AreEqual(second, schemes[1].Body);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 0x0A, 7, 9, 8, 0, 0 }, BodyOf(master, RecordType.SlideAtom)[4..12]);
        WrittenRecord.AreEqual(master.All.Where(static record => record.Type == RecordType.PlaceholderAtom).Select(static record => record.Number(0)), 0u, 1u, 2u, 3u, 4u);
        written.Presentation.Dispose();
    }

    // LibreOffice gives the background the last identifier and writes one for each slide, also for those that show the background of their master.
    [TestMethod]
    public void Save_BackgroundBehindTheShapes_KeepsItsIdentifier()
    {
        // The group of the drawing has the first identifier of a cluster that belongs to the slide alone.
        byte[] root = PptRecords.Container(0xF004, 0, PptRecords.Record(0xF009, 1, 0, new byte[16]), PptRecords.Record(0xF00A, 2, 0, PptRecords.U32(3072, 5)));
        byte[] group = PptRecords.Container(0xF003, 0, root, PptDeck.Shape(3073, 100, 100, 200, 200));
        byte[] drawing = PptRecords.Container(0x040C, 0, PptRecords.Container(0xF002, 0, group, PptDeck.Background(3074)));
        PptDeck deck = CreateDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, drawing);
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] headers = [.. written.Slides[0].All.Where(static record => record.Type == RecordType.OfficeArtFSP)];
        Assert.AreEqual(1u, headers.First(static record => (record.Number(4) & 0xC00) == 0x800).Number(0) % 1024);
        Assert.AreEqual(2u, headers.First(static record => (record.Number(4) & 0x400) != 0).Number(0) % 1024);
        Assert.IsNull(written.Presentation.Slides[0].BackgroundOrNull);
        written.Presentation.Dispose();
    }

    // A time and a sound count only with their flags, so the model does not have them; LibreOffice writes the time without the flag.
    [TestMethod]
    public void Save_ShowSettingsThatDoNotCount_StayUntilTheSlideChanges()
    {
        byte[] settings = [0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0x11, 0, 0, 0, 0, 0];
        PptDeck deck = CreateDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptRecords.Atom(ShowInfo, settings), PptDeck.Drawing());
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);
        CollectionAssert.AreEqual(settings, BodyOf(written.Slides[0], RecordType.SlideShowSlideInfoAtom));
        written.Presentation.Dispose();

        presentation.Slides[0].Hidden = true;
        written = WrittenPpt.Write(presentation);
        Assert.AreEqual(5, BodyOf(written.Slides[0], RecordType.SlideShowSlideInfoAtom)[10]);
        written.Presentation.Dispose();
    }

    // LibreOffice counts the placeholders of a kind in its own way: the second body has the place of the first here.
    [TestMethod]
    public void Save_PlacesOfPlaceholders_Stay()
    {
        PptDeck deck = CreateDeck();
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7, PptDeck.Title, PptDeck.Body, PptDeck.Body),
            null,
            PptDeck.Drawing(PptDeck.Shape(1025, 0, 0, 500, 100, PptDeck.Title, 0), PptDeck.Shape(1026, 0, 200, 500, 300, PptDeck.Body, 2), PptDeck.Shape(1027, 0, 400, 500, 500, PptDeck.Body, 2)));
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.Slides[0].All.Where(static record => record.Type == RecordType.PlaceholderAtom).Select(static atom => atom.Number(0)), 0u, 2u, 2u);
        written.Presentation.Dispose();
    }

    // A jump has an entry in the list of PowerPoint too, and a link to a slide without a title has a blank in place of it.
    [TestMethod]
    [Requirement("FR-PPT-190")]
    public void Save_LinksInsideTheDeck_KeepTheirEntries()
    {
        const int Jump = 3;
        const int Link = 4;
        const int SlideKind = 7;
        const int NextKind = 0;
        const uint Flags = 6;
        PptDeck deck = CreateDeck();
        deck.DocumentRecords.Add(PptRecords.Container(0x0409, 0, PptRecords.Atom(0x040A, PptRecords.U32(6)), Entry(5, 3, "257,2, "), Entry(6, 0, "NEXT")));
        byte[] flags = PptRecords.Container(0x0FE4, 0, PptRecords.Atom(0x0FD3, PptRecords.U32(6)), PptRecords.Atom(0x1018, PptRecords.U32(Flags)));
        byte[] tag = PptRecords.Container(0x138A, 0, PptRecords.CString(0, "___PPT9"), PptRecords.Record(0x138B, 0, 0, flags));
        deck.DocumentRecords.Add(PptRecords.Container(0x07D0, 0, PptRecords.Container(0x1388, 0, tag)));
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(
                PptDeck.Shape(1025, 0, 0, 500, 100, clientData: ActionDeck.Info(Link, hyperlink: 5, kind: SlideKind)),
                PptDeck.Shape(1026, 0, 200, 500, 300, clientData: ActionDeck.Info(Jump, hyperlink: 6, jump: 1, kind: NextKind))));
        deck.AddSlide(257, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing());
        using Presentation presentation = deck.Load();
        Assert.AreSame(presentation.Slides[1], presentation.Slides[0].Shapes.Shapes[0].ClickAction!.TargetSlide);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] links = [.. written.Document[RecordType.ExternalObjectList].Children.Where(static record => record.Type == RecordType.ExternalHyperlink)];
        Assert.HasCount(2, links);
        WrittenRecord.AreEqual(links[0].ChildTypes, RecordType.ExternalHyperlinkAtom, RecordType.CString);
        Assert.AreEqual("257,2, ", System.Text.Encoding.Unicode.GetString(links[0][RecordType.CString, 3].Body));
        WrittenRecord[] infos = [.. written.Slides[0].All.Where(static record => record.Type == RecordType.InteractiveInfoAtom)];
        WrittenRecord.AreEqual(infos.Select(static info => info.Number(4)), 5u, 6u);
        Assert.AreEqual(NextKind, infos[1].Body[12]);
        WrittenRecord extension = written.Document.Tag("___PPT9").Single(static record => record.Type == RecordType.ExternalHyperlink9);
        Assert.AreEqual(6u, extension[RecordType.ExternalHyperlinkAtom].Number(0));
        Assert.AreEqual(Flags, extension[RecordType.ExternalHyperlinkFlagsAtom].Number(0));
        written.Presentation.Dispose();

        static byte[] Entry(uint id, ushort instance, string text)
        {
            return PptRecords.Container(0x0FD7, 0, PptRecords.Atom(0x0FD3, PptRecords.U32(id)), PptRecords.CString(instance, text));
        }
    }

    // PowerPoint counts the mark of the paragraph to the link of a whole paragraph, LibreOffice does not.
    [TestMethod]
    [DataRow(3)]
    [DataRow(4)]
    [Requirement("FR-PPT-190")]
    public void Save_LinkOfAWholeParagraph_KeepsItsRange(int end)
    {
        PptDeck deck = CreateDeck();
        byte[][] text = [PptText.Header(4), PptText.Chars("One\rTwo"), ActionDeck.Info(3, jump: 1, kind: 0), PptRecords.Atom(0x0FDF, PptRecords.U32(0, (uint)end))];
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(1025, 0, 0, 500, 100, text: text)));
        using Presentation presentation = deck.Load();

        var written = WrittenPpt.Write(presentation);

        WrittenRecord range = written.Slides[0].All.Single(static record => record.Type == RecordType.TextInteractiveInfoAtom);
        Assert.AreEqual((uint)end, range.Number(4));
        written.Presentation.Dispose();
    }
}
