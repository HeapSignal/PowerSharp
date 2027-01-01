// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Import;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the show settings and custom show operations (T07.20.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class SlideShowOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Settings_AreAsTheTypedCalls()
    {
        _ = Same(
            """{ "op": "setSlideShowSettings", "mode": "kiosk", "kioskRestartSeconds": 90, "loop": true, "range": { "from": 2, "to": 3 } }""",
            static deck =>
            {
                deck.SlideShow.Mode = SlideShowMode.Kiosk;
                deck.SlideShow.KioskRestart = TimeSpan.FromSeconds(90);
                deck.SlideShow.Loop = true;
                deck.SlideShow.Range = SlideShowRange.FromSlides(2, 3);
            });
        _ = Error("""{ "op": "setSlideShowSettings", "mode": "present", "range": { "from": 1, "to": 9 } }""", "PSA0706", "/range");
        _ = Error("""{ "op": "setSlideShowSettings", "mode": "present", "range": { "customShow": 7 } }""", "PSA0706", "/customShow");
    }

    // The object of the view is the operation without its name (FR-AIX-110).
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(SlideShowMode.Kiosk, 90_500, "slides")]
    [DataRow(SlideShowMode.Kiosk, 0, "show")]
    [DataRow(SlideShowMode.Browsed, null, "all")]
    [DataRow(SlideShowMode.Presenter, null, "slides")]
    public void TheSettingsOfTheView_CanBeSentBack(SlideShowMode mode, int? restart, string range)
    {
        using Presentation source = Deck();
        source.SlideShow.Mode = mode;
        source.SlideShow.KioskRestart = restart is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null;
        source.SlideShow.UseTimings = false;
        source.SlideShow.ShowScrollbar = mode == SlideShowMode.Browsed ? false : null;
        CustomShow show = source.CustomShows.Add("Short", [source.Slides[0]]);
        source.SlideShow.Range = range switch
        {
            "slides" => SlideShowRange.FromSlides(2, 3),
            "show" => SlideShowRange.FromCustomShow(show),
            _ => SlideShowRange.All,
        };
        byte[] package = ImportDecks.Save(source);
        using var deck = Presentation.Load(new MemoryStream(package));
        string read = ShowOf(deck);

        ApplyResult result = Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setSlideShowSettings\", " + read[1..] + " ] }");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, read + ErrorText(result));
        Assert.AreEqual(read, ShowOf(deck));
        CollectionAssert.AreEqual(ImportDecks.Save(Presentation.Load(new MemoryStream(package))), ImportDecks.Save(deck), "Sending back " + read + " changed the deck.");
        Assert.AreEqual(restart, (int?)deck.SlideShow.KioskRestart?.TotalMilliseconds);
    }

    private static string ShowOf(Presentation deck)
    {
        using var view = JsonDocument.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
        return view.RootElement.GetProperty("deck").GetProperty("slideShow").GetRawText();
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CustomShows_AreAddedChangedAndDeleted()
    {
        (Presentation deck, _) = PartOps.Apply("""
            { "op": "addCustomShow", "name": "Short", "slides": [ "@A", "@C", "@A" ] },
            { "op": "addCustomShow", "name": "Other", "slides": [ "@B" ] }
            """);
        using (deck)
        {
            CustomShow show = deck.CustomShows[0];
            CollectionAssert.AreEqual((Slide[])[deck.Slides[0], deck.Slides[2], deck.Slides[0]], show.Slides.ToArray());
            ApplyResult changed = Engine.ApplyJson(deck, Json("{ \"ops\": [ { \"op\": \"updateCustomShow\", \"showId\": " + show.Id + ", \"name\": \"Long\", \"slides\": [ \"@B\" ] }, { \"op\": \"setSlideShowSettings\", \"mode\": \"present\", \"range\": { \"customShow\": " + show.Id + " } }, { \"op\": \"deleteCustomShow\", \"showId\": " + deck.CustomShows[1].Id + " } ] }"));
            Assert.AreEqual(ApplyStatus.Applied, changed.Status, ErrorText(changed));
            Assert.AreEqual("Long", deck.CustomShows.Single().Name);
            Assert.AreSame(show, deck.SlideShow.Range.Show);
        }

        _ = Error("""{ "op": "deleteCustomShow", "showId": 9 }""", "PSA0707", "/showId");
        _ = Error("""{ "op": "updateCustomShow", "showId": 9 }""", "PSA0707", "/showId");
        using Presentation twice = Deck();
        _ = twice.CustomShows.Add("Short", [twice.Slides[0]]);
        ApplyResult refused = Engine.ApplyJson(twice, Json("""{ "ops": [ { "op": "addCustomShow", "name": "SHORT", "slides": [ "@A" ] } ] }"""));
        Assert.AreEqual("PSA0708", refused.Errors.Single().Code);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ViewProperties_SetGridAndGuides()
    {
        (Presentation deck, _) = PartOps.Apply("""{ "op": "setViewProperties", "showComments": false, "gridSpacing": { "x": 76200, "y": 76200 }, "guides": { "view": "slide", "add": [ { "orientation": "vertical", "position": "3in" } ] } }""");
        using (deck)
        {
            Assert.IsFalse(deck.ViewSettings.EffectiveShowComments);
            Assert.AreEqual(Length.FromInches(3), deck.ViewSettings.Slide!.Guides.Single().Position);
        }

        _ = Error("""{ "op": "setViewProperties", "guides": { "view": "slide", "add": [ { "orientation": "horizontal", "position": "99in" } ] } }""", "PSA3806", "/position");
    }
}
