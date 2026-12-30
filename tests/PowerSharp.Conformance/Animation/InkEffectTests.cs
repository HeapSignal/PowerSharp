// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Animation;

/// <summary>
/// An effect on ink that the catalog does not know stays as it is (T20.15.08, SR-ANI-218). The markup is made up for the test: a class with an unknown number, a behavior with an
/// unknown filter, an element of another namespace and both ways to name the ink. It does not show what PowerPoint writes for the replay and the rewind of ink; that needs a deck
/// of PowerPoint, and until there is one the catalog has no such effect.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-ANI-184")]
[Requirement("SR-ANI-218")]
public sealed class InkEffectTests
{
    private const string Timing =
        "<p:timing xmlns:u=\"urn:test:unknown\"><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>"
        + "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>"
        + "<p:par><p:cTn id=\"3\" fill=\"hold\"><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst><p:childTnLst><p:par><p:cTn id=\"4\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
        + "<p:par><p:cTn id=\"5\" presetID=\"9001\" presetClass=\"entr\" presetSubtype=\"3\" fill=\"hold\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
        + "<p:animEffect transition=\"in\" filter=\"unknown(forward)\" u:n=\"1\"><p:cBhvr><p:cTn id=\"6\" dur=\"2000\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr><u:a>kept</u:a></p:animEffect></p:childTnLst></p:cTn></p:par>"
        + "<p:par><p:cTn id=\"7\" presetID=\"9002\" presetClass=\"exit\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"withEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
        + "<p:animEffect transition=\"out\" filter=\"unknown(backward)\"><p:cBhvr><p:cTn id=\"8\" dur=\"2000\"/><p:tgtEl><p:inkTgt spid=\"3\"/></p:tgtEl></p:cBhvr></p:animEffect></p:childTnLst></p:cTn></p:par>"
        + "<p:par><p:cTn id=\"9\" presetID=\"10\" presetClass=\"entr\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"withEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
        + "<p:animEffect transition=\"in\" filter=\"fade\"><p:cBhvr><p:cTn id=\"10\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"4\"/></p:tgtEl></p:cBhvr></p:animEffect></p:childTnLst></p:cTn></p:par>"
        + "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:seq></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";

    [TestMethod]
    public void EffectsOnInk_NameTheirShapes_AndHaveNoPresetOfTheCatalog()
    {
        using Presentation presentation = TimingParts.Load(MediaObjectDecks.InkDeck(Timing));
        Slide slide = presentation.Slides[0];
        IReadOnlyList<AnimationEffect> effects = slide.Timing!.MainSequence.Effects;

        Assert.HasCount(3, effects);
        Assert.AreEqual(new ShapeTarget(2), effects[0].Target);
        Assert.AreEqual(new InkTarget(3), effects[1].Target);
        Assert.IsInstanceOfType<InkShape>(slide.Shapes.Shapes.Single(static shape => shape.Id == 2));
        Assert.IsInstanceOfType<InkShape>(slide.Shapes.Shapes.Single(static shape => shape.Id == 3));
        Assert.IsNull(effects[0].PresetInfo);
        Assert.IsNull(effects[1].PresetInfo);
        Assert.AreEqual(new EffectPresetKey(EffectClass.Entrance, 9001, 3), effects[0].Preset);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EffectsOnInk_StayAsTheyAre_WhenAnotherEffectIsEdited(bool rewrite)
    {
        byte[] source = MediaObjectDecks.InkDeck(Timing);
        using Presentation presentation = TimingParts.Load(source);
        presentation.Slides[0].Timing!.FindNode(10)!.Timing.Duration = TimeValue.FromMilliseconds(750);

        byte[] saved = TimingParts.Save(presentation, rewrite);

        Assert.AreEqual(EffectOf(source, "5"), EffectOf(saved, "5"));
        Assert.AreEqual(EffectOf(source, "7"), EffectOf(saved, "7"));
        Assert.Contains("dur=\"750\"", EffectOf(saved, "9"));
        Assert.Contains("kept", EffectOf(saved, "5"));
    }

    private static string EffectOf(byte[] package, string id)
    {
        return TimingParts.Read(package).Values.Single().Descendants(TimingParts.P + "cTn").Single(node => (string?)node.Attribute("id") == id).Parent!.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
