// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The steps of the agent interface (T02.04.04, T38.14.03, FR-PLT-062, NFR-AIX-003): <c>describe</c>, <c>apply</c>, <c>lint</c> and <c>schemas</c>, then <c>refs</c>, <c>aliases</c>
/// and <c>undo</c>. Requests come as JSON and answers go out as JSON, as with an agent, so that the source-generated contracts run in a NativeAOT image.
/// </summary>
public static class AgentSteps
{
    private const string Box = """{ "x": "1in", "y": "1in", "width": "3in", "height": "2in" }""";

    private const string Edited = "Changed by the smoke batch";

    // Every form of spec 38 section 4.1 that has a model behind it. S is the slide, and the other capitals are the shapes of BuildParts.
    private static readonly string[] s_forms =
    [
        "deck", "S", "LAYOUT", "MASTER", "NOTES", "notesMaster", "handoutMaster", "SECTION", "IMAGE",
        "TEXT", "TEXT/text", "TEXT/text/para:0", "TEXT/text/para:0/run:0", "TEXT/text@0..3", "TEXT/text/para:0@1..2", "MATH", "TABLE/cell:r1c0",
        "LINE/chart", "LINE/chart/series:0", "LINE/chart/series:0/point:1", "LINE/chart/axis:category", "LINE/chart/axis:value", "LINE/chart/axis:secondaryValue",
        "LINE/chart/axis:secondaryCategory", "LINE/chart/title", "LINE/chart/legend", "LINE/chart/legend/legendEntry:1", "LINE/chart/dataLabels", "LINE/chart/series:0/trendline:0",
        "LINE/chart/series:0/errorBars:y", "LINE/chart/plotArea", "LINE/chart/dataTable", "LINE/chart/upBars", "LINE/chart/downBars", "LINE/chart/workbook",
        "LINE/chart/workbook/sheet:0", "LINE/chart/workbook/sheet:0/cell:r1c1", "SCATTER/chart/series:0/errorBars:x",
        "SOLID/chart/axis:series", "SOLID/chart/floor", "SOLID/chart/backWall", "SOLID/chart/sideWall",
        "NODE", "S/transition", "S/timing", "S/timing/main", "S/timing/main/effect:0", "S/timing/interactive:0", "S/timing/interactive:0/effect:0", "TIMENODE",
        "S/control:1", "ZOOM/zoomItem:1", "COMMENT",
    ];

    // The forms that the grammar has and that the library reports as not supported, because no model is behind them.
    private static readonly string[] s_formsWithoutModel = ["theme:Office", "TEXT/caption:0", "TEXT/bookmark:0", "TEXT/trace:0"];

    /// <summary>Makes the steps.</summary>
    /// <returns>The steps. They share one deck, so they run once and in this order.</returns>
    public static IReadOnlyList<SmokeStep> CreateAll()
    {
        var state = new State();
        return
        [
            new SmokeStep("describe", _ => Describe(state)),
            new SmokeStep("apply", _ => Apply(state)),
            new SmokeStep("lint", _ => Lint(state)),
            new SmokeStep("schemas", static _ => ExportSchema()),
            new SmokeStep("refs", static _ => ResolveRefs()),
            new SmokeStep("aliases", _ => ApplyAliases(state)),
            new SmokeStep("undo", _ => Undo(state)),
        ];
    }

    private static void Describe(State state)
    {
        state.Deck = Presentation.Create(new CreateOptions { EnableHistory = true });
        Slide slide = state.Deck.Slides.Add(state.Deck.Layouts[^1]);
        state.Box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60)), "Written before");
        _ = state.Deck.Slides.Add(state.Deck.Layouts[0]);

        var view = JsonElement.Parse(state.Deck.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
        SmokeFailureException.ThrowUnless(view.GetProperty("deck").TryGetProperty("slides", out JsonElement slides) && slides.GetArrayLength() == 2, "The view does not have the two slides: " + Start(view));
        int index = 0;
        foreach (JsonElement node in slides.EnumerateArray())
        {
            string expected = ElementRef.Of(state.Deck.Slides[index++]).ToString();
            string? actual = node.TryGetProperty("ref", out JsonElement reference) ? reference.GetString() : null;
            SmokeFailureException.ThrowUnless(actual == expected, $"The node of a slide has the ref '{actual}' and not '{expected}'.");
        }

        state.TextBox = ElementRef.Of(state.Box).ToString();
    }

    private static void Apply(State state)
    {
        string slide = ElementRef.Of(state.Deck!.Slides[0]).ToString();
        ApplyResult result = Apply(state.Deck, $$"""
            { "op": "setText", "target": "{{state.TextBox}}", "text": "{{Edited}}" },
            { "op": "addShape", "parent": "{{slide}}", "kind": "vectorShape", "preset": "rect", "bounds": {{Box}}, "text": "Added" }
            """);

        // The JSON that an agent reads.
        var json = JsonElement.Parse(result.ToJson(OperationRegistry.Core));
        SmokeFailureException.ThrowUnless(json.GetProperty("status").GetString() == "applied", "The status in the JSON is not 'applied': " + Start(json));
        ElementRef created = Created(result, 1);
        SmokeFailureException.ThrowUnless(ReferenceEquals(created.Resolve(state.Deck).Node, state.Deck.Slides[0].Shapes.Shapes[^1]), $"The ref {created} is not the shape that was added.");
        SmokeFailureException.ThrowUnless(TextOf(state) == Edited, "The text box has the text '" + TextOf(state) + "'.");
    }

    private static void Lint(State state)
    {
        LintReport report = new DeckLinter().Lint(state.Deck!, new LintOptions());
        var json = JsonElement.Parse(report.ToJson(OperationRegistry.Core));
        int written = json.GetProperty("findings").GetArrayLength();
        SmokeFailureException.ThrowUnless(written == report.Findings.Count, $"The JSON has {written} findings and the report {report.Findings.Count}.");
        string found = string.Join(", ", report.Findings.Select(static finding => finding.RuleId));
        SmokeFailureException.ThrowUnless(found == State.Findings, $"The findings are {found} and not {State.Findings}.");
    }

    private static void ExportSchema()
    {
        using Stream? compressed = typeof(Presentation).Assembly.GetManifestResourceStream("PowerSharp.Agent.Schemas.deck-operation.schema.json.deflate");
        SmokeFailureException.ThrowUnless(compressed is not null, "The assembly does not have the schema of the operations.");
        using var stream = new DeflateStream(compressed!, CompressionMode.Decompress);
        using var document = JsonDocument.Parse(stream);
        string? id = document.RootElement.GetProperty("$id").GetString();
        SmokeFailureException.ThrowUnless(id == State.SchemaId, $"The schema of the operations has the $id '{id}'.");

        var operation = JsonElement.Parse("""{ "op": "setText", "target": "slide:256/shape:2", "text": "x" }""");
        JsonSchemaValidationResult check = JsonSchemaValidator.Create(document.RootElement).Validate(operation);
        SmokeFailureException.ThrowUnless(check.IsValid, "The schema rejects setText: " + string.Join("; ", check.Violations.Take(3).Select(static item => item.InstancePointer + " " + item.Message)));
    }

    private static void ResolveRefs()
    {
        using var deck = Presentation.Create();
        Dictionary<string, string> names = BuildParts(deck);
        foreach (string form in s_forms)
        {
            string text = Expand(form, names);
            var reference = ElementRef.Parse(text);
            SmokeFailureException.ThrowUnless(reference.ToString() == text, $"The ref {text} is written back as {reference}.");
            RefResolution resolution = reference.Resolve(deck);
            SmokeFailureException.ThrowUnless(resolution.Succeeded, $"The ref {text} does not resolve: {resolution}");
        }

        foreach (string form in s_formsWithoutModel)
        {
            string text = Expand(form, names);
            RefResolution resolution = ElementRef.Parse(text).Resolve(deck);
            SmokeFailureException.ThrowUnless(resolution.Error?.Reason == RefErrorReason.NotSupported, $"The ref {text} is not reported as unsupported: {resolution}");
        }

        // The forms that are read and never written.
        foreach ((string alias, string expected) in ((string, string)[])[("slide#1", names["S"]), (names["S"] + "/shape#1", names["TEXT"]), (names["S"] + "/shape[name=\"Named\"]", names["TEXT"])])
        {
            SmokeFailureException.ThrowUnless(RefAliases.TryNormalize(deck, alias, out ElementRef? reference) && reference.ToString() == expected, $"The alias {alias} gives {reference} and not {expected}.");
        }
    }

    // One batch whose later operations use what the earlier ones made.
    private static void ApplyAliases(State state)
    {
        Presentation deck = state.Deck!;
        state.TextBefore = AllText(deck);
        state.VersionBefore = deck.Version;
        ApplyResult result = Apply(deck, $$"""
            { "op": "addSlide", "layout": { "hint": "blank" }, "as": "page" },
            { "op": "addShape", "parent": "$page", "kind": "vectorShape", "preset": "ellipse", "bounds": {{Box}}, "text": "One", "as": "shape" },
            { "op": "setText", "target": "$shape", "text": "Two" },
            { "op": "setText", "target": "{{state.TextBox}}", "text": "Three" }
            """);
        string page = Created(result, 0).ToString();
        string shape = Created(result, 1).ToString();
        SmokeFailureException.ThrowUnless(shape.StartsWith(page + "/shape:", StringComparison.Ordinal), $"The shape {shape} is not on the slide {page}.");
        SmokeFailureException.ThrowUnless(result.Operations[2].Changed.Any(item => item.ToString().StartsWith(shape, StringComparison.Ordinal)), "The alias of the shape did not lead to " + shape + ".");
        SmokeFailureException.ThrowUnless(result.VersionBefore == state.VersionBefore && result.VersionAfter == deck.Version && deck.Version > state.VersionBefore, "The versions of the result are not those of the deck.");
        SmokeFailureException.ThrowUnless(AllText(deck).Contains("Two", StringComparison.Ordinal) && TextOf(state) == "Three", "The batch did not write its text.");
    }

    // The version never goes back: undo is a change of its own, and the change set tells which version it returned to.
    private static void Undo(State state)
    {
        using Presentation deck = state.Deck!;
        long version = deck.Version;
        ChangeSet? undone = deck.History!.Undo();
        SmokeFailureException.ThrowUnless(undone is not null, "There was nothing to undo.");
        SmokeFailureException.ThrowUnless(undone!.VersionBefore == state.VersionBefore && undone.VersionAfter == version, $"The change set went from version {undone.VersionBefore} to {undone.VersionAfter}.");
        SmokeFailureException.ThrowUnless(deck.Version == version + 1, $"The version after undo is {deck.Version} and not {version + 1}.");
        SmokeFailureException.ThrowUnless(deck.Slides.Count == 2 && AllText(deck) == state.TextBefore, "The text after undo is not that before the batch.");
    }

    // A slide with a part of every kind that a ref can name.
    private static Dictionary<string, string> BuildParts(Presentation deck)
    {
        const string Series = """{ "name": "North", "values": [4, 7, 3] }, { "name": "South", "values": [2, 5, 6], "type": "line", "axisGroup": "secondary" }""";
        ApplyResult result = Apply(deck, $$"""
            { "op": "addSlide", "layout": { "hint": "blank" }, "notes": "Said", "as": "s" },
            { "op": "addSlide", "layout": { "hint": "blank" }, "as": "t" },
            { "op": "addSection", "name": "First", "firstSlide": "$s", "as": "first" },
            { "op": "addSection", "name": "Second", "firstSlide": "$t", "as": "second" },
            { "op": "addShape", "parent": "$s", "kind": "textBox", "bounds": {{Box}}, "text": "Some text", "name": "Named", "as": "text" },
            { "op": "insertMath", "target": "$text", "latex": "E=mc^2", "as": "math" },
            { "op": "addTable", "parent": "$s", "bounds": {{Box}}, "rows": 2, "columns": 2, "as": "table" },
            { "op": "addPicture", "target": "$s", "source": { "dataUri": "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" }, "bounds": {{Box}}, "as": "picture" },
            { "op": "addChart", "slide": "$s", "bounds": {{Box}}, "type": "line", "title": "Sales", "legend": "top", "data": { "categories": ["a", "b", "c"], "series": [{{Series}}] }, "as": "line" },
            { "op": "setLegend", "target": "$line/chart", "visible": true, "hiddenEntries": [1] },
            { "op": "setDataLabels", "target": "$line/chart", "show": { "value": true } },
            { "op": "addTrendline", "target": "$line/chart/series:0", "type": "linear" },
            { "op": "setErrorBars", "target": "$line/chart/series:0", "direction": "y", "valueType": "fixed", "value": 1 },
            { "op": "setDataTable", "target": "$line/chart", "visible": true },
            { "op": "setChartLines", "target": "$line/chart", "upDownBars": { "visible": true } },
            { "op": "addChart", "slide": "$s", "bounds": {{Box}}, "type": "scatterWithMarkers", "data": { "series": [{ "name": "Points", "xValues": [1, 2], "values": [3, 4] }] }, "as": "scatter" },
            { "op": "setErrorBars", "target": "$scatter/chart/series:0", "direction": "x", "valueType": "fixed", "value": 1 },
            { "op": "addChart", "slide": "$s", "bounds": {{Box}}, "type": "column3D", "data": { "categories": ["a"], "series": [{ "name": "Solid", "values": [4] }] }, "as": "solid" },
            { "op": "addSmartArt", "target": "$s", "bounds": {{Box}}, "nodes": [{ "text": "Node" }], "as": "diagram" },
            { "op": "setTransition", "slides": ["$s"], "kind": "push" },
            { "op": "setAnimation", "target": "$text", "effect": "fade", "class": "entrance", "as": "effect" },
            { "op": "setAnimation", "target": "$table", "effect": "fade", "class": "entrance", "trigger": { "onShapeClick": "$text" } },
            { "op": "addActiveXControl", "parent": "$s", "kind": "windowsMediaPlayer", "bounds": {{Box}}, "allowActiveX": true },
            { "op": "addZoom", "parent": "$s", "kind": "summary", "target": ["$first", "$second"], "bounds": {{Box}}, "as": "zoom" },
            { "op": "addComment", "slide": "$s", "text": "Look", "author": { "name": "Smoke" }, "as": "comment" }
            """);
        _ = deck.EnsureHandoutMaster();
        Slide slide = deck.Slides[0];
        string page = ElementRef.Of(slide).ToString();
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["S"] = page,
            ["LAYOUT"] = ElementRef.Of(deck.Layouts[0]).ToString(),
            ["MASTER"] = ElementRef.Of(deck.Masters[0]).ToString(),
            ["NOTES"] = page.Replace("slide:", "notes:", StringComparison.Ordinal),
            ["SECTION"] = Created(result, 2).ToString(),
            ["IMAGE"] = "image:" + deck.Images[0].Id.ToString()[..8],
            ["TEXT"] = Created(result, 4).ToString(),
            ["MATH"] = Created(result, 5).ToString(),
            ["TABLE"] = Created(result, 6).ToString(),
            ["LINE"] = Created(result, 8).ToString(),
            ["SCATTER"] = Created(result, 15).ToString(),
            ["SOLID"] = Created(result, 17).ToString(),
            ["NODE"] = NodeOf(deck, Created(result, 18)),
            ["TIMENODE"] = page + "/timing/node:1",
            ["ZOOM"] = Created(result, 23).ToString(),
            ["COMMENT"] = Created(result, 24).ToString(),
        };
    }

    private static string NodeOf(Presentation deck, ElementRef frame)
    {
        var shape = (SmartArt.DiagramShape)frame.Resolve(deck).Node!;
        return ElementRef.Of(shape.Diagram.GetAllNodes()[0]).ToString();
    }

    private static string Expand(string form, Dictionary<string, string> names)
    {
        int end = form.IndexOf('/', StringComparison.Ordinal);
        string head = end < 0 ? form : form[..end];
        return names.TryGetValue(head, out string? value) ? value + form[head.Length..] : form;
    }

    private static ApplyResult Apply(Presentation deck, string operations)
    {
        RequestReadResult read = RequestReader.Read("""{ "ops": [""" + operations + "] }", OperationRegistry.Core);
        SmokeFailureException.ThrowUnless(read.Succeeded, "The request was not read: " + string.Join("; ", read.Errors.Select(static error => error.ToString())));
        ApplyResult result = deck.Apply(read.Request!.Operations, read.Request.Options);
        SmokeFailureException.ThrowUnless(result.Status == ApplyStatus.Applied, $"The batch is {result.Status}: " + string.Join("; ", result.Errors.Select(static error => error.ToString())));
        return result;
    }

    private static ElementRef Created(ApplyResult result, int index)
    {
        OperationResult operation = result.Operations[index];
        SmokeFailureException.ThrowUnless(operation.Created.Count > 0, $"The operation {index}, {operation.Op}, names nothing that it created.");
        return operation.Created[0];
    }

    private static string TextOf(State state)
    {
        return state.Box!.TextBody!.Paragraphs[0].Text;
    }

    private static string AllText(Presentation deck)
    {
        return string.Join('\n', deck.Slides.SelectMany(static slide => slide.Shapes.Shapes.OfType<Shapes.VectorShape>()).Select(static shape => string.Join('\n', shape.TextBody?.Paragraphs.Select(static paragraph => paragraph.Text) ?? [])));
    }

    private static string Start(JsonElement json)
    {
        string text = json.GetRawText();
        return text.Length > 200 ? text[..200] : text;
    }

    private sealed class State
    {
        // The findings of the default rules after the step "apply", in the order of the report. The deck: layouts that no slide uses, and no title in its properties. Each of the two slides: it has no
        // title, and the two placeholders that came with its layout are empty.
        public const string Findings = "PSL0701, PSL0704, PSL3801, PSL3802, PSL3802, PSL3801, PSL3802, PSL3802";

        public const string SchemaId = "https://heapsignal.github.io/PowerSharp/schemas/agent/deck-operation/1.0/deck-operation.schema.json";

        public Presentation? Deck { get; set; }

        public Shapes.VectorShape? Box { get; set; }

        public string TextBox { get; set; } = string.Empty;

        public string TextBefore { get; set; } = string.Empty;

        public long VersionBefore { get; set; }
    }
}
