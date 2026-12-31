// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Slides;

/// <summary>The limits of spec 07 section 8.2 that a change through the model has to keep as well as a load.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-020")]
public sealed class ModelListLimitTests
{
    [TestMethod]
    public void Add_ACustomShowPastTheLimit_Throws()
    {
        Presentation deck = Reload(static limits => limits with { MaxCustomShows = 1 });
        _ = deck.CustomShows.Add("one", [deck.Slides[0]]);

        Refuses(LimitIds.MaxCustomShows, () => deck.CustomShows.Add("two", [deck.Slides[0]]));

        Assert.HasCount(1, deck.CustomShows);
    }

    [TestMethod]
    public void Add_ACommentOrAReplyPastTheLimit_Throws()
    {
        Presentation deck = Reload(static limits => limits with { MaxCommentsPerSlide = 2 });
        Commenter author = deck.Commenters.Add("Ann", "A");
        Comment first = deck.Slides[0].Comments.Add(author, "one");
        _ = first.AddReply(author, "two");

        Refuses(LimitIds.MaxCommentsPerSlide, () => deck.Slides[0].Comments.Add(author, "three"));
        Refuses(LimitIds.MaxCommentsPerSlide, () => first.AddReply(author, "three"));

        Assert.AreEqual(2, deck.EnumerateComments().Count());
    }

    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void Load_MoreCommentsThanTheLimit_Throws(CommentStorage storage)
    {
        Presentation deck = Create();
        Commenter author = deck.Commenters.Add("Ann", "A");
        for (int i = 0; i < 3; i++)
        {
            _ = deck.Slides[0].Comments.Add(author, "text", new CommentOptions { Storage = storage });
        }

        byte[] file = ObjectDecks.Save(deck);

        Refuses(LimitIds.MaxCommentsPerSlide, () => _ = Load(file, static limits => limits with { MaxCommentsPerSlide = 2 }).Slides[0].Comments.Count);
    }

    [TestMethod]
    public void Add_ALayoutPastTheLimit_Throws()
    {
        Presentation deck = Reload(static limits => limits with { MaxLayoutsPerMaster = 11 });
        LayoutList layouts = deck.Masters[0].Layouts;

        Refuses(LimitIds.MaxLayoutsPerMaster, () => layouts.Add(SlideLayoutKind.Blank, "more"));
        Refuses(LimitIds.MaxLayoutsPerMaster, () => layouts.AddCopy(layouts[0]));

        Assert.HasCount(11, layouts);
    }

    [TestMethod]
    public void AddCopy_OfAMasterPastTheLimit_Throws()
    {
        Presentation deck = Reload(static limits => limits with { MaxMasters = 1 });

        Refuses(LimitIds.MaxMasters, () => deck.Masters.AddCopy(deck.Masters[0]));

        Assert.HasCount(1, deck.Masters);
    }

    [TestMethod]
    public void Add_TagsPropertiesSectionsAndPartsPastTheLimit_ThrowsInAFileThatHadNone()
    {
        Presentation deck = Reload(static limits => limits with { MaxTagsPerOwner = 1, MaxCustomProperties = 1, MaxSections = 2, MaxCustomXmlParts = 1 });
        deck.AppData.Tags.Add("a", "1");
        deck.Properties.Custom.Set("a", PropertyValue.From(1));
        _ = deck.Sections.Append("a");
        _ = deck.CustomXmlParts.Add("<a/>");

        Refuses(LimitIds.MaxTagsPerOwner, () => deck.AppData.Tags.Add("b", "1"));
        Refuses(LimitIds.MaxCustomProperties, () => deck.Properties.Custom.Set("b", PropertyValue.From(1)));
        Refuses(LimitIds.MaxSections, () => deck.Sections.Append("b"));
        Refuses(LimitIds.MaxCustomXmlParts, () => deck.CustomXmlParts.Add("<b/>"));
    }

    [TestMethod]
    [Requirement("FR-TBL-300")]
    public void ATableThatGrowsPastTheLimitOfTheLoad_Throws()
    {
        Presentation deck = Reload(static limits => limits with { MaxTableRows = 3, MaxTableColumns = 4, MaxTableCells = 10 });
        ShapeList shapes = deck.Slides[0].Shapes.Shapes;
        Table table = shapes.AddTable(3, 3);

        Refuses(LimitIds.MaxTableRows, () => shapes.AddTable(4, 1));
        Refuses(LimitIds.MaxTableRows, () => table.InsertRows(0, 1));
        Refuses(LimitIds.MaxTableCells, () => table.InsertColumns(0, 1));

        Assert.AreEqual((3, 3), (table.Rows.Count, table.Columns.Count));
    }

    private static void Refuses(LimitId id, Action change)
    {
        Assert.AreEqual(id, Assert.ThrowsExactly<ResourceLimitExceededException>(change).LimitId);
    }

    private static Presentation Create()
    {
        var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]);
        return deck;
    }

    private static Presentation Reload(Func<ResourceLimits, ResourceLimits> change)
    {
        return Load(ObjectDecks.Save(Create()), change);
    }

    private static Presentation Load(byte[] file, Func<ResourceLimits, ResourceLimits> change)
    {
        return Presentation.Load(file, new LoadOptions { Limits = change(new ResourceLimits()) });
    }
}
