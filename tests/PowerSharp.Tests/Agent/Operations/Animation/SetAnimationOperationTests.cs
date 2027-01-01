// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Import;
using PowerSharp.Tests.Media.Models;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class SetAnimationOperationTests
{
    [TestMethod]
    public void AnEffect_IsAddedAsTheTypedCallAddsIt()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "fly", "class": "entrance", "subtype": "left", "trigger": "afterPrevious", "delayMs": 250, "durationMs": 700, "repeat": 2, "autoReverse": true }""");

        Assert.AreEqual("slide:256/timing/main/effect:4", result.Operations[0].Created.Single().ToString());
        AnimationEffect effect = deck.Slide.Timing!.MainSequence.Effects[4];
        Assert.AreEqual(AnimationViewDeck.Named("fly").PresetId, effect.Preset.PresetId);
        Assert.AreEqual(EffectTrigger.AfterPrevious, effect.Trigger);
        Assert.AreEqual(250, effect.Timing.Delay.TotalMilliseconds);
        Assert.AreEqual(700, effect.Timing.Duration!.Value.TotalMilliseconds);
        Assert.AreEqual(EffectRepeat.Count(2), effect.Timing.Repeat);
        Assert.IsTrue(effect.Timing.AutoReverse);
        Assert.IsTrue(effect.MatchesTemplate);
    }

    [TestMethod]
    public void ABuildByLevel_MakesAnEffectForEachParagraph()
    {
        using var deck = new AnimationViewDeck();
        _ = deck.Button.TextBody!.AddParagraph("another");

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "wipe", "class": "entrance", "textBuild": "byLevel" }""");

        // One for the shape itself, which has a fill, and one for each paragraph.
        Assert.HasCount(3, result.Operations[0].Created);
    }

    [TestMethod]
    [DataRow("byLevel")]
    [DataRow("allParagraphs")]
    public void ABuildOfAShapeWithEmptyText_IsRefused(string build)
    {
        using var deck = new AnimationViewDeck();
        deck.Button.TextBody!.SetText("");

        OpError error = AnimationOps.Run(deck, "{ \"op\": \"setAnimation\", \"target\": \"@3\", \"effect\": \"wipe\", \"class\": \"entrance\", \"textBuild\": \"" + build + "\" }").Errors.Single();
        Assert.AreEqual("PSA2003", error.Code);
        StringAssert.EndsWith(error.JsonPointer, "/textBuild", System.StringComparison.Ordinal);

        // As one object the shape comes in without text too, and then its build cannot be changed to paragraphs either.
        ApplyResult whole = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "wipe", "class": "entrance", "textBuild": "whole" }""");
        string effect = whole.Operations[0].Created.Single().ToString();
        error = AnimationOps.Run(deck, "{ \"op\": \"setTextBuild\", \"effect\": \"" + effect + "\", \"build\": \"" + build + "\" }").Errors.Single();
        Assert.AreEqual("PSA2003", error.Code);
    }

    // The build of the view is setTextBuild without the effect (FR-AIX-110).
    [TestMethod]
    [Requirement("FR-AIX-110")]
    [DataRow("\"unit\": \"word\", \"textIntervalPercent\": 12.5", "textIntervalPercent")]
    [DataRow("\"unit\": \"letter\", \"textIntervalMs\": 150", "textIntervalMs")]
    public void TheBuildOfTheView_CanBeSentBack(string interval, string member)
    {
        using var deck = new AnimationViewDeck();
        string effect = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "wipe", "class": "entrance", "textBuild": "whole" }""").Operations[0].Created.Single().ToString();
        _ = AnimationOps.Applied(deck, "{ \"op\": \"setTextBuild\", \"effect\": \"" + effect + "\", " + interval + " }");
        string read = BuildOf(deck);
        StringAssert.Contains(read, "\"" + member + "\"", System.StringComparison.Ordinal);
        byte[] before = ImportDecks.Save(deck.Slide.Presentation!);

        _ = AnimationOps.Applied(deck, "{ \"op\": \"setTextBuild\", \"effect\": \"" + effect + "\", " + read[1..]);

        Assert.AreEqual(read, BuildOf(deck));
        CollectionAssert.AreEqual(before, ImportDecks.Save(deck.Slide.Presentation!), "Sending back " + read + " changed the deck.");
    }

    private static string BuildOf(AnimationViewDeck deck)
    {
        string view = deck.Slide.Presentation!.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        int start = view.LastIndexOf("\"textBuild\":", System.StringComparison.Ordinal) + "\"textBuild\":".Length;
        return view[start..(view.IndexOf('}', start) + 1)].Trim();
    }

    [TestMethod]
    public void APosition_APlaceBeforeOthers_AndReplace_Work()
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "replace": true, "position": 0 }""");

        AnimationEffect[] effects = [.. deck.Slide.Timing!.MainSequence.Effects];
        Assert.AreEqual(AnimationViewDeck.Named("appear"), effects[0].Preset);
        Assert.AreEqual(1, effects.Count(one => one.Preset.Class == EffectClass.Entrance));
    }

    [TestMethod]
    public void AShapeTrigger_StartsAnInteractiveSequence()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "trigger": { "onShapeClick": "@2" } }""");

        Assert.AreEqual("slide:256/timing/interactive:1/effect:0", result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "fade" }""", "PSA2001")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "fly", "class": "entrance", "subtype": "horizontal" }""", "PSA2002")]
    [DataRow("""{ "op": "setAnimation", "target": "@S", "effect": "appear", "class": "entrance" }""", "PSA2003")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "chartBuild": "bySeries" }""", "PSA2003")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "trigger": { "onShapeClick": "@S" } }""", "PSA2006")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "sound": { "builtInName": "Chime" } }""", "PSA2010")]
    public void AWrongRequest_HasItsCode(string batch, string code)
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, batch), code);

        Assert.HasCount(4, deck.Slide.Timing!.MainSequence.Effects);
    }

    [TestMethod]
    [Requirement("FR-ANI-182")]
    public void AnEffectOf3DModels_NeedsAModel()
    {
        using var deck = new AnimationViewDeck();

        OpError error = AnimationOps.Run(deck, """{ "op": "setAnimation", "target": "@1", "effect": "turntable", "class": "emphasis" }""").Errors.Single();
        Assert.AreEqual("PSA2003", error.Code);
        StringAssert.EndsWith(error.JsonPointer, "/target", System.StringComparison.Ordinal);

        Model3DShape model = deck.Slide.Shapes.Shapes.AddModel3D(new System.IO.MemoryStream(AddModel3DTests.Glb("-1,-1,-1", "1,1,1")), new Rect2D(default, default, new Length(914400), new Length(914400)));
        string target = ElementRef.Of(model).ToString();
        _ = AnimationOps.Applied(deck, "{ \"op\": \"setAnimation\", \"target\": \"" + target + "\", \"effect\": \"turntable\", \"class\": \"emphasis\", \"subtype\": \"up\", \"angleDegrees\": 180 }");
        _ = AnimationOps.Applied(deck, "{ \"op\": \"setAnimation\", \"target\": \"" + target + "\", \"effect\": \"jumpAndTurn\", \"class\": \"emphasis\", \"amount\": 200 }");

        AnimationEffect[] effects = [.. deck.Slide.Timing!.MainSequence.Effects.Skip(4)];
        Assert.AreEqual(EffectPresets.Resolve(AnimationPreset.Turntable, AnimationVariant.Up), effects[0].Preset);
        Assert.AreEqual(-180, effects[0].Behaviors.OfType<AnimateRotationBehavior>().Single().By!.Value.Degrees);
        Assert.AreEqual(EffectPresets.Resolve(AnimationPreset.JumpAndTurn), effects[1].Preset);
        Assert.IsTrue(effects.All(static effect => effect.MatchesTemplate));

        error = AnimationOps.Run(deck, "{ \"op\": \"setAnimation\", \"target\": \"" + target + "\", \"effect\": \"jumpAndTurn\", \"class\": \"emphasis\", \"amount\": 75 }").Errors.Single();
        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("50 100 200", string.Join(" ", error.Expected!));
    }

    [TestMethod]
    public void AnUnknownName_FailsTheSchema()
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "setAnimation", "target": "@1", "effect": "noSuchEffect" }"""), "PSA2001");
    }

    [TestMethod]
    public void ADryRunAndARefusedBatch_ChangeNothing()
    {
        using var deck = new AnimationViewDeck();
        string before = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();

        ApplyResult dry = AnimationOps.Run(deck, """{ "op": "setAnimation", "target": "@3", "effect": "appear", "class": "entrance" }""", dryRun: true);
        _ = AnimationOps.Refused(deck, """{ "op": "setAnimation", "target": "@3", "effect": "appear", "class": "entrance" }, { "op": "removeAnimation", "target": "@S/timing/main/effect:99" }""");

        Assert.HasCount(1, dry.Operations[0].Created);
        Assert.AreEqual(before, deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
    }
}
