// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// The table of intents (spec 20 section 12.3, FR-ANI-940, FR-ANI-941). A golden expansion that has to change means that <see cref="AnimationIntents.TableVersion"/> goes up.
/// </summary>
[TestClass]
public sealed class AnimationIntentTests
{
    private const string Fade = "\"effect\":\"fade\",\"class\":\"entrance\"";
    private const string Dim = "\"afterAnimation\":{\"kind\":\"dim\",\"color\":{\"theme\":\"tx1\",\"lumMod\":0.5,\"lumOff\":0.5}}";

    [TestMethod]
    [Requirement("FR-ANI-941")]
    [DataRow(AnimationIntent.RevealBulletsOneByOne, "{\"op\":\"setAnimation\",\"target\":\"@body\"," + Fade + ",\"trigger\":\"onClick\",\"durationMs\":500,\"textBuild\":\"byLevel\",\"level\":1}")]
    [DataRow(AnimationIntent.FocusThenDim, "{\"op\":\"setAnimation\",\"target\":\"@body\"," + Fade + ",\"trigger\":\"onClick\",\"durationMs\":500,\"textBuild\":\"byLevel\",\"level\":1," + Dim + "}")]
    [DataRow(AnimationIntent.IntroduceTitle, "{\"op\":\"setAnimation\",\"target\":\"@title\",\"effect\":\"ascend\",\"class\":\"entrance\",\"trigger\":\"withPrevious\",\"durationMs\":600}")]
    [DataRow(AnimationIntent.BuildChartBySeries, "{\"op\":\"setAnimation\",\"target\":\"@chart\",\"effect\":\"wipe\",\"class\":\"entrance\",\"subtype\":\"bottom\",\"trigger\":\"onClick\",\"durationMs\":500,\"chartBuild\":\"bySeries\",\"chartBackground\":\"withFirst\"}")]
    [DataRow(AnimationIntent.BuildChartByCategory, "{\"op\":\"setAnimation\",\"target\":\"@chart\",\"effect\":\"wipe\",\"class\":\"entrance\",\"subtype\":\"bottom\",\"trigger\":\"onClick\",\"durationMs\":500,\"chartBuild\":\"byCategory\",\"chartBackground\":\"withFirst\"}")]
    [DataRow(AnimationIntent.SequenceSmartArtNodes, "{\"op\":\"setAnimation\",\"target\":\"@graphic\"," + Fade + ",\"trigger\":\"onClick\",\"durationMs\":500,\"smartArtBuild\":\"oneByOne\"}")]
    [DataRow(
        AnimationIntent.FadeEverythingIn,
        "{\"op\":\"setAnimation\",\"target\":\"@title\"," + Fade + ",\"trigger\":\"withPrevious\",\"durationMs\":500}\n"
        + "{\"op\":\"setAnimation\",\"target\":\"@body\"," + Fade + ",\"trigger\":\"afterPrevious\",\"delayMs\":100,\"durationMs\":500}\n"
        + "{\"op\":\"setAnimation\",\"target\":\"@chart\"," + Fade + ",\"trigger\":\"afterPrevious\",\"delayMs\":100,\"durationMs\":500}\n"
        + "{\"op\":\"setAnimation\",\"target\":\"@graphic\"," + Fade + ",\"trigger\":\"afterPrevious\",\"delayMs\":100,\"durationMs\":500}")]
    public void AnIntentWithItsDefaults_HasTheGoldenExpansion(AnimationIntent intent, string expected)
    {
        using var deck = new IntentDeck();

        Check(deck, intent, null, null, expected);
    }

    [TestMethod]
    [Requirement("FR-ANI-941")]
    public void EmphasizeShape_NeedsATargetAndPulses()
    {
        using var deck = new IntentDeck();

        Check(deck, AnimationIntent.EmphasizeShape, deck.Title, null, "{\"op\":\"setAnimation\",\"target\":\"@title\",\"effect\":\"pulse\",\"class\":\"emphasis\",\"trigger\":\"onClick\",\"durationMs\":500}");
        _ = Assert.ThrowsExactly<ArgumentException>(() => AnimationIntents.Expand(deck.Slide, AnimationIntent.EmphasizeShape));
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    [DataRow(AnimationIntent.RevealBulletsOneByOne, "@body", "entrance", "\"textBuild\":\"byLevel\",\"level\":1")]
    [DataRow(AnimationIntent.FocusThenDim, "@body", "entrance", "\"textBuild\":\"byLevel\",\"level\":1," + Dim)]
    [DataRow(AnimationIntent.EmphasizeShape, "@title", "emphasis", "")]
    [DataRow(AnimationIntent.BuildChartBySeries, "@chart", "entrance", "\"chartBuild\":\"bySeries\",\"chartBackground\":\"withFirst\"")]
    [DataRow(AnimationIntent.BuildChartByCategory, "@chart", "entrance", "\"chartBuild\":\"byCategory\",\"chartBackground\":\"withFirst\"")]
    [DataRow(AnimationIntent.SequenceSmartArtNodes, "@graphic", "entrance", "\"smartArtBuild\":\"oneByOne\"")]
    public void Overrides_ReplacePresetDurationAndPacing(AnimationIntent intent, string target, string effectClass, string build)
    {
        using var deck = new IntentDeck();
        string preset = effectClass == "emphasis" ? "spin" : "appear";
        var options = new AnimationIntentOptions { Preset = preset, Duration = TimeSpan.FromMilliseconds(750), IsAutomatic = true, Gap = TimeSpan.FromMilliseconds(250) };

        Check(
            deck,
            intent,
            intent == AnimationIntent.EmphasizeShape ? deck.Title : null,
            options,
            "{\"op\":\"setAnimation\",\"target\":\"" + target + "\",\"effect\":\"" + preset + "\",\"class\":\"" + effectClass + "\",\"trigger\":\"afterPrevious\",\"delayMs\":250,\"durationMs\":750"
                + (build.Length == 0 ? string.Empty : "," + build) + "}");
        Assert.DoesNotContain(EffectTrigger.OnClick, deck.Slide.Timing!.MainSequence.Effects.Select(static effect => effect.Trigger), "With automatic pacing nothing waits for a click.");
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    [DataRow(AnimationIntent.IntroduceTitle, "withPrevious")]
    [DataRow(AnimationIntent.FadeEverythingIn, "withPrevious")]
    public void AutomaticPacing_LeavesWhatDoesNotWaitForAClick(AnimationIntent intent, string first)
    {
        using var deck = new IntentDeck();

        IReadOnlyList<string> plain = Lines(AnimationIntents.Expand(deck.Slide, intent));
        IReadOnlyList<string> automatic = Lines(AnimationIntents.Expand(deck.Slide, intent, null, new AnimationIntentOptions { IsAutomatic = true, Gap = TimeSpan.FromSeconds(1) }));

        CollectionAssert.AreEqual(plain.ToArray(), automatic.ToArray());
        Assert.Contains("\"trigger\":\"" + first + "\"", automatic[0]);
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    [DataRow(ChartVariant.Line, "fade")]
    [DataRow(ChartVariant.Pie, "fade")]
    [DataRow(ChartVariant.BarOfPie, "fade")]
    [DataRow(ChartVariant.ClusteredBar, "wipe")]
    [DataRow(ChartVariant.Area, "wipe")]
    public void AChart_WipesOnlyWhereItsPartsStandOnAnAxis(ChartVariant type, string preset)
    {
        using var deck = new IntentDeck(type);

        string line = Lines(AnimationIntents.Expand(deck.Slide, AnimationIntent.BuildChartBySeries))[0];

        Assert.Contains("\"effect\":\"" + preset + "\"", line);
        Assert.AreEqual(preset == "wipe", line.Contains("\"subtype\":\"bottom\"", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    public void BuildChartBySeries_ShowsTheBackgroundWithTheFirstSeries()
    {
        using var deck = new IntentDeck();

        _ = AnimationIntents.Apply(deck.Slide, AnimationIntent.BuildChartBySeries);

        CollectionAssert.AreEqual(
            new[] { EffectTrigger.OnClick, EffectTrigger.WithPrevious, EffectTrigger.OnClick },
            deck.Slide.Timing!.MainSequence.Effects.Select(static effect => effect.Trigger).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    public void RevealBullets_StartsEachFirstLevelParagraphOnAClick()
    {
        using var deck = new IntentDeck();

        _ = AnimationIntents.Apply(deck.Slide, AnimationIntent.RevealBulletsOneByOne);

        CollectionAssert.AreEqual(
            new[] { EffectTrigger.OnClick, EffectTrigger.WithPrevious, EffectTrigger.OnClick },
            deck.Slide.Timing!.MainSequence.Effects.Select(static effect => effect.Trigger).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ANI-940")]
    public void ATargetOfAnotherSlide_IsRefused()
    {
        using var deck = new IntentDeck();
        Slide other = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[6]);

        _ = Assert.ThrowsExactly<ArgumentException>(() => AnimationIntents.Expand(other, AnimationIntent.EmphasizeShape, deck.Title));
        _ = Assert.ThrowsExactly<ArgumentException>(() => AnimationIntents.Apply(deck.Slide, AnimationIntent.IntroduceTitle, null, new AnimationIntentOptions { Preset = "spin" }));
    }

    // The expansion by itself, that of a dry run and that of the real run are the golden one, and sending the operations of the expansion gives the same timing.
    private static void Check(IntentDeck deck, AnimationIntent intent, Shape? target, AnimationIntentOptions? options, string expected)
    {
        string golden = deck.Named(expected);
        Assert.AreEqual(golden, string.Join('\n', Lines(AnimationIntents.Expand(deck.Slide, intent, target, options))));

        using var again = new IntentDeck();
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + golden.Replace('\n', ',') + " ] }", OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
        ApplyResult replay = again.Presentation.Apply(read.Request!.Operations);
        Assert.AreEqual(ApplyStatus.Applied, replay.Status, string.Join("; ", replay.Errors));

        ApplyResult result = AnimationIntents.Apply(deck.Slide, intent, target, options);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        JsonElement data = result.Operations[0].Data!.Value;
        Assert.AreEqual(AnimationIntents.TableVersion, data.GetProperty("intentTableVersion").GetInt32());
        Assert.AreEqual(golden, string.Join('\n', data.GetProperty("expansion").EnumerateArray().Select(static one => one.GetRawText())));
        Assert.HasCount(deck.Slide.Timing!.MainSequence.Effects.Count, result.Operations[0].Created);
        Assert.AreEqual(Numbered(EditDeck.Write(again.Slide.Timing)!.ToString()), Numbered(EditDeck.Write(deck.Slide.Timing)!.ToString()));
    }

    // Each deck gives the nodes of its SmartArt other IDs, so they are compared by the order in which they come.
    private static string Numbered(string xml)
    {
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        return Regex.Replace(xml, "\\{[0-9A-F-]{36}\\}", match => "node" + (numbers.TryGetValue(match.Value, out int number) ? number : numbers[match.Value] = numbers.Count));
    }

    private static IReadOnlyList<string> Lines(IReadOnlyList<global::PowerSharp.AgentInterface.Operations.Animations.SetAnimationOperation> operations)
    {
        return [.. operations.Select(static one => "{\"op\":\"" + one.Op + "\"," + JsonSerializer.Serialize(one, global::PowerSharp.AgentInterface.Operations.Animations.AnimationOperationJsonContext.Default.SetAnimationOperation)[1..])];
    }

    /// <summary>A slide with a title, a body of three paragraphs of which the second is of the second level, a chart of two series and a SmartArt graphic.</summary>
    private sealed class IntentDeck : IDisposable
    {
        public IntentDeck(ChartVariant type = ChartVariant.ClusteredColumn)
        {
            Presentation = Presentation.Create();
            Slide = Presentation.Slides.Add(Presentation.Masters[0].Layouts[1]);
            Title = Slide.Shapes.Shapes.OfType<VectorShape>().First(static one => one.Placeholder?.Type is PlaceholderRole.Title);
            Body = Slide.Shapes.Shapes.OfType<VectorShape>().First(static one => one.Placeholder?.Type is not PlaceholderRole.Title);
            Title.TextBody!.SetText("Title");
            Body.TextBody!.SetText("One\nmore about one\nTwo");
            Body.TextBody!.Paragraphs[1].Properties.Level = 1;
            Chart = Slide.Shapes.Shapes.AddChart(type, Box(1), new NewChartData(["Q1", "Q2"], [new NewChartSeries("North", [1, 2]), .. type is ChartVariant.Pie or ChartVariant.BarOfPie ? [] : new[] { new NewChartSeries("South", [3, 4]) }]));
            Graphic = Slide.Shapes.Shapes.AddSmartArt(Box(2));
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public VectorShape Title { get; }

        public VectorShape Body { get; }

        public ChartShape Chart { get; }

        public DiagramShape Graphic { get; }

        public string Named(string text)
        {
            return text.Replace("@title", ElementRef.Of(Title).ToString(), StringComparison.Ordinal).Replace("@body", ElementRef.Of(Body).ToString(), StringComparison.Ordinal)
                .Replace("@chart", ElementRef.Of(Chart).ToString(), StringComparison.Ordinal).Replace("@graphic", ElementRef.Of(Graphic).ToString(), StringComparison.Ordinal);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }

        private static Rect2D Box(int place)
        {
            return new Rect2D(new Length(914400 * place), new Length(914400), new Length(1828800), new Length(1828800));
        }
    }
}
