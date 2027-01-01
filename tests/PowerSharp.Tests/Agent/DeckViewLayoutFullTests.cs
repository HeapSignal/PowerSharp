// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Import;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of the Layout and Full fields of the document model (T07.18.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-400")]
public sealed class DeckViewLayoutFullTests
{
    private static DeckViewNode Describe(Presentation deck, DetailLevel detail)
    {
        return deck.Describe(new DescribeOptions(detail, IncludeHidden: true)).Deck;
    }

    [TestMethod]
    public void Placeholders_NameTheirParentAndRule()
    {
        using Presentation deck = ImportDecks.Create();
        DeckViewObject title = Describe(deck, DetailLevel.Layout)["slides"].AsArray()[0].AsNode()["shapes"].AsArray()[0].AsNode()["placeholder"].AsObject();
        PlaceholderBinding binding = deck.Slides[0].Shapes.Shapes[0].ExplainPlaceholderBinding();

        Assert.AreEqual("title", title["type"].AsString());
        Assert.AreEqual(ElementRef.Of(binding.Parent!), title["parentRef"].AsRef());
        Assert.AreEqual("layout:" + deck.Slides[0].Layout!.Id, title["parentRef"].AsRef().ToString().Split('/')[0]);
        Assert.AreNotEqual("none", title["bindingRule"].AsString());
        Assert.IsFalse(title.TryGetValue("orientation", out _));
        Assert.IsFalse(title.TryGetValue("size", out _));
    }

    [TestMethod]
    public void Masters_HoldTheTreeOfLayouts()
    {
        using Presentation deck = ImportDecks.Create();
        DeckViewNode master = Describe(deck, DetailLevel.Layout)["masters"].AsArray().Single().AsNode();
        DeckViewNode[] layouts = [.. master["layouts"].AsArray().Select(static item => item.AsNode())];

        Assert.AreEqual(ElementRef.Of(deck.Masters[0]), master.Ref);
        CollectionAssert.AreEqual(deck.Masters[0].Layouts.Select(static layout => ElementRef.Of(layout).ToString()).ToArray(), layouts.Select(static layout => layout.Ref.ToString()).ToArray());
        DeckViewNode content = layouts.Single(static layout => layout["type"].AsString() == "obj");
        DeckViewObject body = content["placeholders"].AsArray()[1].AsObject();
        Assert.AreEqual(1, body["index"].AsInteger());
        Assert.IsGreaterThan(0, body["boundsEmu"].AsObject()["cx"].AsInteger());
        Assert.AreEqual("Add content", body["prompt"].AsString());
        Assert.IsFalse(deck.Describe(new DescribeOptions(DetailLevel.Content)).Deck.TryGetField("masters", out _));
        Assert.IsFalse(deck.Describe(new DescribeOptions(DetailLevel.Layout, Scope: [ElementRef.Of(deck.Slides[1])])).Deck.TryGetField("masters", out _), "The scope is one slide.");
    }

    [TestMethod]
    public void HeaderFooter_SaysWhatTheSlideShows()
    {
        using Presentation deck = ImportDecks.Create();
        SlideHeaderFooter state = deck.Slides[0].HeaderFooter;
        state.SetFooterVisible(true);
        state.FooterText = "Confidential";
        state.SetSlideNumberVisible(true);
        state.SetDateTimeVisible(true);
        state.DateTime = DateTimeItem.Fixed("May 2026");
        IReadOnlyList<DeckViewValue> slides = Describe(deck, DetailLevel.Layout)["slides"].AsArray();

        Assert.AreEqual("""{"footer":"Confidential","slideNumber":true,"dateTime":{"text":"May 2026"}}""", slides[0].AsNode()["headerFooter"].ToString());
        Assert.IsFalse(slides[1].AsNode().TryGetField("headerFooter", out _));
    }

    [TestMethod]
    [Requirement("FR-AIX-110")]
    [DataRow("""{"op":"setPresentationSettings","rtl":true,"removePersonalInfoOnSave":true,"autoCompressPictures":false}""", "\"autoCompressPictures\":false")]
    [DataRow("""{"op":"setViewProperties","guides":{"view":"slide","add":[{"orientation":"vertical","position":"3in"}]}}""", "\"slideGuides\":[{\"orientation\":\"vertical\",\"position\":2743200}]")]
    [DataRow("""{"op":"setSlideName","slides":["SLIDE"],"name":"Results"}""", "\"name\":\"Results")]
    [DataRow("""{"op":"setPresentationSettings","notesSize":{"width":"7in","height":"10in"}}""", "\"notesSize\":{\"width\":6400800,\"height\":9144000}")]
    [DataRow("""{"op":"setPresentationSettings","kinsoku":{"language":"ja-JP","invalidLineStartChars":")","invalidLineEndChars":"("}}""", "\"kinsoku\":{\"language\":\"ja-JP\",\"invalidLineStartChars\":\")\",\"invalidLineEndChars\":\"(\"}")]
    [DataRow("""{"op":"setPresentationSettings","print":{"what":"handouts3","colorMode":"grayscale"}}""", "\"what\":\"handouts3\",\"colorMode\":\"grayscale\"")]
    [DataRow("""{"op":"setSlideShowSettings","mode":"browse"}""", "\"mode\":\"browse\"")]
    [DataRow("""{"op":"setPreserve","target":"MASTER","preserve":true}""", "\"preserve\":true")]
    [DataRow("""{"op":"addCustomXmlPart","itemId":"0f0e0d0c-0b0a-0908-0706-050403020100","xml":"<report xmlns=\"urn:example\"/>"}""", "{\"id\":\"0f0e0d0c-0b0a-0908-0706-050403020100\",\"name\":\"urn:example:report\"")]
    [DataRow("""{"op":"addShape","as":"t","parent":"SLIDE","kind":"textBox","text":"a","bounds":{"x":0,"y":0,"width":"1in","height":"1in"}},{"op":"setTextBodyFormat","target":"$t","verticalOverflow":"clip"}""", "\"verticalOverflow\":\"clip\"")]
    public void Full_ShowsWhatAnOperationSets(string operation, string expected)
    {
        using Presentation deck = ImportDecks.Create();
        string slide = "slide:" + deck.Slides[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{\"ops\":[" + operation.Replace("SLIDE", slide, StringComparison.Ordinal).Replace("MASTER", ElementRef.Of(deck.Masters[0]).ToString(), StringComparison.Ordinal) + "]}");
        Assert.IsEmpty(result.Errors, string.Join("; ", result.Errors));

        Assert.Contains(expected, Describe(deck, DetailLevel.Full).ToString()!);
    }

    [TestMethod]
    public void Full_HasTheColorsOfTheShow()
    {
        using Presentation deck = ImportDecks.Create();
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, """{"ops":[{"op":"setSlideShowSettings","mode":"present","penColor":"#FF0000","laserColor":"#00FF00"}]}""");
        Assert.IsEmpty(result.Errors);

        string show = Describe(deck, DetailLevel.Full)["slideShow"].ToString();

        Assert.Contains("\"penColor\":", show);
        Assert.Contains("FF0000", show);
        Assert.Contains("\"laserColor\":", show);
        Assert.Contains("00FF00", show);
    }

    [TestMethod]
    public void Full_HasAuthorsSettingsAndCustomShows()
    {
        using Presentation deck = ImportDecks.Create();
        deck.Slides[1].Hidden = true;
        CustomShow show = deck.CustomShows.Add("Short", [deck.Slides[2], deck.Slides[0]]);
        deck.SlideShow.Loop = true;
        deck.SlideShow.Range = SlideShowRange.FromCustomShow(show);
        deck.Print.FrameSlides = true;
        deck.Properties.Extended.Company = "Example";
        deck.ViewSettings.ShowComments = false;
        DeckViewNode node = Describe(deck, DetailLevel.Full);

        CollectionAssert.AreEqual((string[])["Ada", "Bob"], node["commenters"].AsArray().Select(static author => author.AsObject()["name"].AsString()).ToArray());
        Assert.AreEqual("{\"mode\":\"present\",\"loop\":true,\"range\":{\"customShow\":" + show.Id + "}}", node["slideShow"].ToString());
        Assert.AreEqual("{\"showId\":" + show.Id + ",\"name\":\"Short\",\"slides\":[\"slide:" + deck.Slides[2].Id + "\",\"slide:" + deck.Slides[0].Id + "\"]}", node["customShows"].AsArray().Single().ToString());
        Assert.AreEqual("""{"frameSlides":true}""", node["print"].ToString());
        Assert.AreEqual("Example", node["extendedProperties"].AsObject()["company"].AsString());
        Assert.IsFalse(node["viewSettings"].AsObject()["showComments"].AsBoolean());
        Assert.AreEqual((long)deck.Slides[0].CreationId!.Value, node["slides"].AsArray()[0].AsNode()["creationId"].AsInteger());
        Assert.AreEqual("KIND", node["slides"].AsArray()[0].AsNode()["tags"].AsArray()[0].AsObject()["name"].AsString());
        Assert.IsFalse(Describe(deck, DetailLevel.Style).TryGetField("commenters", out _));
    }

    [TestMethod]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Full)]
    public void PlaceholderFixture_MatchesTheGolden(DetailLevel detail)
    {
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Fixture("placeholder-index-match"));
        Snapshot.Match(Describe(deck, detail).ToString(), detail.ToString().ToLowerInvariant(), ".json");
    }
}
