// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using CustomDataNode = PowerSharp.AppData;

namespace PowerSharp.Tests.AppData;

/// <summary>
/// Tests of the customer data of the presentation and of every page kind: existence, ownership, the ordered references to custom XML
/// parts, shared references, and the release of references when a part is removed (T07.05.07, FR-DOM-203, FR-DOM-204, FR-DOM-206,
/// INV-DOM-8, SR-DOM-072).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-203")]
[Requirement("FR-DOM-204")]
[Requirement("FR-DOM-206")]
public sealed class AppDataTests
{
    private static readonly Guid s_seed = new("2d9f6b31-84c0-4e57-a713-5b08c4e1d9a2");

    private static readonly PageKind[] s_allKinds =
        [PageKind.Slide, PageKind.Layout, PageKind.Master, PageKind.NotesPage, PageKind.NotesMaster, PageKind.HandoutMaster];

    private const string PartA = "<a xmlns=\"urn:test:a\"/>";
    private const string PartB = "<b xmlns=\"urn:test:b\"/>";
    private const string PartC = "<c xmlns=\"urn:test:c\"/>";

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // One page of each of the six kinds, created for the presentation as its readers and collections create them.
    private static SlideBase[] AllPageKinds(Presentation presentation)
    {
        return
        [
            new Slide(presentation),
            new SlideLayout(presentation),
            new SlideMaster(presentation),
            new NotesPage(presentation),
            new NotesMaster(presentation),
            new HandoutMaster(presentation),
        ];
    }

    private static string[] XmlOf(CustomDataNode data)
    {
        return [.. data.Parts.Select(static p => p.GetXml())];
    }

    private static void AssertXml(CustomDataNode data, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, XmlOf(data));
    }

    // ---- Existence and ownership ----

    [TestMethod]
    public void Presentation_HasCustomDataThatIsTheSameInstanceAndStartsEmpty()
    {
        Presentation presentation = NewPresentation();

        CustomDataNode data = presentation.AppData;

        Assert.IsNotNull(data);
        Assert.AreSame(data, presentation.AppData);
        Assert.IsEmpty(data.Parts);
        Assert.IsEmpty(data.Tags);
        Assert.IsTrue(data.IsEmpty);
        Assert.IsNull(data.Parent);
        Assert.AreSame(presentation, data.Presentation);
        Assert.AreSame(data, presentation.ExistingCustomData);
    }

    [TestMethod]
    public void Presentation_CustomData_IsNotCreatedUntilRead_AndCreatingItIsNotAMutation()
    {
        Presentation presentation = NewPresentation();
        long version = presentation.Version;

        Assert.IsNull(presentation.ExistingCustomData);
        CustomDataNode data = presentation.AppData;

        Assert.AreEqual(version, presentation.Version);
        Assert.AreSame(data, presentation.ExistingCustomData);
    }

    [TestMethod]
    public void EveryPageKind_HasItsOwnCustomDataOwnedByThePageAndCreatedOnFirstUse()
    {
        Presentation presentation = NewPresentation();

        SlideBase[] pages = AllPageKinds(presentation);

        Assert.HasCount(6, pages);
        var seen = new HashSet<CustomDataNode>();
        foreach (SlideBase page in pages)
        {
            Assert.IsNull(page.ExistingCustomData, page.Kind.ToString());
            CustomDataNode data = page.AppData;

            Assert.IsNotNull(data, page.Kind.ToString());
            Assert.AreSame(data, page.AppData, page.Kind.ToString());
            Assert.AreSame(data, page.ExistingCustomData, page.Kind.ToString());
            Assert.AreSame(page, data.Parent, page.Kind.ToString());
            Assert.AreSame(data, data.Tags.Parent, page.Kind.ToString());
            Assert.IsTrue(seen.Add(data), page.Kind.ToString());
            Assert.AreNotSame(presentation.AppData, data, page.Kind.ToString());
        }

        CollectionAssert.AreEquivalent(
            s_allKinds,
            pages.Select(static p => p.Kind).ToArray());
    }

    [TestMethod]
    public void PageCustomData_OfAnAttachedSlide_BelongsToThePresentationAndRecordsChanges()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        long version = presentation.Version;

        slide.AppData.Tags["Review"] = "done";

        Assert.AreSame(presentation, slide.AppData.Presentation);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void PageCustomData_OfADetachedPage_StillWorksAndDoesNotChangeThePresentation()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);
        long version = presentation.Version;

        slide.AppData.Tags["Review"] = "done";
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);
        slide.AppData.AddPart(part);

        Assert.AreEqual("done", slide.AppData.Tags["review"]);
        Assert.AreSame(part, slide.AppData.Parts[0]);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void TagsOfDifferentOwners_AreIndependent()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);

        presentation.AppData.Tags["Shared"] = "deck";
        slide.AppData.Tags["Shared"] = "slide";
        slide.AppData.Tags["OnlySlide"] = "1";

        Assert.AreEqual("deck", presentation.AppData.Tags["Shared"]);
        Assert.AreEqual("slide", slide.AppData.Tags["Shared"]);
        Assert.HasCount(1, presentation.AppData.Tags);
        Assert.HasCount(2, slide.AppData.Tags);
    }

    // ---- Part references ----

    [TestMethod]
    public void AddPart_KeepsTheOrderOfReferencesNotTheOrderOfThePartsInThePresentation()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlItem b = presentation.CustomXmlParts.Add(PartB);
        CustomXmlItem c = presentation.CustomXmlParts.Add(PartC);
        CustomDataNode data = presentation.AppData;

        data.AddPart(c);
        data.AddPart(a);

        Assert.HasCount(2, data.Parts);
        Assert.AreSame(c, data.Parts[0]);
        Assert.AreSame(a, data.Parts[1]);
        Assert.IsFalse(data.IsEmpty);
        Assert.AreEqual(1, a.ReferenceCount);
        Assert.AreEqual(0, b.ReferenceCount);
        Assert.HasCount(3, presentation.CustomXmlParts);
    }

    [TestMethod]
    public void AddPart_OfAPartTheListAlreadyReferencesChangesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem a = presentation.CustomXmlParts.Add(PartA);
        presentation.AppData.AddPart(a);
        long version = presentation.Version;

        presentation.AppData.AddPart(a);

        Assert.HasCount(1, presentation.AppData.Parts);
        Assert.AreEqual(1, a.ReferenceCount);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void AddPart_RecordsOneMutation_AndRemovePartRecordsOne()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem a = presentation.CustomXmlParts.Add(PartA);
        long version = presentation.Version;

        presentation.AppData.AddPart(a);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(presentation.AppData.RemovePart(a));
        Assert.AreEqual(version + 2, presentation.Version);
        Assert.IsFalse(presentation.AppData.RemovePart(a));
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void AddPart_RejectsNullAPartThatWasRemovedAndAPartOfAnotherPresentation()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        CustomXmlItem removed = presentation.CustomXmlParts.Add(PartA);
        removed.Remove();
        CustomXmlItem foreign = other.CustomXmlParts.Add(PartB);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.AppData.AddPart(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.AppData.AddPart(removed));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.AppData.AddPart(foreign));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new Slide(presentation).AppData.AddPart(foreign));

        Assert.IsEmpty(presentation.AppData.Parts);
        Assert.AreEqual(0, foreign.ReferenceCount);
        Assert.AreEqual(0, removed.ReferenceCount);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void RemovePart_DropsOnlyThisReferenceAndTheSharedPartStaysForTheOthers()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem shared = presentation.CustomXmlParts.Add(PartA);
        var first = new Slide(presentation);
        var second = new Slide(presentation);
        presentation.AppData.AddPart(shared);
        first.AppData.AddPart(shared);
        second.AppData.AddPart(shared);
        Assert.AreEqual(3, shared.ReferenceCount);

        Assert.IsTrue(first.AppData.RemovePart(shared));

        Assert.AreEqual(2, shared.ReferenceCount);
        Assert.IsEmpty(first.AppData.Parts);
        Assert.AreSame(shared, second.AppData.Parts[0]);
        Assert.AreSame(shared, presentation.AppData.Parts[0]);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreSame(shared, presentation.CustomXmlParts[0]);
    }

    [TestMethod]
    public void RemovePart_OfTheLastReference_LeavesThePartInThePresentation()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);
        presentation.AppData.AddPart(part);

        Assert.IsTrue(presentation.AppData.RemovePart(part));

        Assert.AreEqual(0, part.ReferenceCount);
        Assert.IsEmpty(presentation.AppData.Parts);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreSame(presentation, part.Presentation);
    }

    [TestMethod]
    public void RemovePart_KeepsTheOrderOfTheOtherReferences()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlItem b = presentation.CustomXmlParts.Add(PartB);
        CustomXmlItem c = presentation.CustomXmlParts.Add(PartC);
        presentation.AppData.AddPart(a);
        presentation.AppData.AddPart(b);
        presentation.AppData.AddPart(c);

        _ = presentation.AppData.RemovePart(b);
        presentation.AppData.AddPart(b);

        AssertXml(presentation.AppData, PartA, PartC, PartB);
    }

    [TestMethod]
    public void RemovePart_OfAPartTheListNeverReferencedReturnsFalseAndNullThrows()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);

        Assert.IsFalse(presentation.AppData.RemovePart(part));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.AppData.RemovePart(null!));
        Assert.HasCount(1, presentation.CustomXmlParts);
    }

    // ---- Removing a part releases every reference ----

    [TestMethod]
    public void RemovingAPart_DropsItFromTheCustomDataOfThePresentationAndEveryPageKind()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem doomed = presentation.CustomXmlParts.Add(PartA);
        CustomXmlItem kept = presentation.CustomXmlParts.Add(PartB);
        SlideBase[] pages = AllPageKinds(presentation);
        presentation.AppData.AddPart(doomed);
        presentation.AppData.AddPart(kept);
        foreach (SlideBase page in pages)
        {
            page.AppData.AddPart(kept);
            page.AppData.AddPart(doomed);
        }

        Assert.AreEqual(7, doomed.ReferenceCount);

        doomed.Remove();

        Assert.AreEqual(0, doomed.ReferenceCount);
        Assert.HasCount(1, presentation.CustomXmlParts);
        AssertXml(presentation.AppData, PartB);
        foreach (SlideBase page in pages)
        {
            AssertXml(page.AppData, PartB);
        }

        Assert.AreEqual(7, kept.ReferenceCount);
    }

    [TestMethod]
    public void RemovingAPartThroughTheCollection_AndClearingTheCollection_ReleaseTheReferencesToo()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlItem b = presentation.CustomXmlParts.Add(PartB);
        var slide = new Slide(presentation);
        slide.AppData.AddPart(a);
        slide.AppData.AddPart(b);
        presentation.AppData.AddPart(b);

        Assert.IsTrue(presentation.CustomXmlParts.Remove(a));
        AssertXml(slide.AppData, PartB);

        presentation.CustomXmlParts.Clear();

        Assert.IsEmpty(slide.AppData.Parts);
        Assert.IsEmpty(presentation.AppData.Parts);
        Assert.AreEqual(0, a.ReferenceCount);
        Assert.AreEqual(0, b.ReferenceCount);
    }

    [TestMethod]
    public void ARemovedPart_CannotBeReferencedAgainButANewPartCan()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);
        presentation.AppData.AddPart(part);
        part.Remove();

        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.AppData.AddPart(part));
        CustomXmlItem replacement = presentation.CustomXmlParts.Add(PartA);
        presentation.AppData.AddPart(replacement);

        Assert.AreSame(replacement, presentation.AppData.Parts[0]);
        Assert.HasCount(1, presentation.AppData.Parts);
    }

    // ---- Empty customer data ----

    [TestMethod]
    public void IsEmpty_IsTrueOnlyWithoutPartsAndWithoutTags()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = presentation.AppData;
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);

        Assert.IsTrue(data.IsEmpty);
        data.Tags["t"] = "v";
        Assert.IsFalse(data.IsEmpty);
        data.Tags.Clear();
        Assert.IsTrue(data.IsEmpty);
        data.AddPart(part);
        Assert.IsFalse(data.IsEmpty);
        _ = data.RemovePart(part);
        Assert.IsTrue(data.IsEmpty);
    }

    [TestMethod]
    public void Parts_IsALiveViewThatShowsLaterChanges()
    {
        Presentation presentation = NewPresentation();
        CustomXmlItem part = presentation.CustomXmlParts.Add(PartA);
        IReadOnlyList<CustomXmlItem> view = presentation.AppData.Parts;

        presentation.AppData.AddPart(part);

        Assert.HasCount(1, view);
        Assert.AreSame(part, view[0]);
    }
}
