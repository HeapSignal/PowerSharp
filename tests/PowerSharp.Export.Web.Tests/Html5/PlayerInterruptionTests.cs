// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Export.Web.Notes;
using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>What the player does when the viewer comes in between: while something moves, while the show stands still, and in a page that nobody sees.</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class PlayerInterruptionTests
{
    private const string Place = "location.hash.slice(1)";
    private const string PlayButton = "document.querySelector('[data-do=play]').ariaLabel";
    private const string ListenToMedia = """
        window.calls = [];
        for (const name of ['play', 'pause']) {
            HTMLMediaElement.prototype[name] = function () { if (name === 'play' || this.runs) { calls.push(name); } this.runs = name === 'play'; return Promise.resolve(); };
        }
        Object.defineProperty(HTMLMediaElement.prototype, 'paused', { get() { return !this.runs; } });
        """;

    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    private static string Opacity(Presentation deck, int slide, int shape)
    {
        string layer = string.Create(CultureInfo.InvariantCulture, $"a{slide + 1}-{deck.Slides[slide].Shapes.Shapes[shape].Id}");
        return "(()=>{const s=getComputedStyle(document.querySelector('[data-layer=\"" + layer + "\"]'));return s.visibility==='hidden'?'hidden':String(Math.round(s.opacity*100)/100);})()";
    }

    private static string Hide(bool isHidden)
    {
        return "Object.defineProperty(document,'hidden',{value:" + (isHidden ? "true" : "false") + ",configurable:true});document.dispatchEvent(new Event('visibilitychange'));''";
    }

    private static void AddSound(Presentation deck, int slide, EffectTrigger trigger, double delay = 0)
    {
        Shape sound = deck.Slides[slide].Shapes.Shapes.AddAudio(new byte[] { 1 }, HtmlDeck.Box(100, 300, 20, 20), "audio/mpeg");
        _ = deck.Slides[slide].GetOrCreateTiming().MainSequence.AddEffect(
            sound, EffectPresets.Resolve(AnimationPreset.MediaPlay), trigger, new EffectOptions { Delay = TimeSpan.FromMilliseconds(delay) });
    }

    private static InteractiveSequence AddTrigger(Presentation deck, params (EffectPresetKey Preset, double Ms)[] effects)
    {
        InteractiveSequence sequence = deck.Slides[0].GetOrCreateTiming().AddInteractiveSequence(deck.Slides[0].Shapes.Shapes[0]);
        foreach ((EffectPresetKey preset, double ms) in effects)
        {
            _ = sequence.AddEffect(deck.Slides[0].Shapes.Shapes[1], preset, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromMilliseconds(ms) });
        }

        return sequence;
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-175")]
    [Requirement("FR-WEB-180")]
    [DataRow("link")]
    [DataRow("End")]
    [DataRow("restart")]
    public async Task AShowThatStandsStill_GoesOnWhereTheViewerGoes(string way)
    {
        using Presentation deck = Html5Deck.Create(2, 2);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.FadeIn, EffectTrigger.AfterPrevious);
        _ = Html5Deck.Add(deck, 1, 1, Html5Deck.FadeIn, EffectTrigger.AfterPrevious);
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(deck.Slides[1]);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Fade);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        await page.TickAsync(100, Ct);
        await page.ClickAsync("[data-do=play]", Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("0.2 Play", await page.EvalAsync(Opacity(deck, 0, 1) + "+' '+" + PlayButton, Ct));

        int slide = way == "restart" ? 0 : 1;
        await (way switch { "link" => page.ClickAsync("a[href='#slide-2']", Ct), "End" => page.KeyAsync("End", Ct), _ => page.ClickAsync("[data-do=restart]", Ct) });
        await page.TickAsync(3000, Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("1 0", await page.EvalAsync(Opacity(deck, slide, 1) + "+' '+document.querySelectorAll('.ps-leaving').length", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-166")]
    [Requirement("FR-WEB-175")]
    public async Task ATriggerOfAShowThatStandsStill_Works()
    {
        using Presentation deck = Html5Deck.Create(3);
        _ = AddTrigger(deck, (Html5Deck.FadeIn, 500));
        _ = Html5Deck.Add(deck, 0, 2, Html5Deck.FadeIn, EffectTrigger.AfterPrevious);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        await page.TickAsync(100, Ct);
        await page.ClickAsync("[data-do=play]", Ct);

        await page.ClickAsync(".ps-trigger", Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("1 1", await page.EvalAsync(Opacity(deck, 0, 1) + "+' '+" + Opacity(deck, 0, 2), Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-166")]
    public async Task ATrigger_WorksAgainAfterAStepBack()
    {
        using Presentation deck = Html5Deck.Create(3);
        _ = AddTrigger(deck, (Html5Deck.FadeIn, 500), (Html5Deck.FadeOut, 500));
        _ = Html5Deck.Add(deck, 0, 2, Html5Deck.Appear);
        string second = Opacity(deck, 0, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        await page.ClickAsync(".ps-trigger", Ct);
        await page.TickAsync(500, Ct);
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("1", await page.EvalAsync(second, Ct));

        // Back takes away what the trigger brought, so it has to bring it again.
        await page.KeyAsync("ArrowLeft", Ct);
        Assert.AreEqual("hidden", await page.EvalAsync(second, Ct));
        await page.ClickAsync(".ps-trigger", Ct);
        await page.TickAsync(500, Ct);
        Assert.AreEqual("1", await page.EvalAsync(second, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-166")]
    public async Task ASecondClickOnATrigger_IsNotTakenBackByTheFirst()
    {
        using Presentation deck = Html5Deck.Create(2);
        _ = AddTrigger(deck, (Html5Deck.FadeIn, 1000), (Html5Deck.FadeOut, 500));
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        await page.ClickAsync(".ps-trigger", Ct);
        await page.TickAsync(100, Ct);
        await page.ClickAsync(".ps-trigger", Ct);
        await page.TickAsync(2000, Ct);
        Assert.AreEqual("hidden", await page.EvalAsync(Opacity(deck, 0, 1), Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-177")]
    public async Task ASlideThatIsLeftWhileItComes_PlaysNothing()
    {
        using Presentation deck = Html5Deck.Create(0, 1, 0);
        AddSound(deck, 1, EffectTrigger.AfterPrevious, 500);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Fade);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, before: ListenToMedia);
        await page.KeyAsync("ArrowRight", Ct);
        await page.TickAsync(100, Ct);
        await page.KeyAsync("End", Ct);
        await page.TickAsync(3000, Ct);
        Assert.AreEqual("slide=3&step=0 false", await page.EvalAsync(Place + "+' '+[...document.querySelectorAll('audio')].some(a=>a.runs)", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-175")]
    [Requirement("FR-WEB-177")]
    public async Task ASound_StandsStillWithTheShow()
    {
        using Presentation deck = Html5Deck.Create(1);
        AddSound(deck, 0, EffectTrigger.AfterPrevious, 500);
        Html5Deck.Add(deck, 0, 0, Html5Deck.Spin, EffectTrigger.WithPrevious, 1000).Timing.Repeat = EffectRepeat.UntilNextClick;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, before: ListenToMedia);
        await page.TickAsync(100, Ct);

        // It has not begun yet, and does not begin meanwhile.
        await page.ClickAsync("[data-do=play]", Ct);
        await page.TickAsync(2000, Ct);
        Assert.AreEqual(string.Empty, await page.EvalAsync("calls.join()", Ct));
        await page.ClickAsync("[data-do=play]", Ct);
        await page.TickAsync(500, Ct);
        Assert.AreEqual("play", await page.EvalAsync("calls.join()", Ct));

        // It has begun, and goes on later.
        await page.ClickAsync("[data-do=play]", Ct);
        Assert.AreEqual("play,pause", await page.EvalAsync("calls.join()", Ct));
        await page.ClickAsync("[data-do=play]", Ct);
        Assert.AreEqual("play,pause,play", await page.EvalAsync("calls.join()", Ct));
        _ = await page.EvalAsync(Hide(true), Ct);
        Assert.AreEqual("play,pause,play,pause", await page.EvalAsync("calls.join()", Ct));
        _ = await page.EvalAsync(Hide(false), Ct);
        Assert.AreEqual("play,pause,play,pause,play", await page.EvalAsync("calls.join()", Ct));
    }

    // The content is no sound, so the browser refuses the address with times, as Safari does with every one in a data URL.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-095")]
    [Requirement("FR-WEB-177")]
    public async Task ATrimmedSound_KeepsToItsPart()
    {
        const string ListenToTimes = """
            Object.defineProperty(HTMLMediaElement.prototype, 'currentTime', { get() { return this.at || 0; }, set(value) { this.at = value; calls.push(value); } });
            window.move = (at, name) => { const sound = document.querySelector('audio'); sound.at = at; sound.dispatchEvent(new Event(name)); return calls.splice(0).join(); };
            """;
        using Presentation deck = Html5Deck.Create(1);
        AddSound(deck, 0, EffectTrigger.OnClick);
        deck.Slides[0].Shapes.Shapes.OfType<MediaShape>().Single().Trim = new MediaTrim(TimeSpan.FromSeconds(1.5), TimeSpan.Zero);
        string markup = Html5Deck.Export(deck).Replace("#t=1.5\"", "#t=1.5,4\"", StringComparison.Ordinal);
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct, before: ListenToMedia + ListenToTimes);

        string source = await page.EvalAsync("new Promise(done=>{const look=()=>{const s=document.querySelector('audio source').getAttribute('src');s.includes('#')?setTimeout(look,10):done(s);};look();})", Ct);
        await page.KeyAsync("ArrowRight", Ct);

        Assert.AreEqual("data:audio/mpeg;base64,AQ==", source);
        Assert.AreEqual("1.5,play", await page.EvalAsync("calls.splice(0).join()", Ct));
        Assert.AreEqual(string.Empty, await page.EvalAsync("move(3,'timeupdate')", Ct));
        Assert.AreEqual("1.5", await page.EvalAsync("move(0.5,'timeupdate')", Ct));
        Assert.AreEqual("pause", await page.EvalAsync("move(4.1,'timeupdate')", Ct));
        Assert.AreEqual("1.5", await page.EvalAsync("move(4.1,'play')", Ct));
        Assert.AreEqual(string.Empty, await page.EvalAsync("move(2,'play')", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-169")]
    public async Task TextThatIsMarked_DoesNotMoveTheShow()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        ((VectorShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.SetText("Copy this text");
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        string[] box = (await page.EvalAsync("(()=>{const r=document.querySelector('.ps-current svg text').getBoundingClientRect();return [r.left,r.right,(r.top+r.bottom)/2].map(Math.round).join()})()", Ct)).Split(',');
        (int left, int right, int y) = (int.Parse(box[0], CultureInfo.InvariantCulture), int.Parse(box[1], CultureInfo.InvariantCulture), int.Parse(box[2], CultureInfo.InvariantCulture));

        await MouseAsync("mousePressed", left + 1);
        await MouseAsync("mouseMoved", (left + right) / 2);
        await MouseAsync("mouseMoved", right - 1);
        await MouseAsync("mouseReleased", right - 1);

        Assert.AreNotEqual(string.Empty, await page.EvalAsync("String(getSelection())", Ct));
        Assert.AreEqual("slide=1&step=0", await page.EvalAsync(Place, Ct));
        await page.ClickAsync(left + 1, y, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));

        Task MouseAsync(string type, int x)
        {
            return page.SendAsync("Input.dispatchMouseEvent", new() { ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["buttons"] = 1, ["clickCount"] = 1 }, Ct);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-177")]
    public async Task ASoundOfAStep_EndsWhenTheStepIsTakenBack()
    {
        using Presentation deck = Html5Deck.Create(1);
        AddSound(deck, 0, EffectTrigger.OnClick);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, before: ListenToMedia);
        await page.KeyAsync("ArrowRight", Ct);
        await page.KeyAsync("ArrowLeft", Ct);
        Assert.AreEqual("slide=1&step=0 play,pause", await page.EvalAsync(Place + "+' '+calls.join()", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-175")]
    public async Task AShowThatIsOpenedInTheBackground_WaitsForTheViewer()
    {
        using Presentation deck = Html5Deck.Create(2, 1);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.FadeIn, EffectTrigger.AfterPrevious, 400);
        deck.Slides[0].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(1);
        await using BrowserPage page = await BrowserPage.OpenAsync(
            Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { AutoPlay = true } }), Ct, before: "Object.defineProperty(document,'hidden',{value:true,configurable:true});");
        await page.TickAsync(5000, Ct);
        Assert.AreEqual("slide=1&step=0 hidden", await page.EvalAsync(Place + "+' '+(" + Opacity(deck, 0, 1) + "==='0'?'hidden':" + Opacity(deck, 0, 1) + ")", Ct));
        _ = await page.EvalAsync(Hide(false), Ct);
        await page.TickAsync(200, Ct);
        Assert.AreEqual("0.5", await page.EvalAsync(Opacity(deck, 0, 1), Ct));
        await page.TickAsync(900, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-170")]
    public async Task Play_AtTheEnd_StartsAgain()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(1);
        deck.Slides[1].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { AutoPlay = true } }), Ct);
        await page.TickAsync(1100, Ct);
        await page.TickAsync(1100, Ct);
        Assert.AreEqual("slide=2&step=0 Play", await page.EvalAsync(Place + "+' '+" + PlayButton, Ct));
        await page.ClickAsync("[data-do=play]", Ct);
        Assert.AreEqual("slide=1&step=0 Pause", await page.EvalAsync(Place + "+' '+" + PlayButton, Ct));
        await page.TickAsync(1100, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-170")]
    public async Task ASlideWithoutATime_OffersPlayAndNotPause()
    {
        using Presentation deck = Html5Deck.Create(1, 1, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { AutoPlay = true } }), Ct);
        Assert.AreEqual("slide=1&step=0 Play", await page.EvalAsync(Place + "+' '+" + PlayButton, Ct));
        await page.ClickAsync("[data-do=play]", Ct);
        await page.ClickAsync("[data-do=play]", Ct);
        Assert.AreEqual("slide=3&step=0 Play", await page.EvalAsync(Place + "+' '+" + PlayButton, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-171")]
    [Requirement("FR-WEB-182")]
    public async Task ThePanel_KeepsTheKeysWhenItCloses()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].EnsureNotes().Text = "First";
        string markup = Html5Deck.Export(deck, new Html5ExportOptions { Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.None, true) });
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct);
        await page.KeyAsync("s", Ct);
        _ = await page.EvalAsync("document.querySelector('.ps-panel').focus();''", Ct);
        await page.KeyAsync("s", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));

        // Something in the notes has the focus when the slide goes and takes its notes along.
        await page.KeyAsync("ArrowLeft", Ct);
        await page.KeyAsync("s", Ct);
        _ = await page.EvalAsync("(e=>{e.tabIndex=0;e.focus();})(document.querySelector('.ps-panel .ps-notes'));document.querySelector('[data-do=next]').click();''", Ct);
        Assert.AreEqual("ps-panel", await page.EvalAsync("document.activeElement.className", Ct));
    }

    // A page inside another one that may not fill the screen. The button would do nothing there.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-170")]
    public async Task InAFrameThatMayNotFillTheScreen_NoButtonOffersIt()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        string outer = "<!DOCTYPE html><title>Outer</title><iframe style=\"width:800px;height:450px\" allow=\"fullscreen 'none'\" srcdoc=\"" + WebUtility.HtmlEncode(Html5Deck.Export(deck)) + "\"></iframe>";
        await using BrowserPage page = await BrowserPage.OpenAsync(outer, Ct);
        const string Inner = "frames[0].document.";
        Assert.AreEqual("0", await page.EvalAsync(Inner + "querySelector('[data-do=full]').offsetWidth", Ct));
        _ = await page.EvalAsync(Inner + "querySelector('[data-do=next]').click();''", Ct);
        Assert.AreEqual("2 / 2 BODY", await page.EvalAsync(Inner + "querySelector('.ps-counter').textContent+' '+document.activeElement.tagName", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-176")]
    [DataRow("slide=2")]
    [DataRow("slide=99")]
    [DataRow("other")]
    public async Task TheAddress_IsThePlaceAgainAfterAnotherOneWasWritten(string hash)
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, hash: "#slide=2&step=0");
        _ = await page.EvalAsync("new Promise(done=>{addEventListener('hashchange',()=>setTimeout(done));location.hash='" + hash + "';})", Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }
}
