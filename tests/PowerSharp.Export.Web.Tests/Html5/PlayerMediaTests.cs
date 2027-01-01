// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Sounds, videos and links in a show: they lie over the picture of a slide, and still belong to its shapes.</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class PlayerMediaTests
{
    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    private static VideoShape AddVideo(Presentation deck)
    {
        ImageReference poster = HtmlDeck.AddImage(deck, HtmlDeck.Png(8, 4));
        return deck.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, HtmlDeck.Box(300, 200, 200, 100), "video/mp4", poster);
    }

    // What PowerPoint writes for every video and sound: a click on it starts and stops it.
    [TestMethod]
    [Requirement("FR-WEB-090")]
    [Requirement("FR-WEB-166")]
    public void AVideoThatStartsAtAClickOnItself_HasNothingOverItsControls()
    {
        using Presentation deck = Html5Deck.Create(1);
        VideoShape video = AddVideo(deck);
        EffectPresetKey toggle = EffectPresets.Resolve(AnimationPreset.MediaPause);
        _ = deck.Slides[0].GetOrCreateTiming().AddInteractiveSequence(video).AddEffect(video, toggle, EffectTrigger.OnClick);

        string page = Html5Deck.Export(deck);

        Assert.DoesNotContain("class=\"ps-trigger\"", page);
        Assert.IsEmpty(Html5Deck.ReadData(page)["slides"]![0]!["triggers"]!.AsArray());
    }

    [TestMethod]
    [Requirement("FR-WEB-166")]
    [Requirement("FR-WEB-177")]
    public void ATriggerOfAVideo_HasItsCommand()
    {
        using Presentation deck = Html5Deck.Create(1);
        VideoShape video = AddVideo(deck);
        InteractiveSequence sequence = deck.Slides[0].GetOrCreateTiming().AddInteractiveSequence(deck.Slides[0].Shapes.Shapes[0]);
        _ = sequence.AddEffect(video, EffectPresets.Resolve(AnimationPreset.MediaPlay), EffectTrigger.OnClick, new EffectOptions { Delay = TimeSpan.FromMilliseconds(250) });

        string page = Html5Deck.Export(deck);

        JsonNode effect = Html5Deck.ReadData(page)["slides"]![0]!["triggers"]![0]!["effects"]!.AsArray().Single()!;
        Assert.Contains("class=\"ps-trigger\"", page);
        Assert.AreEqual("play", effect["command"]!.GetValue<string>());
        Assert.AreEqual("a1-" + video.Id.ToString(CultureInfo.InvariantCulture), effect["target"]!.GetValue<string>());
        Assert.AreEqual(250d, effect["delayMs"]!.GetValue<double>(), 1.5);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-161")]
    [Requirement("FR-WEB-164")]
    public async Task AVideo_ComesWithItsPicture()
    {
        using Presentation deck = Html5Deck.Create(1);
        VideoShape video = AddVideo(deck);
        _ = deck.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(video, Html5Deck.FlyIn, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) });
        const string Look = """
            (() => {
                const video = document.querySelector('video');
                const edges = element => { const r = element.getBoundingClientRect(); return [r.left, r.top, r.right, r.bottom]; };
                const drawn = edges(document.querySelector('svg [data-layer]'));
                return getComputedStyle(video).visibility + ' ' + (edges(video).every((value, i) => Math.abs(value - drawn[i]) < 2) ? 'together' : edges(video) + ' / ' + drawn);
            })()
            """;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, width: 700);

        Assert.AreEqual("hidden together", await page.EvalAsync(Look, Ct));
        string end = await page.EvalAsync("document.querySelector('video').getBoundingClientRect().top", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        await page.TickAsync(200, Ct);
        Assert.AreEqual("visible together", await page.EvalAsync(Look, Ct));
        Assert.AreNotEqual(end, await page.EvalAsync("document.querySelector('video').getBoundingClientRect().top", Ct));
        await page.TickAsync(400, Ct);
        Assert.AreEqual("visible together", await page.EvalAsync(Look, Ct));
        Assert.AreEqual(end, await page.EvalAsync("document.querySelector('video').getBoundingClientRect().top", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-161")]
    [Requirement("FR-WEB-171")]
    public async Task ALinkThatIsNotThereYet_TakesNoClick()
    {
        using Presentation deck = Html5Deck.Create(1, 1, 1);
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.LastSlide;
        Html5Deck.Add(deck, 0, 0, Html5Deck.Appear);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);

        await page.ClickAsync(".ps-link", Ct);
        Assert.AreEqual("#slide=1&step=1", await page.EvalAsync("location.hash", Ct));
        await page.TickAsync(600, Ct);
        await page.ClickAsync(".ps-link", Ct);
        Assert.AreEqual("#slide=3&step=0", await page.EvalAsync("location.hash", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-171")]
    public async Task AFocusedLinkThatDisappears_LeavesTheKeysToTheShow()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.LastSlide;
        Html5Deck.Add(deck, 0, 0, EffectPresets.Resolve(AnimationPreset.Appear, effectClass: EffectClass.Exit));
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);

        _ = await page.EvalAsync("document.querySelector('.ps-link').focus();''", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        await page.TickAsync(600, Ct);

        Assert.AreEqual("#slide=1&step=1 hidden ps-show", await page.EvalAsync("location.hash+' '+getComputedStyle(document.querySelector('.ps-link')).visibility+' '+document.activeElement.className", Ct));
        await page.KeyAsync("Enter", Ct);
        Assert.AreEqual("#slide=2&step=0", await page.EvalAsync("location.hash", Ct));
    }

    [TestMethod]
    [Requirement("FR-WEB-179")]
    public void WithoutAScript_OnlyTheDrawingHasLengthsOfTheDrawing()
    {
        using Presentation deck = Html5Deck.Create(1);
        VideoShape video = AddVideo(deck);
        _ = deck.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(video, EffectPresets.Resolve(AnimationPreset.MotionRight), EffectTrigger.OnClick);

        string page = Html5Deck.Export(deck);

        string layer = "[data-layer=\"a1-" + video.Id.ToString(CultureInfo.InvariantCulture) + "\"]";
        Assert.Contains(".ps-visual " + layer + "{transform:", page);
        Assert.IsTrue(Regex.IsMatch(page, "<video[^>]*" + Regex.Escape(layer[1..^1])), "The player names the layer of its shape.");
    }
}
