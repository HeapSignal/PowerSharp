// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// What an agent reads in a view of anything but a chart can be sent back: the value, as it is, changes nothing in the deck that it was read from, and gives another element the same value.
/// Charts have <see cref="Charts.ChartViewRoundTripTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-110")]
public sealed partial class ViewRoundTripTests
{
    private const string Fade = "\"effect\": \"fade\", \"class\": \"entrance\"";
    private const string Model = """{ "op": "addModel3D", "parent": "@S1", "bounds": { "x": 0, "y": 0, "width": 914400, "height": 914400 }, "source": { "dataUri": "data:model/gltf-binary;base64,Z2xURgIAAAAwAAAAHAAAAEpTT057ImFzc2V0Ijp7InZlcnNpb24iOiIyLjAifX0g" }, "as": "m" }""";

    // The operations that make the value, the ref of the node that shows it, where the node has it, and the operation with % for the value as it was read.
    private static readonly Case[] s_cases =
    [
        new("width of a line", """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": 12601, "color": "accent2" } }""", "@A", "line/width", """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": % } }"""),
        new("line", """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": "2.25pt", "color": "accent2 lumMod(75%)", "dash": [ 4, 2, 1.5, 2 ], "cap": "round", "head": { "type": "oval" }, "tail": { "type": "triangle" }, "compound": "double" } }""", "@A", "line", """{ "op": "setLine", "targets": [ "@A" ], "line": % }"""),
        new("line with a gradient", """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": "3pt", "fill": { "type": "gradient", "angle": 45, "stops": [ { "position": 0, "color": "accent1" }, { "position": 0.5, "color": "#102030" } ] } } }""", "@A", "line", """{ "op": "setLine", "targets": [ "@A" ], "line": % }"""),
        new("line with a pattern", """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": "3pt", "fill": { "type": "pattern", "preset": "cross", "foreground": "accent1", "background": "bg1" } } }""", "@A", "line", """{ "op": "setLine", "targets": [ "@A" ], "line": % }"""),
        new("no line", """{ "op": "setLine", "targets": [ "@A" ], "line": "none" }""", "@A", "line", """{ "op": "setLine", "targets": [ "@A" ], "line": % }"""),
        new("fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": "accent3 alpha(40%)" }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("color", """{ "op": "setFill", "targets": [ "@A" ], "fill": "#123456" }""", "@A", "fill/color", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("gradient", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "radial", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("scaled gradient", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "angle": 30, "scaled": true, "flip": "xy", "rotateWithShape": false, "tileRect": { "l": 0.25, "t": 0, "r": -0.5, "b": 0.125 }, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("gradient from a corner", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "radial", "focus": "bottomLeft", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("gradient from a place", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "rectangle", "focus": { "l": 0.2, "t": 0.3, "r": 0.8, "b": 0.7 }, "tileRect": { "l": 0, "t": 0, "r": -1, "b": -1 }, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("gradient from the whole box", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "path", "focus": { "l": 0, "t": 0, "r": 0, "b": 0 }, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("gradient from the center that repeats", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "radial", "tileRect": { "l": 0.5, "t": 0.5, "r": 0, "b": 0 }, "flip": "x", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("pattern", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "pattern", "preset": "pct20", "foreground": "accent1", "background": "#FFFFFF" } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("picture", """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "picture", "image": "cat.png", "mode": "tile" } }""", "@A", "fill", """{ "op": "setFill", "targets": [ "@A" ], "fill": % }"""),
        new("effects", """{ "op": "setEffects", "targets": [ "@A" ], "effects": { "outerShadow": { "blur": 50001, "distance": "3.3pt", "direction": 30, "color": "tx1 alpha(40%)" }, "glow": { "radius": "0.7cm", "color": "accent4" }, "softEdge": { "radius": "2pt" }, "reflection": { "blur": "1pt", "distance": "2pt" }, "blur": { "radius": "1mm" } } }""", "@A", "effects", """{ "op": "setEffects", "targets": [ "@A" ], "effects": % }"""),
        new("old shadow", """{ "op": "setEffects", "targets": [ "@A" ], "effects": { "presetShadow": { "preset": "shdw13", "distance": 12345, "color": "accent1" } } }""", "@A", "effects", """{ "op": "setEffects", "targets": [ "@A" ], "effects": % }"""),
        new("fill over the fill", """{ "op": "setEffects", "targets": [ "@A" ], "effects": { "fillOverlay": { "fill": "accent2", "blend": "over" } } }""", "@A", "effects", """{ "op": "setEffects", "targets": [ "@A" ], "effects": % }"""),
        new("depth", """{ "op": "set3D", "targets": [ "@A" ], "shape": { "extrusionHeight": 12345 } }""", "@A", "threeD/extrusion", """{ "op": "set3D", "targets": [ "@A" ], "shape": { "extrusionHeight": % } }"""),
        new("border", """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0 }, "format": { "borders": { "left": { "width": 12601, "color": "accent2" } } } }""", "@Table", "tableStyle/directCells/0/borders/left", """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0 }, "format": { "borders": { "left": % } } }"""),
        new("fill of a cell", """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0 }, "format": { "fill": { "type": "gradient", "stops": [ { "position": 0.25, "color": "accent1" }, { "position": 1, "color": "accent2" } ] } } }""", "@Table", "tableStyle/directCells/0/fill", """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0 }, "format": { "fill": % } }"""),
        new("outline of letters", """{ "op": "formatText", "target": "@Text/text", "format": { "outline": { "width": 12601, "color": "accent2" } } }""", "@Text/text/para:0", "runFormats/0/outline", """{ "op": "formatText", "target": "@Text/text", "format": { "outline": % } }"""),
        new("effects of letters", """{ "op": "formatText", "target": "@Text/text", "format": { "effects": { "outerShadow": { "blur": 50001, "distance": "3.3pt", "direction": 30, "color": "tx1 alpha(40%)" }, "glow": { "radius": "4pt", "color": "accent4" }, "reflection": { "blur": "1pt", "distance": "2pt" } } } }""", "@Text/text/para:0", "runFormats/0/effects", """{ "op": "formatText", "target": "@Text/text", "format": { "effects": % } }"""),
        new("insets", """{ "op": "setTextBodyFormat", "target": "@Text", "insets": { "left": 12601, "top": "1cm", "right": 0, "bottom": "0.1in" } }""", "@Text", "text/bodyFormat/insets", """{ "op": "setTextBodyFormat", "target": "@Text", "insets": % }"""),
        new("brush", """{ "op": "setInkBrush", "target": "@Ink", "brush": { "width": 12601, "height": "2mm", "transparency": 40, "color": "#102030" } }""", "@Ink", "inkBrushes/last", """{ "op": "setInkBrush", "target": "@Ink", "brush": % }"""),
        new("camera", Model + """, { "op": "setModel3DView", "target": "$m", "view": { "cameraPosition": { "x": 1, "y": -20001, "z": 914400 }, "lookAt": { "x": 5, "y": 6, "z": 7 }, "scale": 1.5 } }""", "model", "modelView/cameraPosition", """{ "op": "setModel3DView", "target": "model", "view": { "cameraPosition": % } }""", Model),
        new("size of a model", Model + """, { "op": "setModel3DView", "target": "$m", "view": { "scale": 1.5 } }""", "model", "modelView/scale", """{ "op": "setModel3DView", "target": "model", "view": { "scale": % } }""", Model),
        new("slides of a show", """{ "op": "addCustomShow", "name": "Two", "slides": [ "@S2", "@S1" ] }""", "deck", "customShows/0/slides", """{ "op": "addCustomShow", "name": "Another", "slides": % }""", ChangesTheDeck: true),
        new("show", "", "deck", "customShows/0/showId", """{ "op": "updateCustomShow", "showId": %, "name": "Renamed" }""", ChangesTheDeck: true),
        new("trigger", "{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"trigger\": { \"onShapeClick\": \"@B\" } }", "@S1", "animation/interactive/0/trigger", "{ \"op\": \"setAnimation\", \"target\": \"@Text\", " + Fade + ", \"trigger\": % }", ChangesTheDeck: true),
        new("repeat for a time", "{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"repeat\": { \"forMs\": 2500 } }", "@S1", "animation/mainSequence/last/repeat", "{ \"op\": \"setAnimation\", \"target\": \"@B\", " + Fade + ", \"repeat\": % }", ChangesTheDeck: true),
        new("repeat of an effect", "{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + " }, { \"op\": \"setAnimationTiming\", \"effect\": \"@S1/timing/main/effect:0\", \"repeat\": { \"forMs\": 4294967295 } }", "@S1", "animation/mainSequence/0/repeat", """{ "op": "setAnimationTiming", "effect": "@S1/timing/main/effect:0", "repeat": % }""", "{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + " }"),
        new("sound", "{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"sound\": { \"dataUri\": \"data:audio/wav;base64,@wave\", \"name\": \"Chime\", \"builtIn\": true } }", "@S1", "animation/mainSequence/0/sound", "{ \"op\": \"setAnimation\", \"target\": \"@B\", " + Fade + ", \"sound\": % }", ChangesTheDeck: true),
        new("sound of a transition", """{ "op": "setTransition", "slides": [ "@S1" ], "kind": "fade", "sound": { "dataUri": "data:audio/wav;base64,@wave", "name": "Chime", "loop": true } }""", "@S1", "transition/sound", """{ "op": "setTransition", "slides": [ "@S1" ], "kind": "fade", "sound": % }"""),
    ];

    // Members of a view that hold points as a bare number, because the operation that sets them takes points as a number.
    private static readonly Dictionary<string, string> s_points = new(StringComparer.Ordinal)
    {
        ["size"] = "formatText and setMathFormat: size",
        ["spacing"] = "formatText: spacing",
        ["kerning"] = "formatText: kerning",
        ["points"] = "setParagraphFormat: spacing and bullet sizes { points }",
        ["s_fontSize"] = "setSmartArtNodeText: fontSize",
        ["widthPt"] = "no operation; the name has the unit",
    };

    public static IEnumerable<object[]> Cases => s_cases.Select(static one => new object[] { one.Name });

    [TestMethod]
    [DynamicData(nameof(Cases))]
    [Timeout(TestTimeouts.Slow)]
    public void AValueOfAView_CanBeSentBack(string name)
    {
        Case one = s_cases.Single(item => item.Name == name);
        using Presentation made = DryRunSaveTests.Load();
        Applied(made, one.Set);
        byte[] package = DryRunSaveTests.Saved(made);
        using Presentation deck = ObjectDecks.Load(package);
        string read = Read(deck, one);
        using Presentation same = ObjectDecks.Load(package);
        byte[] before = DryRunSaveTests.Saved(same);

        string back = Back(deck, one, read);
        AssertSchemaAccepts(DryRunSaveTests.Resolve(deck, back));
        Applied(deck, back);

        Assert.AreEqual(read, Read(deck, one));
        if (one.ChangesTheDeck)
        {
            return;
        }

        CollectionAssert.AreEqual(before, DryRunSaveTests.Saved(deck), "Sending back " + read + " changed the deck.");

        // A picture and a sound are in the deck that they were read from only.
        if (read.Contains("\"image:", StringComparison.Ordinal) || read.Contains("\"blob\"", StringComparison.Ordinal))
        {
            return;
        }

        using Presentation other = DryRunSaveTests.Load();
        Applied(other, one.Before);
        Applied(other, Back(other, one, read));
        Assert.AreEqual(read, Read(other, one), "The value does not give another element what it was read from.");
    }

    [TestMethod]
    public void AGradientAsItUsuallyIs_HasNoMoreMembers()
    {
        foreach (bool? rotate in (bool?[])[null, true])
        {
            var stops = new GradientStop[] { new(Ratio.Zero, ColorSpec.FromHex("#FF0000")), new(Ratio.One, ColorSpec.FromHex("#0000FF")) };
            using Presentation deck = DryRunSaveTests.Load();
            var shape = (VectorShape)deck.Slides[0].Shapes.Shapes.First(static one => one is VectorShape);
            shape.Format.Fill = new GradientFill(stops, new PathShading(PathShadeKind.Circle, GradientFocus.Center.Focus), RelativeRect.None, TileMirroring.None, rotate);
            Assert.AreEqual("kind, stops", Members());
            shape.Format.Fill = new GradientFill(stops, new LinearShading(Angle.Zero, false), null, TileMirroring.None, rotate);
            Assert.AreEqual("kind, angle, stops", Members());

            string Members()
            {
                using var document = JsonDocument.Parse(deck.Describe(new DescribeOptions(DetailLevel.Style)).ToJson());
                return string.Join(", ", Find(document.RootElement, ElementRef.Of(shape).ToString())!.Value.GetProperty("fill").GetProperty("gradient").EnumerateObject().Select(static member => member.Name));
            }
        }
    }

    [TestMethod]
    public void ALengthInPoints_IsExact()
    {
        foreach (long emu in (long[])[1, 2, 3, 6350, 9525, 12601, 12699, 36000, 360001, 20_116_800, -12601])
        {
            string text = TextStyleViewBuilder.PointsOf(new Length(emu)).AsString();
            Assert.IsTrue(LengthJson.TryParse(text, out LengthJson? length), text);
            Assert.AreEqual(emu, length.AbsoluteLength!.Value.Emu, text);
        }
    }

    [TestMethod]
    public void EveryLengthOfAView_HasAUnitOrIsEmu()
    {
        var bare = new SortedSet<string>(StringComparer.Ordinal);
        int found = 0;
        foreach (string folder in (string[])["src/PowerSharp/Agent/Views", "src/PowerSharp/Agent/DeckView"])
        {
            foreach (string file in Directory.EnumerateFiles(RepositoryFiles.Path(folder), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match match in BarePoints().Matches(File.ReadAllText(file)))
                {
                    found++;
                    if (!s_points.ContainsKey(match.Groups["name"].Value))
                    {
                        _ = bare.Add(Path.GetFileNameWithoutExtension(file) + ": " + match.Groups["name"].Value);
                    }
                }
            }
        }

        Assert.IsGreaterThan(5, found, "The pattern does not find the members any more.");
        Assert.IsEmpty(bare, "Operations read a bare number as EMU: write the length with TextStyleViewBuilder.PointsOf or ValueRendering.LengthOf, or name the operation that takes points: " + string.Join(", ", bare));
    }

    [TestMethod]
    [DataRow("""{ "theme": "accent1", "hex": "#4472C4" }""", "accent1")]
    [DataRow("""{ "theme": "accent1", "spec": "accent1 lumMod(75%)", "hex": "#2F5597" }""", "accent1 lumMod(75%)")]
    [DataRow("""{ "spec": "#13FA07 alpha(50%)", "hex": "#13FA07", "alpha": 50 }""", "#13FA07 alpha(50%)")]
    [DataRow("""{ "hex": "#4472C5", "nearest": "accent1" }""", "#4472C5")]
    public void AColorOfAView_IsTheColor(string viewed, string literal)
    {
        ColorValueJson read = JsonSerializer.Deserialize<ColorValueJson>(viewed)!;
        Assert.AreEqual(JsonSerializer.Deserialize<ColorValueJson>("\"" + literal + "\"")!.Color, read.Color);
    }

    [TestMethod]
    [DataRow("""{ "theme": "accent2", "spec": "accent1 lumMod(75%)", "hex": "#2F5597" }""", "/theme")]
    [DataRow("""{ "theme": "accent1", "hex": "#2F5597", "alpha": 50 }""", "/alpha")]
    [DataRow("""{ "theme": "accent1", "hex": "#2F5597", "lumMod": 0.5 }""", "/lumMod")]
    [DataRow("""{ "theme": "accent1", "hex": "blue" }""", "/hex")]
    [DataRow("""{ "spec": "accent9", "hex": "#2F5597" }""", "/spec")]
    [DataRow("""{ "nearest": "accent1" }""", "")]
    public void AColorThatNoViewShows_IsRefused(string color, string place)
    {
        Refused("""{ "op": "setFill", "targets": [ "@A" ], "fill": """ + color + " }", "/fill" + place);
    }

    [TestMethod]
    [DataRow("""{ "op": "setLine", "targets": [ "@A" ], "line": { "visible": false, "width": "2pt" } }""", "/line/visible")]
    [DataRow("""{ "op": "setLine", "targets": [ "@A" ], "line": { "type": "gradient", "color": "accent1" } }""", "/line/type")]
    [DataRow("""{ "op": "setLine", "targets": [ "@A" ], "line": { "type": "solid", "fill": "accent1" } }""", "/line/fill")]
    [DataRow("""{ "op": "setLine", "targets": [ "@A" ], "line": { "type": "solid" } }""", "/line/type")]
    [DataRow("""{ "op": "setLine", "targets": [ "@A" ], "line": { "head": "arrowhead" } }""", "/line/head")]
    [DataRow("""{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "gradient": 5 } }""", "/fill/gradient")]
    [DataRow("""{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "pattern", "pattern": { "preset": "noSuch" } } }""", "/fill/pattern/preset")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@A" ], "effects": [ { "type": "glow", "radius": "2pt" }, { "type": "glow", "radius": "3pt" } ] }""", "/effects/1/type")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@A" ], "effects": [ { "type": "effectDag" } ] }""", "/effects/0/type")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@A" ], "effects": { "glow": { "type": "glow" } } }""", "/effects/glow/type")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"trigger\": { \"shape\": \"@B\", \"bookmark\": \"Start\" } }", "/trigger/bookmark")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"trigger\": { \"shape\": \"@S1/shape:99999\" } }", "/trigger/shape")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"trigger\": { \"shape\": \"@B\", \"name\": \"Start\" } }", "/trigger")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"repeat\": { \"forMs\": 0 } }", "/repeat")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"repeat\": { \"forMs\": 1.5 } }", "/repeat")]
    [DataRow("{ \"op\": \"setAnimation\", \"target\": \"@A\", " + Fade + ", \"repeat\": { \"forMs\": 5, \"times\": 2 } }", "/repeat")]
    public void AFormatThatNoViewShows_IsRefused(string operation, string place)
    {
        Refused(operation, place);
    }

    /// <summary>An agent that checks its operation against the schema first must not be told that a value of a view is wrong.</summary>
    internal static void AssertSchemaAccepts(string operation)
    {
        using var document = JsonDocument.Parse(operation);
        string name = document.RootElement.GetProperty("op").GetString()!;
        OperationDescriptor descriptor = OperationRegistry.Core.Operations.Single(one => one.Name == name);
        Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(descriptor.GetSchema()).Validate(document.RootElement).Violations), operation);
    }

    private static void Refused(string operation, string place)
    {
        using Presentation deck = DryRunSaveTests.Load();
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + DryRunSaveTests.Resolve(deck, operation) + " ] }", OperationRegistry.Core, null);
        string[] pointers = read.Request is null
            ? [.. read.Errors.Select(static error => error.JsonPointer ?? "")]
            : [.. deck.Apply(read.Request.Operations, new ApplyOptions(DryRun: true)).Errors.Select(static error => error.JsonPointer ?? "")];
        Assert.HasCount(1, pointers, string.Join(", ", pointers));
        StringAssert.EndsWith(pointers[0], place, StringComparison.Ordinal);
    }

    private static void Applied(Presentation deck, string operations)
    {
        if (operations.Length > 0)
        {
            ApplyResult result = DryRunSaveTests.Apply(deck, operations, dryRun: false);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, operations + ": " + string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        }
    }

    private static string Back(Presentation deck, Case one, string read)
    {
        string operation = one.Back.Replace("%", read, StringComparison.Ordinal);
        return one.Node == "model" ? operation.Replace("\"model\"", "\"" + RefOf(deck, one.Node) + "\"", StringComparison.Ordinal) : operation;
    }

    private static string RefOf(Presentation deck, string node)
    {
        return node == "model" ? ElementRef.Of(deck.Slides[0].Shapes.Shapes.OfType<Model3DShape>().First()).ToString() : DryRunSaveTests.Resolve(deck, node);
    }

    private static string Read(Presentation deck, Case one)
    {
        using var document = JsonDocument.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
        string reference = RefOf(deck, one.Node);
        JsonElement node = one.Node == "deck" ? document.RootElement.GetProperty("deck") : Find(document.RootElement, reference) ?? throw new AssertFailedException("No node " + reference);
        JsonElement value = node;
        foreach (string step in one.Path.Split('/'))
        {
            int index = value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() - 1 : 0;
            bool isIndex = step == "last" || int.TryParse(step, System.Globalization.CultureInfo.InvariantCulture, out index);
            Assert.IsTrue(isIndex ? value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > index : value.ValueKind == JsonValueKind.Object && value.TryGetProperty(step, out _), one.Path + " is not in " + node.GetRawText());
            value = isIndex ? value[index] : value.GetProperty(step);
        }

        return value.GetRawText();
    }

    private static JsonElement? Find(JsonElement element, string reference)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            return element.TryGetProperty("ref", out JsonElement found) && found.GetString() == reference
                ? element
                : element.EnumerateObject().Select(member => Find(member.Value, reference)).FirstOrDefault(static inner => inner is not null);
        }

        return element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().Select(item => Find(item, reference)).FirstOrDefault(static inner => inner is not null) : null;
    }

    // A literal name or a field before a number of points.
    [GeneratedRegex("""(?:"(?<name>\w+)"|(?<name>s_\w+)),\s*(?:[^"\n]*\? )?DeckViewValue\.FromNumber\([^"\n]*ToPoints\(\)""", RegexOptions.CultureInvariant)]
    private static partial Regex BarePoints();

    private sealed record Case(string Name, string Set, string Node, string Path, string Back, string Before = "", bool ChangesTheDeck = false);
}
