// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Writer;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>
/// Tests of <see cref="PptSourceRecords"/> (T22.26.02, FR-PPT-290, TR-PPT-002) with decks that PowerPoint saved: what has not changed is written with the records of the file, and what has changed
/// is written anew.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-290")]
public sealed class PptSourceRecordsTests
{
    private static List<byte[]> TextsOf(IEnumerable<WrittenRecord> records)
    {
        return [.. records.Where(static record => record.Type == RecordType.Slide).SelectMany(static slide => slide.All).Where(static record => record.Type == RecordType.OfficeArtClientTextbox).Select(static record => record.Body)];
    }

    private static List<byte[]> PropertiesOf(IEnumerable<WrittenRecord> records)
    {
        return [.. records.Where(static record => record.Type == RecordType.Slide).SelectMany(static slide => slide.All).Where(static record => record.Type == RecordType.OfficeArtFOPT).Select(static record => record.Body)];
    }

    private static int CountOfOther(List<byte[]> expected, List<byte[]> actual)
    {
        Assert.HasCount(expected.Count, actual);
        return expected.Zip(actual).Count(static pair => !pair.First.AsSpan().SequenceEqual(pair.Second));
    }

    private static VectorShape FirstText(Presentation presentation)
    {
        return presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<VectorShape>().First(static shape => shape.TextBody?.GetPlainText().Length > 0);
    }

    [TestMethod]
    [DataRow("ppt-basic", false)]
    [DataRow("ppt-shape-types", true)]
    [DataRow("ppt-shape-word-art", false)]
    public void Save_UnchangedDeck_KeepsTheRecords(string name, bool hasEqualProperties)
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus(name);
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(0, CountOfOther(TextsOf(source), TextsOf(written.Records)));
        if (hasEqualProperties)
        {
            // The tables of the other decks name texts by memory addresses of the program that wrote them, which are not kept.
            Assert.AreEqual(0, CountOfOther(PropertiesOf(source), PropertiesOf(written.Records)));
        }

        Assert.IsTrue(presentation.PptRecords!.IsUntouched);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_OneTextChanged_WritesOnlyThatOneAnew()
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus("ppt-basic");
        using Presentation presentation = PptCorpus.Load("ppt-basic");
        FirstText(presentation).TextBody!.SetText("Another text");

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(1, CountOfOther(TextsOf(source), TextsOf(written.Records)));
        Assert.AreEqual("Another text", FirstText(written.Presentation).TextBody!.GetPlainText());
        Assert.IsFalse(presentation.PptRecords!.IsUntouched);
        Assert.IsTrue(presentation.PptRecords.IsCurrent);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_OneFillChanged_IsRead()
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus("ppt-shape-types");
        using Presentation presentation = PptCorpus.Load("ppt-shape-types");
        VectorShape shape = presentation.Slides[0].Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder is null);
        int index = presentation.Slides[0].Shapes.Shapes.IndexOf(shape);
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x12, 0x34, 0x56));

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(1, CountOfOther(PropertiesOf(source), PropertiesOf(written.Records)));
        Assert.AreEqual(shape.Format.Fill, ((VectorShape)written.Presentation.Slides[0].Shapes.Shapes[index]).Format.Fill);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_MasterChanged_StatesTheTextsAnew()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic");
        string[] texts = Texts(presentation);
        presentation.Masters[0].TextStyles.Body.GetOrCreateLevel(1).DefaultRunProperties.Size = Length.FromPoints(41);

        Assert.IsFalse(presentation.PptRecords!.IsCurrent);
        var written = WrittenPpt.Write(presentation);

        CollectionAssert.AreEqual(texts, Texts(written.Presentation));
        Assert.AreEqual(Length.FromPoints(41), written.Presentation.Masters[0].TextStyles.Body.GetLevel(1)!.DefaultRunProperties.Size);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_CopyOfASlide_HasIdentifiersOfItsOwn()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic");
        _ = presentation.Slides.AddCopy(presentation.Slides[0]);
        string[] texts = Texts(presentation);

        var written = WrittenPpt.Write(presentation);

        uint[] ids = [.. written.Records.SelectMany(static record => record.All).Where(static record => record.Type == RecordType.OfficeArtFSP).Select(static record => record.Number(0))];
        Assert.HasCount(ids.Length, ids.Distinct().ToArray());
        CollectionAssert.AreEqual(texts, Texts(written.Presentation));
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_SlideRemovedAndMoved_KeepsTheRest()
    {
        using Presentation presentation = PptCorpus.Load("ppt-shape-types");
        string[] texts = Texts(presentation);
        Assert.IsGreaterThan(1, presentation.Slides.Count);
        presentation.Slides.RemoveAt(0);

        var written = WrittenPpt.Write(presentation);

        Assert.HasCount(presentation.Slides.Count, written.Presentation.Slides);
        CollectionAssert.AreEqual(texts[^Texts(presentation).Length..], Texts(written.Presentation));
        written.Presentation.Dispose();
    }

    [TestMethod]
    [DataRow("ppt-animation")]
    [DataRow("ppt-animation-legacy")]
    public void Save_AnimatedShapeRemoved_LeavesNoAnimationWithoutAShape(string name)
    {
        using Presentation presentation = PptCorpus.Load(name);
        foreach (Slide slide in presentation.Slides)
        {
            slide.Shapes.Shapes.Clear();
        }

        var written = WrittenPpt.Write(presentation);

        Assert.IsTrue(written.Presentation.Slides.All(static slide => slide.Shapes.Shapes.Count == 0));
        Assert.IsFalse(written.Slides.Any(static slide => slide.Has(RecordType.AnimationInfo)));
        written.Presentation.Dispose();
    }

    // A file of PowerPoint 97 has none of the records of later versions, and a save of it adds none while its masters are the same.
    [TestMethod]
    public void Save_OldFile_GetsNoRecordsOfLaterVersionsUntilItsMastersChange()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic-legacy");
        FirstText(presentation).TextBody!.SetText("Another text");

        var kept = WrittenPpt.Write(presentation);

        Assert.IsFalse(HasLaterRecords(kept));
        Assert.AreEqual("Another text", FirstText(kept.Presentation).TextBody!.GetPlainText());
        kept.Presentation.Dispose();
        presentation.Masters[0].TextStyles.Body.GetOrCreateLevel(1).DefaultRunProperties.Size = Length.FromPoints(41);

        var changed = WrittenPpt.Write(presentation);

        Assert.IsTrue(HasLaterRecords(changed));
        Assert.AreEqual(Length.FromPoints(41), changed.Presentation.Masters[0].TextStyles.Body.GetLevel(1)!.DefaultRunProperties.Size);
        changed.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_SlideAddedToAnOldFile_KeepsItsLayout()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic-legacy");
        SlideLayout layout = presentation.Masters[0].Layouts[^1];
        _ = presentation.Slides.Add(layout);

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(layout.LayoutType, written.Presentation.Slides[^1].Layout!.LayoutType);
        written.Presentation.Dispose();
    }

    [TestMethod]
    [Requirement("FR-PPT-230")]
    public void Save_SoundWithoutData_IsNotWritten()
    {
        // PowerPoint for macOS 16.118.1 asks to repair a file that lists one (measured).
        using Presentation presentation = PptCorpus.Load("ppt-animation-legacy");

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] all = [.. written.Records.SelectMany(static record => record.All)];
        WrittenRecord[] sounds = [.. all.Where(static record => record.Type == RecordType.Sound)];
        Assert.HasCount(1, sounds);
        Assert.Contains(RecordType.SoundDataBlob, sounds[0].ChildTypes);
        Assert.AreEqual(4, all.Count(static record => record.Type == RecordType.ExternalObjectRefAtom));

        // The medium is a picture now, which is data that the outline does not have: the next save says the same.
        var again = WrittenPpt.Write(written.Presentation);
        uint[] flags = PersistFlags(written.Records);
        Assert.Contains(4u, flags);
        CollectionAssert.AreEqual(flags, PersistFlags(again.Records));
        written.Presentation.Dispose();
        again.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_SettingsChanged_WritesOnlyThoseAnew()
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus("ppt-review");
        using Presentation presentation = PptCorpus.Load("ppt-review");
        presentation.SlideShow.Loop = presentation.SlideShow.Loop != true;

        var written = WrittenPpt.Write(presentation);

        CollectionAssert.AreNotEqual(BodyOf(source, RecordType.SlideShowDocInfoAtom), BodyOf(written.Records, RecordType.SlideShowDocInfoAtom));
        CollectionAssert.AreEqual(BodyOf(source, RecordType.NormalViewSetInfo9Atom), BodyOf(written.Records, RecordType.NormalViewSetInfo9Atom));
        Assert.AreEqual(presentation.SlideShow.Loop == true, written.Presentation.SlideShow.Loop == true);
        written.Presentation.Dispose();
        presentation.ViewSettings.Normal!.UsesOnePane = presentation.ViewSettings.Normal.UsesOnePane != true;

        var again = WrittenPpt.Write(presentation);

        Assert.AreEqual(presentation.ViewSettings.Normal.UsesOnePane == true, again.Presentation.ViewSettings.Normal!.UsesOnePane == true);
        again.Presentation.Dispose();
    }

    [TestMethod]
    [Requirement("FR-PPT-252")]
    public void Save_CommentAdded_CountsOnFromThoseOfItsAuthor()
    {
        using Presentation presentation = PptCorpus.Load("ppt-review");
        Comment first = presentation.Slides.SelectMany(static slide => slide.Comments).First();
        uint[] before = Indexes(presentation, first.Author.Name);
        _ = first.Slide!.Comments.Add(first.Author, "One more");

        var written = WrittenPpt.Write(presentation);

        uint[] after = Indexes(written.Presentation, first.Author.Name);
        Assert.HasCount(before.Length + 1, after);
        Assert.HasCount(after.Length, after.Distinct().ToArray());
        CollectionAssert.IsSubsetOf(before, after);
        written.Presentation.Dispose();
    }

    // The group that stands for a shape names the entries of its links, which must be there; the link of the shape itself can change.
    [TestMethod]
    public void Save_LinkOfAShapeThatIsAGroupInTheFileChanged_IsRead()
    {
        using Presentation presentation = PptCorpus.Load("ppt-round-trip");
        Shape shape = presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).First(static shape => shape.Name == "Linked");
        shape.ClickAction = Hyperlink.ToUrl("https://example.com/edited");

        var written = WrittenPpt.Write(presentation);

        Shape read = written.Presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).First(static shape => shape.Name == "Linked");
        Assert.AreEqual("https://example.com/edited", read.ClickAction!.Url);
        written.Presentation.Dispose();
    }

    [TestMethod]
    public void Save_LinkedObjectRetargeted_WritesTheNewTarget()
    {
        using Presentation presentation = PptCorpus.Load("ppt-ole");
        EmbeddedObjectShape frame = presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<EmbeddedObjectShape>().First(static frame => frame.Source is LinkedOle);
        frame.ChangeToLink(new Uri("file:///C:/edited.xlsx"), updateAutomatically: false);

        var written = WrittenPpt.Write(presentation);

        string?[] targets = [.. written.Presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<EmbeddedObjectShape>().Select(static frame => (frame.Source as LinkedOle)?.Target.OriginalString)];
        Assert.AreEqual(1, targets.Count(static target => target?.EndsWith("edited.xlsx", StringComparison.Ordinal) == true), string.Join(", ", targets));
        written.Presentation.Dispose();
    }

    [TestMethod]
    [Requirement("FR-PPT-361")]
    public void Save_DirectionOfATransitionWithoutOne_IsThatOfTheFile()
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus("ppt-transitions");
        using Presentation presentation = PptCorpus.Load("ppt-transitions");
        byte[] expected = Directions(source);
        int random = Array.FindIndex(expected, static direction => direction != 0);
        Assert.IsGreaterThanOrEqualTo(0, random);

        using Presentation same = SaveAndRead(presentation, out byte[] kept);
        CollectionAssert.AreEqual(expected, kept);

        presentation.Slides[random].GetOrCreateTransition().Set(TransitionKind.Fade);
        using Presentation changed = SaveAndRead(presentation, out byte[] other);
        expected[random] = 0;
        CollectionAssert.AreEqual(expected, other);
    }

    [TestMethod]
    [Requirement("FR-PPT-330")]
    public void Save_SoftnessOfAShadow_StaysInItsTable()
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus("ppt-shape-formats");
        using Presentation presentation = PptCorpus.Load("ppt-shape-formats");
        Assert.IsGreaterThan(0, SoftnessCount(source, RecordType.OfficeArtFOPT));

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(SoftnessCount(source, RecordType.OfficeArtFOPT), SoftnessCount(written.Records, RecordType.OfficeArtFOPT));
        Assert.AreEqual(SoftnessCount(source, RecordType.OfficeArtTertiaryFOPT), SoftnessCount(written.Records, RecordType.OfficeArtTertiaryFOPT));
        written.Presentation.Dispose();
    }

    private static Presentation SaveAndRead(Presentation presentation, out byte[] directions)
    {
        var written = WrittenPpt.Write(presentation);
        directions = Directions(written.Records);
        return written.Presentation;
    }

    // The effectDirection of the slides, in the order of the file.
    private static byte[] Directions(IEnumerable<WrittenRecord> records)
    {
        return [.. records.Where(static record => record.Type == RecordType.Slide).Select(static slide => slide.All.FirstOrDefault(static record => record.Type == RecordType.SlideShowSlideInfoAtom)?.Body[8] ?? 0)];
    }

    private static uint[] PersistFlags(IEnumerable<WrittenRecord> records)
    {
        return [.. records.SelectMany(static record => record.All).Where(static record => record.Type == RecordType.SlidePersistAtom).Select(static record => record.Number(4) & 4)];
    }

    private static int SoftnessCount(IEnumerable<WrittenRecord> records, RecordType table)
    {
        const int Softness = 0x021C;
        return records.SelectMany(static record => record.All).Where(record => record.Type == table)
            .Sum(static record => Enumerable.Range(0, record.Instance).Count(i => (System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(record.Body.AsSpan(i * 6)) & 0x3FFF) == Softness));
    }

    private static bool HasLaterRecords(WrittenPpt written)
    {
        return written.Records.SelectMany(static record => record.All).Any(static record => record.Type is RecordType.RoundTripTheme12Atom or RecordType.RoundTripContentMasterInfo12Atom);
    }

    private static byte[] BodyOf(IEnumerable<WrittenRecord> records, RecordType type)
    {
        return records.SelectMany(static record => record.All).First(record => record.Type == type).Body;
    }

    private static uint[] Indexes(Presentation presentation, string author)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Comments).Where(comment => comment.Author.Name == author).Select(static comment => comment.LegacyIdx!.Value)];
    }

    private static string[] Texts(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<VectorShape>().Select(static shape => shape.TextBody?.GetPlainText() ?? string.Empty)];
    }
}
