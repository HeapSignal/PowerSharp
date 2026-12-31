// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Agent.Scenarios;

/// <summary>Sequences of all operations with fixed seeds.</summary>
[TestClass]
public sealed class OperationSequenceTests
{
    /// <summary>
    /// Operations of all kinds one after the other: a dry run and a refused operation change nothing, undo gives exactly the state before and redo the one after, and the saved deck loads without a
    /// repair, with the same view, without a part that nothing leads to, and as the schemas want it.
    /// </summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void Sequences_OfAllOperations_CanBeUndoneRedoneSavedAndLoaded()
    {
        var findings = new List<string>();
        int applied = 0;
        bool hasSchemas = HasSchemas();
        for (int seed = 0; seed < 6; seed++)
        {
            OperationSequence sequence = Run(seed, 12, only: null, checksSchema: hasSchemas);
            applied += sequence.AppliedCount;
            findings.AddRange(sequence.Findings.Select(finding => seed.ToString(CultureInfo.InvariantCulture) + " " + finding));
        }

        Assert.IsEmpty(findings, string.Join('\n', findings));
        Assert.IsGreaterThan(30, applied);
    }

    /// <summary>What a save writes into the model (the drawing of a diagram, the scale of a text) belongs to the edit before it: one undo gives the state before the edit, one redo the one after.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Default, CooperativeCancellation = true)]
    [DataRow("""{"op":"setText","target":"slide:257/shape:2","text":"One\nTwo\nThree\nFour\nFive\nSix\nSeven\nEight\nNine\nTen\nEleven\nTwelve\nThirteen\nFourteen\nFifteen"}""", DisplayName = "text that is shrunk")]
    [DataRow("""{"op":"setSmartArtStyle","target":"slide:258/shape:3","colorStyle":"DarkFill"}""", DisplayName = "diagram")]
    [DataRow("""{"op":"setThemeFonts","major":{"latin":"Georgia"}}""", DisplayName = "fonts of a diagram")]
    [DataRow("""{"op":"setSlideSize","preset":"slide35mm","scaling":"ensureFit"}""", DisplayName = "size of a diagram")]
    [DataRow("""{"op":"setChartTitle","target":"slide:258/shape:2/chart","text":"Sales by quarter","bold":true}""", DisplayName = "format of a chart title")]
    [DataRow("""{"op":"setDataTable","target":"slide:258/shape:2/chart","visible":true,"fontSize":400}""", DisplayName = "format of a data table")]
    [DataRow("""{"op":"insertColumns","target":"slide:257/shape:4","index":2,"width":"1in","keepTableWidth":false}""", DisplayName = "width of a table")]
    [DataRow("""{"op":"deleteRows","target":"slide:257/shape:4","index":2}""", DisplayName = "height of a table")]
    [DataRow("""{"op":"setBounds","target":"slide:257/shape:4","width":"6in"}""", DisplayName = "bounds of a table")]
    [DataRow("""{"op":"setSlideSize","preset":"widescreen","orientation":"portrait","scaling":"ensureFit"}""", DisplayName = "name of an upright size")]
    [DataRow("""{"op":"addTrendline","target":"slide:258/shape:2/chart/series:0","type":"linear","name":"a\u000Bb"}""", DisplayName = "name with a line break")]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","text":"Other letters"}""", """{"op":"embedFont","typeface":"Aptos","scope":"usedCharacters"}""", DisplayName = "letters of an embedded font")]
    public void Edit_ThatIsSavedBeforeTheUndo_IsOneStep(string operation, string? before = null)
    {
        using Presentation deck = SequenceDeck.Create();
        var sequence = new OperationSequence(deck);
        _ = sequence.Apply(System.Text.Json.Nodes.JsonNode.Parse(operation)!.AsObject());
        sequence.Reload(checksSchema: false);
        Assert.AreEqual(1, sequence.AppliedCount);
        Assert.IsEmpty(sequence.Findings, string.Join('\n', sequence.Findings));
    }

    /// <summary>A text whose change was taken back is what it was, so the next save has nothing to compute for it.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Text_WhoseChangeWasTakenBack_NeedsNoNewLayout(bool dryRun)
    {
        using Presentation deck = SequenceDeck.Create();
        RichText.TextBody text = deck.Slides[1].Shapes.Descendants().OfType<Shapes.VectorShape>().First(static shape => shape.TextBody?.Paragraphs.Count == 3).TextBody!;
        Assert.IsFalse(text.IsLayoutDirty);
        ApplyRequest request = RequestReader.Read("""{"ops":[{"op":"deleteParagraph","targets":["slide:257/shape:3/text/para:1"]}]}""", OperationRegistry.Core).Request!;
        Assert.IsTrue(new OperationEngine(OperationRegistry.Core).Apply(deck, request.Operations, request.Options with { DryRun = dryRun }).Succeeded);
        if (!dryRun)
        {
            Assert.IsTrue(text.IsLayoutDirty);
            _ = deck.History!.Undo();
        }

        Assert.HasCount(3, text.Paragraphs);
        Assert.IsFalse(text.IsLayoutDirty);
    }

    /// <summary>A save reads the drawings of diagrams, and the view of the deck does not tell that they were read.</summary>
    [TestMethod]
    public void View_OfTheWholeDeck_IsTheSameAfterASave()
    {
        using Presentation deck = SequenceDeck.Create();
        var options = new DescribeOptions(DetailLevel.Full, IncludeHidden: true);
        string before = deck.Describe(options).ToJson();
        _ = ScenarioDecks.Save(deck);
        Assert.AreEqual(before, deck.Describe(options).ToJson());
    }

    /// <summary>What XML has no place for is refused, or saved in another way, but the deck can always be saved and loaded.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow("\u0001")]
    [DataRow("\u000B")]
    [DataRow("\uFFFF")]
    [DataRow("\u0000")]
    public void Text_WithACharacterThatXmlLacks_NeverStopsASave(string character)
    {
        using Presentation deck = SequenceDeck.Create();
        var engine = new OperationEngine(OperationRegistry.Core);
        var failures = new List<string>();
        foreach ((_, IReadOnlyList<System.Text.Json.Nodes.JsonObject> changed) in new OperationGenerator(new Random(1), OperationRegistry.Core).WithCharacter(deck, character))
        {
            foreach (System.Text.Json.Nodes.JsonObject operation in changed)
            {
                string json = "{\"ops\":[" + operation.ToJsonString() + "]}";
                try
                {
                    if (RequestReader.Read(json, engine.Registry).Request is not { } request)
                    {
                        continue;
                    }

                    ApplyResult result = engine.Apply(deck, request.Operations, request.Options with { Lint = false, Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver });
                    if (result.Errors.FirstOrDefault(static error => error.Code.ToString() == "PSA3809") is { } unexpected)
                    {
                        failures.Add(json + "\n" + unexpected);
                    }

                    if (result.Status == ApplyStatus.Applied && result.VersionAfter != result.VersionBefore)
                    {
                        using (var saved = Presentation.Load(new MemoryStream(ScenarioDecks.Save(deck))))
                        {
                            if (saved.LoadReport.Repairs.Count > 0)
                            {
                                failures.Add(json + "\n" + string.Join("; ", saved.LoadReport.Repairs));
                            }
                        }

                        _ = deck.History!.Undo();
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failures.Add(json + "\n" + exception.GetType().Name + ": " + exception.Message + string.Join('\n', (exception.StackTrace ?? string.Empty).Split('\n').Where(static line => line.Contains("PowerSharp", StringComparison.Ordinal)).Take(4)));
                    if (deck.History!.CanUndo)
                    {
                        _ = deck.History.Undo();
                    }
                }
            }
        }

        Assert.IsEmpty(failures, failures.Count + "\n" + string.Join('\n', failures));
    }

    // The schemas of the standard are not in the repository. Where nobody fetched them, the rest is tested without them.
    private static bool HasSchemas()
    {
        try
        {
            return SchemaSets.Default is not null;
        }
        catch (SuiteNotCachedException)
        {
            return false;
        }
    }

    private static OperationSequence Run(int seed, int steps, HashSet<string>? only, bool checksSchema)
    {
        using Presentation deck = SequenceDeck.Create();
        var sequence = new OperationSequence(deck);
        var generator = new OperationGenerator(new Random(seed), OperationRegistry.Core) { Only = only };
        for (int i = 0; i < steps; i++)
        {
            JsonObject operation = generator.Next(deck);
            for (int attempt = 0; attempt < 8 && !sequence.Takes(operation); attempt++)
            {
                operation = generator.Again(deck, operation["op"]!.GetValue<string>());
            }

            if (!sequence.Apply(operation))
            {
                return sequence;
            }
        }

        sequence.Reload(checksSchema);
        return sequence;
    }
}

/// <summary>A deck with one of everything that slides hold.</summary>
internal static class SequenceDeck
{
    private const string Ops = """
        { "ops": [
          { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "First" } },
          { "op": "addSlide", "layout": { "type": "obj" }, "placeholders": { "title": "Second", "body": "One\nTwo\nThree" } },
          { "op": "addSlide", "layout": { "type": "blank" } },
          { "op": "addShape", "parent": "slide:256", "kind": "vectorShape", "preset": "rect", "bounds": { "x": "1in", "y": "2in", "width": "2in", "height": "1in" }, "text": "From", "as": "from" },
          { "op": "addShape", "parent": "slide:256", "kind": "vectorShape", "preset": "ellipse", "bounds": { "x": "4in", "y": "2in", "width": "2in", "height": "1in" }, "text": "To", "as": "to" },
          { "op": "addShape", "parent": "slide:256", "kind": "connector", "start": { "shape": "$from", "site": 3 }, "end": { "shape": "$to", "site": 1 } },
          { "op": "setAnimation", "target": "$from", "effect": "fade", "class": "entrance", "trigger": "onClick" },
          { "op": "addComment", "slide": "slide:256", "text": "Check the total.", "author": { "name": "Ada Lovelace" }, "anchor": "$from", "as": "comment" },
          { "op": "addTable", "parent": "slide:257", "bounds": { "x": "1in", "y": "3in", "width": "8in" }, "headers": ["Region", "Sales"], "data": [["North", "120"], ["South", "95"]] },
          { "op": "addPicture", "target": "slide:257", "source": { "path": "photo-60x40.png" }, "bounds": { "x": "1in", "y": "5in", "width": "2in", "height": "1in" }, "altText": "Photo" },
          { "op": "addChart", "slide": "slide:258", "bounds": { "x": "1in", "y": "1in", "width": "5in", "height": "3in" }, "type": "clusteredColumn", "data": { "categories": ["Q1", "Q2"], "series": [{ "name": "North", "values": [1, 2] }, { "name": "South", "values": [3, 4] }] } },
          { "op": "addSmartArt", "target": "slide:258", "layout": "BasicProcess", "bounds": { "x": "1in", "y": "4in", "width": "6in", "height": "3in" }, "nodes": [{ "text": "Plan" }, { "text": "Build" }] },
          { "op": "addSlide", "layout": { "type": "blank" } },
          { "op": "addShape", "parent": "slide:259", "kind": "vectorShape", "preset": "rect", "bounds": { "x": "1in", "y": "1in", "width": "1in", "height": "1in" }, "as": "left" },
          { "op": "addShape", "parent": "slide:259", "kind": "vectorShape", "preset": "rect", "bounds": { "x": "3in", "y": "1in", "width": "1in", "height": "1in" }, "as": "right" },
          { "op": "group", "targets": ["$left", "$right"], "name": "Pair" },
          { "op": "addSmartArt", "target": "slide:259", "layout": "OrganizationChart", "bounds": { "x": "1in", "y": "3in", "width": "6in", "height": "3in" }, "nodes": [{ "text": "Head", "children": [{ "text": "Left" }, { "text": "Right" }] }] },
          { "op": "addMedia", "parent": "slide:259", "kind": "audio", "source": { "dataUri": "data:audio/wav;base64,UklGRiwAAABXQVZFZm10IBAAAAABAAEAQB8AAEAfAAABAAgAZGF0YQgAAACAgICAgICAgA==" }, "bounds": { "x": "8in", "y": "1in", "width": "1in", "height": "1in" } },
          { "op": "insertMath", "target": "slide:259/shape:2/text", "latex": "E = mc^2" },
          { "op": "addSection", "name": "Start", "firstSlide": "slide:256" },
          { "op": "addSection", "name": "End", "firstSlide": "slide:258" },
          { "op": "addCustomShow", "name": "Short", "slides": ["slide:256", "slide:258"] },
          { "op": "setNotes", "slide": "slide:257", "text": "Thank the team." },
          { "op": "setHyperlink", "target": "$to", "event": "click", "link": { "slide": "slide:258" } },
          { "op": "setTags", "target": "deck", "set": { "source": "crm" } },
          { "op": "addCustomXmlPart", "xml": "<report xmlns=\"urn:example\"/>" }
        ] }
        """;

    private static readonly Lazy<byte[]> s_file = new(Make);

    internal static Presentation Create()
    {
        var deck = Presentation.Load(new MemoryStream(s_file.Value), new LoadOptions { EnableHistory = true, TimeProvider = new TestClock() });
        return deck;
    }

    private static byte[] Make()
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock(), IdSeed = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]) });
        ApplyRequest read = RequestReader.Read(Ops, OperationRegistry.Core).Request ?? throw new InvalidOperationException(string.Join("; ", RequestReader.Read(Ops, OperationRegistry.Core).Errors));
        ApplyResult made = new OperationEngine(OperationRegistry.Core).Apply(deck, read.Operations, read.Options with { Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver });
        return made.Succeeded ? ScenarioDecks.Save(deck) : throw new InvalidOperationException(string.Join("; ", made.Errors));
    }
}
