// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Text;

/// <summary>The fill, the outline and the effects of runs: <c>fill</c>, <c>outline</c> and <c>effects</c> of the format of <c>formatText</c>, <c>insertText</c> and <c>setTextStyle</c>.</summary>
[TestClass]
[Requirement("FR-TXT-423")]
public sealed class RunPaintOperationTests
{
    private const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static readonly ColorSpec s_red = ColorSpec.FromHex("#FF0000");

    private static string Format(string target, string format)
    {
        return "{ \"ops\": [ { \"op\": \"formatText\", \"target\": \"" + target + "\", \"format\": { " + format + " } } ] }";
    }

    private static Presentation Applied(string json, Action<Presentation>? prepare = null)
    {
        Presentation deck = TextOps.Deck();
        prepare?.Invoke(deck);
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json(json));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        return deck;
    }

    private static RunProperties Reloaded(Presentation deck, int paragraph, int item = 0)
    {
        return TextOps.Body(ObjectDecks.Load(ObjectDecks.Save(deck))).Paragraphs[paragraph].Properties(item);
    }

    [TestMethod]
    public void FillOutlineAndEffects_AreSetAsTheTypedCallsSetThem()
    {
        _ = TextOps.Same(
            Format("@B/text/para:1", """ "fill": "none", "outline": { "width": "1pt", "color": "#FF0000" }, "effects": { "glow": { "radius": "5pt", "color": "#FF0000" } } """),
            static deck =>
            {
                RunProperties run = TextOps.Body(TextOps.Touch(deck)).Paragraphs[1].Properties(0);
                run.Fill = Fill.None;
                run.Outline = new LineProperties(Length.FromPoints(1), fill: new SolidFill(s_red));
                run.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(5)));
            });
    }

    [TestMethod]
    public void AGradientOnAPartOfARun_SplitsTheRunAndIsSaved()
    {
        Presentation deck = Applied(Format("@B/text/para:1@0..5", """ "fill": { "type": "gradient", "angle": 90, "stops": [ { "position": 0, "color": "#FF0000" }, { "position": 1, "color": "accent2" } ] } """));

        Assert.HasCount(2, TextOps.Body(deck).Paragraphs[1].Items);
        var gradient = (GradientFill)Reloaded(deck, 1).Fill!;
        Assert.HasCount(2, gradient.Stops);
        Assert.AreEqual(s_red, gradient.Stops[0].Color);
        Assert.IsNull(Reloaded(deck, 1, 1).Fill);
    }

    [TestMethod]
    public void APatternAndAPicture_AreSaved()
    {
        Presentation pattern = Applied(Format("@B/text/para:1", """ "fill": { "type": "pattern", "preset": "dkDnDiag", "foreground": "#FF0000", "background": "#FFFFFF" } """));
        Assert.AreEqual(PresetPattern.DarkDownwardDiagonal, ((PatternFill)Reloaded(pattern, 1).Fill!).Pattern);

        Presentation picture = Applied(Format("@B/text", "\"fill\": { \"type\": \"picture\", \"image\": \"" + Pixel + "\" }"));
        Assert.IsInstanceOfType<PictureFill>(Reloaded(picture, 0).Fill);
        Assert.IsInstanceOfType<PictureFill>(Reloaded(picture, 1).Fill);
        Assert.HasCount(1, picture.Images, "The image is in the presentation once.");
    }

    [TestMethod]
    public void AnOutline_ChangesOnlyItsMembers_AndEffectsStayUnlessNamed()
    {
        Presentation deck = Applied(
            Format("@B/text/para:1", """ "outline": { "width": "2pt" }, "effects": { "softEdge": { "radius": "1pt" } } """),
            static deck =>
            {
                RunProperties run = TextOps.Body(deck).Paragraphs[1].Properties(0);
                run.Outline = new LineProperties(Length.FromPoints(1), fill: new SolidFill(s_red));
                run.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(5)));
            });

        RunProperties run = TextOps.Body(deck).Paragraphs[1].Properties(0);
        Assert.AreEqual(new LineProperties(Length.FromPoints(2), fill: new SolidFill(s_red)), run.Outline);
        var effects = (EffectList)run.Effects!;
        Assert.IsNotNull(effects.Glow);
        Assert.IsNotNull(effects.SoftEdge);
    }

    [TestMethod]
    public void ANullEffect_RemovesAnInheritedOne()
    {
        const string Style = """{ "op": "setTextStyle", "target": "@B", "level": 1, "run": { "effects": { "glow": { "radius": "5pt", "color": "#FF0000" }, "softEdge": { "radius": "1pt" } } } }""";
        Presentation deck = Applied("{ \"ops\": [ " + Style + ", " + """{ "op": "formatText", "target": "@B/text/para:0@0..3", "format": { "effects": { "glow": null } } } ] }""");

        Paragraph paragraph = TextOps.Body(deck).Paragraphs[0];
        Assert.AreEqual("Rev", ((Run)paragraph.Items[0]).Text);
        var own = (EffectList)paragraph.Properties(0).Effects!;
        Assert.IsNull(own.Glow);
        Assert.IsNotNull(own.SoftEdge);
        Assert.IsNull(paragraph.Properties(1).Effects);
        Assert.IsNotNull(((EffectList)((Run)paragraph.Items[1]).GetEffective().Effects!).Glow);
    }

    [TestMethod]
    public void InheritAndClear_RemoveWhatIsDeclared()
    {
        static void Declare(Presentation deck)
        {
            RunProperties run = TextOps.Body(deck).Paragraphs[1].Properties(0);
            run.Fill = Fill.None;
            run.Effects = EffectList.Empty;
            run.Outline = new LineProperties(Length.FromPoints(1));
        }

        foreach (string format in new[] { """ "fill": "inherit", "outline": "inherit", "effects": "inherit" """, """ "clear": [ "fill", "outline", "effects" ] """ })
        {
            RunProperties run = TextOps.Body(Applied(Format("@B/text/para:1", format), Declare)).Paragraphs[1].Properties(0);
            Assert.IsNull(run.Fill, format);
            Assert.IsNull(run.Outline, format);
            Assert.IsNull(run.Effects, format);
        }
    }

    [TestMethod]
    public void InsertedTextAndAStyle_TakeTheMembers()
    {
        Presentation deck = Applied("""
            { "ops": [
              { "op": "insertText", "target": "@B/text/para:1@0..0", "text": "New ", "format": { "fill": "none", "outline": { "width": "1pt", "color": "#FF0000" } } },
              { "op": "setTextStyle", "target": "@M", "style": "title", "level": 1, "run": { "fill": { "type": "gradient", "stops": [ { "position": 0, "color": "#FF0000" }, { "position": 1, "color": "#0000FF" } ] } } }
            ] }
            """);

        RunProperties inserted = TextOps.Body(deck).Paragraphs[1].Properties(0);
        Assert.AreEqual(Fill.None, inserted.Fill);
        Assert.IsNotNull(inserted.Outline);
        Assert.IsInstanceOfType<GradientFill>(deck.Masters[0].TextStyles.Title.GetLevel(0)!.DefaultRunProperties.Fill);
    }

    [TestMethod]
    public void TheView_ShowsTheNewValues()
    {
        Presentation deck = Applied(Format("@B/text/para:1", """ "fill": "none", "outline": { "width": "1pt", "color": "#FF0000" }, "effects": { "glow": { "radius": "5pt", "color": "#FF0000" } } """));

        string view = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        StringAssert.Contains(view, "\"effects\":[{\"type\":\"glow\",\"color\":{\"hex\":\"#FF0000\"},\"radius\":\"5pt\"}]");
        StringAssert.Contains(view, "\"outline\":{");
    }

    [TestMethod]
    [DataRow(""" "color": "accent1", "fill": "accent2" """, "PSA3805", "/format/fill")]
    [DataRow(""" "fill": "group" """, "PSA3805", "/format/fill")]
    [DataRow(""" "fill": "background" """, "PSA3805", "/format/fill")]
    [DataRow(""" "fill": { "type": "picture", "mode": "cover", "image": "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" } """, "PSA3805", "/format/fill/mode")]
    [DataRow(""" "fill": { "type": "gradient", "stops": [ { "position": 0, "color": "#FF0000" } ] } """, "PSA1002", "/format/fill/stops")]
    [DataRow(""" "outline": { "width": "2000pt" } """, "PSA1005", "/format/outline/width")]
    [DataRow(""" "effects": { "sparkle": { } } """, "PSA3805", "/format/effects/sparkle")]
    public void AWrongValue_HasItsCodeAndPlace(string format, string code, string path)
    {
        _ = TextOps.Error(Format("@B/text/para:1", format), code, path);
    }

    [TestMethod]
    public void AnEffectGraph_IsNotEditedEffectByEffect()
    {
        Presentation deck = TextOps.Deck();
        TextOps.Body(deck).Paragraphs[1].Properties(0).Effects = new EffectDag(new EffectContainer(), new EffectDagSource("<a:effectDag xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"/>", []), isComplete: true);

        ApplyResult refused = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json(Format("@B/text", """ "effects": { "softEdge": { "radius": "1pt" } } """)));
        Assert.AreEqual("PSA1009", refused.Errors.Single().Code);

        // Another paragraph has no graph, and clear or none replaces the graph.
        foreach (string json in new[] { Format("@B/text/para:0", """ "effects": { "softEdge": { "radius": "1pt" } } """), Format("@B/text", """ "effects": "none" """) })
        {
            Assert.AreEqual(ApplyStatus.Applied, TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json(json)).Status, json);
        }
    }
}
