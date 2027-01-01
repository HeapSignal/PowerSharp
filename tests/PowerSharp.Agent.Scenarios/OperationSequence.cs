// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agent.Scenarios;

/// <summary>Applies operations one after the other and says what does not hold: a rejected one changes nothing, undo gives the state before, redo the one after, and the saved deck loads as it was.</summary>
internal sealed partial class OperationSequence
{
    private readonly OperationEngine _engine = new(OperationRegistry.Core);
    private readonly Presentation _deck;
    private readonly List<string> _applied = [];
    private State _state;

    internal OperationSequence(Presentation deck)
    {
        _deck = deck;
        _state = State.Of(deck);
    }

    /// <summary>Gets what was wrong: the kind, the operation and the difference.</summary>
    internal List<string> Findings { get; } = [];

    internal int AppliedCount => _applied.Count;

    internal string Log => string.Join('\n', _applied);

    /// <summary>Gets a value indicating whether the deck takes an operation, by a dry run without the checks.</summary>
    /// <param name="operation">The operation.</param>
    internal bool Takes(JsonObject operation)
    {
        try
        {
            return RequestReader.Read(new JsonObject { ["ops"] = new JsonArray(operation.DeepClone()) }.ToJsonString(), _engine.Registry).Request is { } request
                && _engine.Apply(_deck, request.Operations, request.Options with { Lint = false, DryRun = true, Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver }).Succeeded;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The checked call says what it is.
            return true;
        }
    }

    /// <summary>Applies an operation and checks it.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>Whether the deck can be used for more.</returns>
    internal bool Apply(JsonObject operation)
    {
        string name = operation["op"]!.GetValue<string>();
        string json = new JsonObject { ["ops"] = new JsonArray(operation.DeepClone()) }.ToJsonString();
        ApplyResult result;
        int sets = _deck.History!.ChangeSets.Count;
        try
        {
            RequestReadResult read = RequestReader.Read(json, _engine.Registry);
            if (read.Request is not { } request)
            {
                return true;
            }

            ApplyOptions options = request.Options with { Lint = false, Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver };
            long version = _deck.Version;
            ApplyResult trial = _engine.Apply(_deck, request.Operations, options with { DryRun = true });
            if (_deck.Version != version || _deck.History.ChangeSets.Count != sets || State.Difference(_state, State.Of(_deck)) is not null)
            {
                return Fail("dry-run", name, json, "version " + version + " -> " + _deck.Version + "\n" + State.Difference(_state, State.Of(_deck)));
            }

            result = _engine.Apply(_deck, request.Operations, options);
            if (trial.Succeeded != result.Succeeded)
            {
                _ = Fail("dry-run-status", name, json, trial.Status + " and " + result.Status + ": " + string.Join("; ", trial.Errors.Concat(result.Errors)));
            }
        }
        catch (Exception exception)
        {
            return Fail("throws", name, json, exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace);
        }

        if (result.Errors.FirstOrDefault(static error => error.Code.ToString() == "PSA3809") is { } unexpected)
        {
            _ = Fail("internal", name, json, unexpected.ToString());
        }

        try
        {
            var after = State.Of(_deck);
            if (result.Status != ApplyStatus.Applied)
            {
                return State.Difference(_state, after) is not { } changed || Fail("rejected-changed", name, json, changed);
            }

            _applied.Add(json);
            if (_deck.History!.CanUndo && result.VersionAfter != result.VersionBefore)
            {
                if (_deck.History.ChangeSets.Count != sets + 1 || _deck.Version != result.VersionAfter)
                {
                    _ = Fail("history", name, json, string.Join("; ", _deck.History.ChangeSets.Skip(sets).Select(static set => set.Label + " " + set.VersionBefore + "-" + set.VersionAfter)) + "; version " + result.VersionAfter + " -> " + _deck.Version);
                }

                while (_deck.History.ChangeSets.Count > sets && _deck.History.CanUndo)
                {
                    _ = _deck.History.Undo();
                }

                if (State.Difference(_state, State.Of(_deck)) is { } undone)
                {
                    return Fail("undo", name, json, undone);
                }

                while (_deck.History.CanRedo)
                {
                    _ = _deck.History.Redo();
                }

                if (State.Difference(after, State.Of(_deck)) is { } redone)
                {
                    return Fail("redo", name, json, redone);
                }
            }

            _state = after;
            return true;
        }
        catch (Exception exception)
        {
            return Fail("unusable", name, json, exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace);
        }
    }

    /// <summary>Loads the saved deck and compares.</summary>
    /// <param name="checksSchema">Whether the parts are checked against the schemas of the standard.</param>
    internal void Reload(bool checksSchema)
    {
        string last = _applied.Count == 0 ? "nothing" : JsonNode.Parse(_applied[^1])!["ops"]![0]!["op"]!.GetValue<string>();
        string step = "save";
        try
        {
            using var file = new MemoryStream(_state.File);
            step = "load";
            using var again = Presentation.Load(file, new LoadOptions { EnableHistory = true, TimeProvider = new PowerSharp.Testing.TestClock() });
            if (again.LoadReport.Repairs.Count > 0)
            {
                _ = Fail("repair", last, string.Empty, string.Join("; ", again.LoadReport.Repairs.Select(static repair => repair.Code + " " + repair.PartName + " " + repair.Description)));
            }

            step = "describe";
            var loaded = State.Of(again);
            if (State.ViewDifference(_state.OfFile(), loaded.OfFile()) is { } view)
            {
                _ = Fail("reload-view", last, string.Empty, view + "\n" + Log);
            }

            if (State.DanglingParts(_state.File) is { } dangling)
            {
                _ = Fail("dangling", last, string.Empty, dangling);
            }

            step = "validate";
            string[] problems = [.. again.ValidateModel().Select(static issue => issue.ToString())];
            if (problems.Length > 0)
            {
                _ = Fail("model", last, string.Empty, string.Join("\n", problems));
            }

            if (checksSchema)
            {
                file.Position = 0;
                SchemaValidationResult schema = SchemaValidator.ValidatePackage(file);

                // The published schema of the monikers in comments declares no element for their content.
                string[] errors = [.. schema.Findings.Where(static finding => !finding.Message.EndsWith("element is not declared.", StringComparison.Ordinal)).Select(static finding => finding.ToString()!)];
                if (errors.Length > 0)
                {
                    _ = Fail("schema", last, string.Empty, string.Join("\n", errors.Take(5)));
                }
            }
        }
        catch (Exception exception)
        {
            _ = Fail(step, last, string.Empty, exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace);
        }
    }

    private bool Fail(string kind, string operation, string json, string detail)
    {
        Findings.Add(kind + " " + operation + "\n" + json + "\n" + detail);
        return kind == "internal";
    }

    /// <summary>What a person has: the view of the deck and the file.</summary>
    internal sealed partial record State(string View, byte[] File)
    {
        private const int MaxDifference = 1_500;

        internal static State Of(Presentation deck)
        {
            // The view is that after the save, which writes the scale of texts and the drawings of diagrams into the model.
            byte[] file = ScenarioDecks.Save(deck);
            JsonObject view = JsonNode.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson())!.AsObject();
            _ = view.Remove("version") && view.Remove("etag");
            _ = view["deck"]!.AsObject().Remove("package");

            // An image that nothing uses stays in the collection, which has no version, and is not written.
            if (view["deck"]!["images"] is JsonArray images)
            {
                _ = images.RemoveAll(static image => image!["usedBy"] is JsonArray { Count: 0 });
                if (images.Count == 0)
                {
                    _ = view["deck"]!.AsObject().Remove("images");
                }
            }

            // The duration of a sound is told as soon as something asked for it, which reads the whole sound.
            return new State(Duration().Replace(ScenarioJson.Write(view), "$1"), file);
        }

        /// <summary>Gives the state without what a file has no place for, or gives anew: the numbers in the refs of sections and comments, the text that fields show, a link that lost its
        /// target, the settings of another kind of slide show, the format of the file, and the markup that a read keeps next to what it understood.</summary>
        internal State OfFile()
        {
            // A name with a line break of text has none in a file.
            JsonNode view = JsonNode.Parse(View.Replace("\\u000B", " ", StringComparison.Ordinal).Replace("_x000B_", " ", StringComparison.Ordinal).Replace('\uFFFD', ' '))!;
            _ = view["deck"]!.AsObject().Remove("format");
            _ = view["deck"]!["slideShow"] is JsonObject show && show.Remove("showScrollbar") | show.Remove("kioskRestartSeconds");
            Reduce(view);
            return this with { View = ScenarioJson.Write(view.AsObject()) };
        }

        private static void Reduce(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject members:
                    _ = members.Remove("preserved") | members.Remove("unknownExtensions") | members.Remove("alternateContent");
                    if (members["fields"] is JsonArray)
                    {
                        _ = members.Remove("text") | members.Remove("fields") | members.Remove("runs");
                    }

                    if (members["hyperlinks"] is JsonArray links)
                    {
                        _ = links.RemoveAll(static link => (string?)link!["action"] == "none");
                        if (links.Count == 0)
                        {
                            _ = members.Remove("hyperlinks");
                        }
                    }

                    if ((string?)(members["hyperlink"] as JsonObject)?["action"] == "none")
                    {
                        _ = members.Remove("hyperlink");
                    }

                    foreach ((string name, JsonNode? member) in members.ToArray())
                    {
                        if (name == "title" && member is JsonValue title && title.TryGetValue(out string? words))
                        {
                            // The number of the slide can be a part of it.
                            members[name] = string.Concat(words.Where(static c => !char.IsAsciiDigit(c)));
                            continue;
                        }

                        if (member is JsonValue value && value.TryGetValue(out string? text) && (text.StartsWith("section:", StringComparison.Ordinal) || text.Contains("/comment:", StringComparison.Ordinal)))
                        {
                            members[name] = "numbered";
                        }
                        else
                        {
                            Reduce(member);
                        }
                    }

                    break;
                case JsonArray items:
                    foreach (JsonNode? item in items)
                    {
                        Reduce(item);
                    }

                    break;
            }
        }

        [GeneratedRegex("(\"size\": [0-9]+),\\s+\"duration\": [0-9.]+")]
        private static partial Regex Duration();

        internal static string? Difference(State before, State after)
        {
            return ViewDifference(before, after) ?? (before.File.AsSpan().SequenceEqual(after.File) ? null : FileDifference(before.File, after.File));
        }

        internal static string? ViewDifference(State before, State after)
        {
            return before.View == after.View ? null : Shorten(UnifiedDiff.Create(before.View, after.View, "view before", "view after"));
        }

        // Parts that no relationship leads to, and relationships whose part is not there.
        internal static string? DanglingParts(byte[] file)
        {
            using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            var names = archive.Entries.Select(static entry => "/" + entry.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var problems = new List<string>();
            foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
            {
                string owner = "/" + entry.FullName.Replace("_rels/", string.Empty, StringComparison.Ordinal)[..^".rels".Length];
                using Stream stream = entry.Open();
                foreach (System.Xml.Linq.XElement link in System.Xml.Linq.XDocument.Load(stream).Root!.Elements().Where(static link => (string?)link.Attribute("TargetMode") != "External"))
                {
                    string target = new Uri(new Uri("http://x" + owner), (string)link.Attribute("Target")!).AbsolutePath;
                    target = Uri.UnescapeDataString(target);
                    _ = reached.Add(target);
                    if (!names.Contains(target))
                    {
                        problems.Add(owner + " leads to " + target);
                    }
                }
            }

            problems.AddRange(names.Where(name => !name.EndsWith(".rels", StringComparison.Ordinal) && name != "/[Content_Types].xml" && !reached.Contains(name)).Select(static name => "nothing leads to " + name));
            return problems.Count == 0 ? null : string.Join("; ", problems);
        }

        private static string? FileDifference(byte[] before, byte[] after)
        {
            SortedDictionary<string, string> left = Parts(before);
            SortedDictionary<string, string> right = Parts(after);
            string? name = left.Keys.Union(right.Keys).Order(StringComparer.Ordinal).FirstOrDefault(key => left.GetValueOrDefault(key) != right.GetValueOrDefault(key));
            return name is null ? null : Shorten(UnifiedDiff.Create(left.GetValueOrDefault(name) ?? string.Empty, right.GetValueOrDefault(name) ?? string.Empty, name + " before", name + " after"));
        }

        private static SortedDictionary<string, string> Parts(byte[] file)
        {
            var parts = new SortedDictionary<string, string>(StringComparer.Ordinal);
            Add(parts, file, string.Empty);
            return parts;
        }

        private static void Add(SortedDictionary<string, string> parts, byte[] file, string prefix)
        {
            using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream stream = entry.Open();
                if (Path.GetExtension(entry.FullName) is ".xml" or ".rels")
                {
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    parts.Add(prefix + entry.FullName, CanonicalXmlWriter.Write(reader.ReadToEnd()));
                }
                else if (Path.GetExtension(entry.FullName) is ".xlsx")
                {
                    using var workbook = new MemoryStream();
                    stream.CopyTo(workbook);
                    Add(parts, workbook.ToArray(), prefix + entry.FullName + "!");
                }
                else
                {
                    parts.Add(prefix + entry.FullName, Convert.ToHexStringLower(SHA256.HashData(stream)));
                }
            }
        }

        private static string Shorten(string text)
        {
            return text.Length <= MaxDifference ? text : text[..MaxDifference];
        }
    }
}
