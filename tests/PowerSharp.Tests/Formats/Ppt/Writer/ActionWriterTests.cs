// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Actions;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="ActionWriter"/> (T22.20.04, FR-PPT-326): each action of table 5.6, of shapes and of runs, comes back as it was.</summary>
[TestClass]
public sealed class ActionWriterTests
{
    private static readonly HyperlinkSound s_sound = HyperlinkSound.FromWav("tick.wav", "RIFF\u0004\0\0\0WAVE"u8.ToArray());

    private static readonly Dictionary<string, Func<Presentation, Hyperlink>> s_actions = new(StringComparer.Ordinal)
    {
        ["address"] = static _ => Hyperlink.ToUrl("https://example.org/a?b=c"),
        ["address with a part and a tip"] = static _ => Hyperlink.ToUrl("https://example.org/a#part") with { Tooltip = "Shown at the pointer" },
        ["mail"] = static _ => Hyperlink.ToUrl("mailto:someone@example.org?subject=Hello"),
        ["next"] = static _ => Hyperlink.NextSlide,
        ["previous"] = static _ => Hyperlink.PreviousSlide,
        ["first"] = static _ => Hyperlink.FirstSlide,
        ["last"] = static _ => Hyperlink.LastSlide,
        ["last viewed"] = static _ => Hyperlink.LastViewedSlide,
        ["end"] = static _ => Hyperlink.EndShow,
        ["slide"] = static presentation => Hyperlink.ToSlide(presentation.Slides[1]),
        ["custom show"] = static presentation => Hyperlink.ToCustomShow(presentation.CustomShows[0], true),
        ["custom show without return"] = static presentation => Hyperlink.ToCustomShow(presentation.CustomShows[0], false),
        ["file"] = static _ => Hyperlink.OpenFile("notes.txt"),
        ["file of a drive"] = static _ => Hyperlink.OpenFile("file:///C:\\Data\\notes.txt"),
        ["presentation"] = static _ => Hyperlink.OpenPresentation("other.ppt"),
        ["macro"] = static _ => Hyperlink.RunMacro("Module1.Start"),
        ["program"] = static _ => Hyperlink.RunProgram("notepad.exe"),
        ["media"] = static _ => Hyperlink.StartStopMedia,
        ["verb"] = static _ => Hyperlink.InvokeOleVerb(1),
        ["highlight and stopped sound"] = static _ => Hyperlink.NextSlide with { FlashesOnClick = true, EndSounds = true },
        ["sound"] = static _ => Hyperlink.NextSlide with { Sound = s_sound },
        ["only a sound"] = static _ => Hyperlink.None with { Sound = s_sound },
    };

    /// <summary>Gets the names of the actions.</summary>
    public static IEnumerable<object[]> Names => s_actions.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Write_ActionOfAShape_IsReadBack(string name)
    {
        using Presentation presentation = Create(out Slide slide);
        Hyperlink link = s_actions[name](presentation);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000));
        shape.ClickAction = link;
        shape.HoverAction = link;

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes, string.Join(' ', written.WriteCodes));
        Assert.IsEmpty(written.ReadCodes, string.Join(' ', written.ReadMessages));
        Shape read = written.Presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(Describe(link), Describe(read.ClickAction!));
        Assert.AreEqual(Describe(link), Describe(read.HoverAction!));
    }

    [TestMethod]
    [Requirement("FR-PPT-191")]
    public void Write_ScreenTip_HasTheRecordsThatPowerPointAccepts()
    {
        using Presentation presentation = Create(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000));
        shape.ClickAction = Hyperlink.ToUrl("https://example.org/") with { Tooltip = "Tip" };

        WrittenRecord link = WrittenPpt.Write(presentation).Document.Tag("___PPT9").Single(static record => record.Type == RecordType.ExternalHyperlink9);

        CollectionAssert.AreEqual((RecordType[])[RecordType.ExternalHyperlinkAtom, RecordType.CString, RecordType.ExternalHyperlinkFlagsAtom], link.ChildTypes);
        Assert.AreEqual(0, link[RecordType.CString].Instance);
        Assert.AreEqual(0u, link[RecordType.ExternalHyperlinkFlagsAtom].Number(0));
    }
    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Write_ActionOfARun_IsReadBack(string name)
    {
        using Presentation presentation = Create(out Slide slide);
        Hyperlink link = s_actions[name](presentation);
        VectorShape shape = slide.Shapes.Shapes.AddTextBox(PictureDeck.Box(0, 0, 3_000_000, 900_000), "A linked text");
        shape.TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Properties.ClickHyperlink = link;

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes, string.Join(' ', written.WriteCodes));
        Assert.IsEmpty(written.ReadCodes, string.Join(' ', written.ReadMessages));
        Run read = ((VectorShape)written.Presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items.OfType<Run>().Single();
        Assert.AreEqual("A linked text", read.Text);
        Assert.AreEqual(Describe(link), Describe(read.Properties.ClickHyperlink!));
    }

    [TestMethod]
    [Requirement("FR-PPT-191")]
    [DataRow(@"C:\My files\a 100% #1.docx", @"file:///C:\My%20files\a%20100%25%20%231.docx")]
    [DataRow(@"\\server\my share\notes.docx", @"file:///\\server\my%20share\notes.docx")]
    [DataRow(@"C:\My%20files\a.docx", @"file:///C:\My%20files\a.docx")]
    public void ToTarget_PathWithBlanks_IsAnAddressAndBecomesThePathAgain(string path, string address)
    {
        Assert.AreEqual(address, ExHyperlinkMapper.ToTarget(path));
        Assert.AreEqual(path.Replace("%20", " ", StringComparison.Ordinal), ActionWriter.ToFilePath(address));
    }

    [TestMethod]
    [Requirement("FR-PPT-191")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Odp)]
    public void Convert_FileLinksWithBlanks_AreAddressesInTheOtherFormat(DocumentFormat format)
    {
        using Presentation presentation = Create(out Slide slide);
        Hyperlink[] links = [Hyperlink.OpenFile(@"C:\My files\a b.docx"), Hyperlink.RunProgram(@"C:\My files\a b.exe"), Hyperlink.OpenPresentation(@"..\my decks\c d.pptx", 2)];
        foreach (Hyperlink link in links)
        {
            slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000)).ClickAction = link;
        }

        using Presentation binary = Reload(presentation, DocumentFormat.Ppt);
        using Presentation converted = Reload(binary, format);

        foreach (Shape shape in converted.Slides[0].Shapes.Shapes)
        {
            string address = (shape.ClickAction!.Path ?? shape.ClickAction.Url)!;
            string file = address.Split('#')[0].Replace('\\', '/');
            Assert.IsTrue(HyperlinkUrl.IsValidUri(file), address);
            Assert.Contains("%20", file);
        }

        using Presentation again = Reload(converted, DocumentFormat.Ppt);
        Assert.HasCount(links.Length, again.Slides[0].Shapes.Shapes);
    }

    private static Presentation Reload(Presentation presentation, DocumentFormat format)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format);
        stream.Position = 0;
        return Presentation.Load(stream);
    }

    [TestMethod]
    public void Write_EqualLinks_ShareOneObject()
    {
        using Presentation presentation = Create(out Slide slide);
        for (int i = 0; i < 6; i++)
        {
            slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000)).ClickAction = Hyperlink.ToUrl("https://example.org/" + (i % 2)) with { Sound = s_sound };
        }

        var written = WrittenPpt.Write(presentation);

        WrittenRecord list = written.Document[RecordType.ExternalObjectList];
        WrittenRecord.AreEqual(list.ChildTypes, RecordType.ExternalObjectListAtom, RecordType.ExternalHyperlink, RecordType.ExternalHyperlink);
        Assert.AreEqual(2u, list[RecordType.ExternalObjectListAtom].Number(0));
        Assert.HasCount(2, written.Document[RecordType.SoundCollection].Children);
        WrittenRecord.AreEqual(
            written.Slides[^2].All.Where(static record => record.Type == RecordType.InteractiveInfoAtom).Select(static atom => atom.Number(4)), 1u, 2u, 1u, 2u, 1u, 2u);
    }

    [TestMethod]
    public void Write_SlideOfAPresentation_KeepsItsNumber()
    {
        using Presentation presentation = Create(out Slide slide);
        slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000)).ClickAction = Hyperlink.OpenPresentation("other.ppt", 4);

        Hyperlink read = WrittenPpt.Write(presentation).Presentation.Slides[0].Shapes.Shapes[0].ClickAction!;

        Assert.AreEqual(LinkAction.OpenPresentation, read.ActionType);
        StringAssert.StartsWith(read.Path, "other.ppt", StringComparison.Ordinal);
        Assert.AreEqual(4, read.SlideIndexInTarget);
    }

    [TestMethod]
    public void Write_UnknownAction_IsReported()
    {
        using Presentation presentation = Create(out Slide slide);
        slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000)).ClickAction = Hyperlink.Unknown("ppaction://new", null);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS0102");
        Assert.IsNull(written.Presentation.Slides[0].Shapes.Shapes[0].ClickAction);
    }

    [TestMethod]
    public void Write_LinksOfPowerPoint_AreTheSame()
    {
        using Presentation presentation = PptCorpus.Load("ppt-links");

        Presentation read = WrittenPpt.Write(presentation).Presentation;

        string[] expected = Links(presentation);
        Assert.IsGreaterThan(5, expected.Length);
        CollectionAssert.AreEqual(expected, Links(read), string.Join('\n', Links(read)));

        static string[] Links(Presentation deck)
        {
            return [.. deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).SelectMany(static shape => Get(shape))];
        }

        static IEnumerable<string> Get(Shape shape)
        {
            IEnumerable<Hyperlink?> links = [shape.ClickAction, shape.HoverAction];
            if (shape is VectorShape { TextBody: { } body })
            {
                links = links.Concat(body.Paragraphs.SelectMany(static paragraph => paragraph.Items.OfType<Run>()).SelectMany(static run => (Hyperlink?[])[run.Properties.ClickHyperlink, run.Properties.HoverHyperlink]));
            }

            return links.OfType<Hyperlink>().Select(link => shape.Name + ": " + Describe(link));
        }
    }

    private static Presentation Create(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        Slide second = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = presentation.CustomShows.Add("The show", [second]);
        return presentation;
    }

    private static string Describe(Hyperlink link)
    {
        return FormattableString.Invariant(
            $"{link.ActionType} url={link.Url} path={link.Path} slide={link.TargetSlide?.Index} show={link.TargetCustomShow?.Name}/{link.ReturnAfterCustomShow} macro={link.MacroName} verb={link.OleVerb} tip={link.Tooltip} {link.FlashesOnClick} {link.EndSounds} sound={link.Sound?.Name}:{link.Sound?.Data.Length}");
    }
}
