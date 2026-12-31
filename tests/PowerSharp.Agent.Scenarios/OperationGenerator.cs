// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agent.Scenarios;

/// <summary>
/// Makes operations from the examples and the schemas of a registry: an example whose refs are those of a deck, with optional members added, left out and changed. The same seed gives the same operations.
/// </summary>
internal sealed partial class OperationGenerator(Random random, OperationRegistry registry)
{
    private const string Picture = "photo-40x30.png";
    private static readonly string[] s_texts = ["", "Plain", "Grüße, 数据 & <b>\"x\"</b>", "a\nb\nc", "\uD83D\uDE00 smile", "  spaces  ", "tab\tand\u000Bbreak", new('w', 300)];
    private static readonly string[] s_colors = ["#1E3C6E", "accent2", "red", "bg1"];
    private static readonly string[] s_lengths = ["1in", "0", "-1in", "72pt", "50%", "3000000emu", "0.5cm"];

    private readonly OperationDescriptor[] _operations = [.. registry.Operations.Where(static operation => !operation.IsReadOnly)];
    private Dictionary<string, List<string>> _refs = [];
    private string[] _all = [];
    private JsonObject _definitions = [];

    /// <summary>Gets or sets the names of the operations that are made; all without it.</summary>
    internal HashSet<string>? Only { get; init; }

    /// <summary>Makes an operation for a deck.</summary>
    /// <param name="deck">The deck whose refs it uses.</param>
    internal JsonObject Next(Presentation deck)
    {
        OperationDescriptor operation;
        do
        {
            operation = _operations[random.Next(_operations.Length)];
        }
        while (Only?.Contains(operation.Name) == false);

        return Again(deck, operation.Name);
    }

    /// <summary>Makes another operation of the same kind.</summary>
    /// <param name="deck">The deck whose refs it uses.</param>
    /// <param name="name">The name of the operation.</param>
    internal JsonObject Again(Presentation deck, string name)
    {
        ReadRefs(deck);
        OperationDescriptor operation = _operations.First(operation => operation.Name == name);
        JsonObject schema = JsonObject.Create(operation.GetSchema())!;
        _definitions = schema["$defs"] as JsonObject ?? [];
        JsonObject made = schema["examples"] is JsonArray { Count: > 0 } examples
            ? examples[random.Next(examples.Count)]!.DeepClone().AsObject()
            : new JsonObject { ["op"] = operation.Name };
        var members = (JsonObject)schema["properties"]!;
        foreach (string required in (schema["required"] as JsonArray ?? []).Select(static item => item!.GetValue<string>()).Where(item => !made.ContainsKey(item)))
        {
            made[required] = Make(required, members[required], 0);
        }

        foreach ((string key, JsonNode? member) in members.Where(static member => member.Key is not ("op" or "id" or "as" or "overrideLocks")))
        {
            if (!made.ContainsKey(key) && random.Next(5) == 0)
            {
                made[key] = Make(key, member, 0);
            }
            else if (made.ContainsKey(key) && random.Next(8) == 0)
            {
                made[key] = Make(key, member, 0);
            }
        }

        made = (JsonObject)Aim(made, string.Empty)!;
        if (operation.Name is "addMedia" or "replaceMedia")
        {
            made["source"] = new JsonObject { ["dataUri"] = "data:audio/wav;base64,UklGRiwAAABXQVZFZm10IBAAAAABAAEAQB8AAEAfAAABAAgAZGF0YQgAAACAgICAgICAgA==" };
            if (operation.Name is "addMedia")
            {
                made["kind"] = "audio";
            }
        }

        if (members.ContainsKey("overrideLocks") && random.Next(3) == 0)
        {
            made["overrideLocks"] = true;
        }

        return made;
    }

    /// <summary>Makes each example of each operation for a deck, once as it is and once for each of its texts with <paramref name="character"/> at the end.</summary>
    /// <param name="deck">The deck whose refs are used.</param>
    /// <param name="character">What is added to a text.</param>
    internal IEnumerable<(JsonObject Example, IReadOnlyList<JsonObject> Changed)> WithCharacter(Presentation deck, string character)
    {
        ReadRefs(deck);
        foreach (OperationDescriptor operation in _operations.Where(operation => Only?.Contains(operation.Name) != false))
        {
            foreach (JsonNode? example in JsonObject.Create(operation.GetSchema())!["examples"] as JsonArray ?? [])
            {
                var made = (JsonObject)Aim(example, string.Empty)!;
                var changed = new List<JsonObject>();
                int count = Texts(made).Count();
                for (int i = 0; i < count; i++)
                {
                    var copy = (JsonObject)made.DeepClone();
                    JsonValue text = Texts(copy).ElementAt(i);
                    text.ReplaceWith(text.GetValue<string>() + character);
                    changed.Add(copy);
                }

                yield return (made, changed);
            }
        }
    }

    private static IEnumerable<JsonValue> Texts(JsonNode? node)
    {
        return node switch
        {
            JsonObject members => members.Where(static member => member.Key is not ("op" or "as" or "dataUri" or "path")).SelectMany(static member => Texts(member.Value)),
            JsonArray items => items.SelectMany(Texts),
            JsonValue value when value.GetValueKind() == JsonValueKind.String && !RefForm().IsMatch(value.GetValue<string>()) => [value],
            _ => [],
        };
    }

    [GeneratedRegex("^(?:slide|master|layout|section|show|image|comment|part|notes|handout|deck|theme)(?::[0-9A-Za-z_-]+)?(?:[/@].*)?$")]
    private static partial Regex RefForm();

    [GeneratedRegex("^slide:[0-9]+/shape:[0-9]+(/.+)$")]
    private static partial Regex PartOfShape();

    [GeneratedRegex("[0-9]+|\\{[0-9A-Fa-f-]+\\}")]
    private static partial Regex Number();

    private static string KindOf(string reference)
    {
        return Number().Replace(reference, "0");
    }

    private void ReadRefs(Presentation deck)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        Collect(JsonNode.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson()), found);
        _refs = found.GroupBy(KindOf, StringComparer.Ordinal).ToDictionary(static group => group.Key, static group => group.Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        _all = [.. found.Order(StringComparer.Ordinal)];
    }

    private static void Collect(JsonNode? node, HashSet<string> found)
    {
        switch (node)
        {
            case JsonObject members:
                foreach ((_, JsonNode? member) in members)
                {
                    Collect(member, found);
                }

                break;
            case JsonArray items:
                foreach (JsonNode? item in items)
                {
                    Collect(item, found);
                }

                break;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String && RefForm().IsMatch(value.GetValue<string>()):
                _ = found.Add(value.GetValue<string>());
                break;
        }
    }

    // Puts a ref of the deck in the place of each ref of an example.
    private JsonNode? Aim(JsonNode? node, string name)
    {
        switch (node)
        {
            case JsonObject members when name is "source" or "icon" or "poster" or "preview" or "image" && members["path"] is not null:
                return Source(name);
            case JsonObject members:
                return new JsonObject(members.Select(member => KeyValuePair.Create(member.Key, Aim(member.Value, member.Key))));
            case JsonArray items:
                return new JsonArray([.. items.Select(item => Aim(item, name))]);
            case JsonValue value when value.GetValueKind() == JsonValueKind.String && RefForm().IsMatch(value.GetValue<string>()):
                return RefLike(value.GetValue<string>());
            default:
                return node?.DeepClone();
        }
    }

    private string RefLike(string example)
    {
        if (_all.Length == 0 || random.Next(20) == 0)
        {
            return example;
        }

        // The view does not list the cells of a table and the parts of a chart.
        if (!_refs.ContainsKey(KindOf(example)) && PartOfShape().Match(example) is { Success: true } part && _refs.TryGetValue("slide:0/shape:0", out List<string>? shapes))
        {
            return Pick(shapes) + part.Groups[1].Value;
        }

        return random.Next(12) != 0 && _refs.TryGetValue(KindOf(example), out List<string>? same) ? Pick(same) : Pick(_all);
    }

    private static JsonObject Source(string name)
    {
        return name == "source" ? new JsonObject { ["dataUri"] = "data:image/png;base64," + Convert.ToBase64String(ScenarioImages.Read(Picture)!.Value.Span) } : new JsonObject { ["path"] = Picture };
    }

    private JsonNode? Make(string name, JsonNode? schema, int depth)
    {
        if (schema is not JsonObject form)
        {
            return JsonValue.Create(Pick(s_texts));
        }

        if (form["$ref"] is { } link)
        {
            string definition = link.GetValue<string>()["#/$defs/".Length..];
            return definition switch
            {
                "lengthValue" => Pick(s_lengths),
                "colorValue" => Pick(s_colors),
                "boundsValue" => new JsonObject { ["x"] = Pick(s_lengths), ["y"] = Pick(s_lengths), ["width"] = "2in", ["height"] = Pick(s_lengths[..2]) },
                _ => Make(definition, _definitions[definition], depth),
            };
        }

        if (form["const"] is { } constant)
        {
            return constant.DeepClone();
        }

        if (form["enum"] is JsonArray values)
        {
            return values[random.Next(values.Count)]?.DeepClone();
        }

        if ((form["anyOf"] ?? form["oneOf"]) is JsonArray any)
        {
            return Make(name, any[random.Next(any.Count)], depth);
        }

        string type = form["type"] switch
        {
            JsonArray types => types[random.Next(8) == 0 ? types.Count - 1 : 0]!.GetValue<string>(),
            { } one => one.GetValue<string>(),
            _ => "string",
        };
        switch (type)
        {
            case "null":
                return null;
            case "boolean":
                return random.Next(2) == 0;
            case "integer":
                return (long)Number(form, true);
            case "number":
                return Number(form, false);
            case "array":
                int most = Math.Min(form["maxItems"]?.GetValue<int>() ?? 3, 3);
                int least = Math.Min(form["minItems"]?.GetValue<int>() ?? 0, 4);
                return new JsonArray([.. Enumerable.Range(0, random.Next(least, Math.Max(least, most) + 1)).Select(_ => Make(name, form["items"], depth + 1))]);
            case "object":
                if (name is "source" or "icon" or "poster" or "preview" or "image" or "file" && ((form["properties"] as JsonObject)?.ContainsKey("dataUri") ?? false))
                {
                    return Source(name);
                }

                var made = new JsonObject();
                HashSet<string> required = [.. (form["required"] as JsonArray ?? []).Select(static item => item!.GetValue<string>())];
                foreach ((string member, JsonNode? part) in form["properties"] as JsonObject ?? [])
                {
                    if (required.Contains(member) || random.Next(depth > 3 ? 8 : 3) == 0)
                    {
                        made[member] = Make(member, part, depth + 1);
                    }
                }

                return made;
            default:
                return name switch
                {
                    "target" or "targets" or "shape" or "parent" or "anchor" or "from" or "to" or "before" or "after" => Pick(_all.Length == 0 ? ["deck"] : _all),
                    "slide" or "slides" or "firstSlide" => RefLike("slide:256"),
                    "layout" => RefLike("layout:0"),
                    "master" => RefLike("master:0"),
                    "color" or "foreground" or "background" => Pick(s_colors),
                    "url" => "https://example.com/a b?q=ü",
                    _ => Pick(s_texts),
                };
        }
    }

    private double Number(JsonObject form, bool isWhole)
    {
        double low = form["minimum"]?.GetValue<double>() ?? -5;
        double high = form["maximum"]?.GetValue<double>() ?? Math.Max(low, 0) + 400;
        double value = random.Next(6) switch
        {
            0 => low,
            1 => high,
            2 => Math.Clamp(0, low, high),
            _ => low + (Math.Min(high - low, 500) * random.NextDouble()),
        };
        return isWhole ? Math.Clamp(Math.Round(value), -1e15, 1e15) : Math.Round(value, 3);
    }

    private T Pick<T>(IReadOnlyList<T> items)
    {
        return items[random.Next(items.Count)];
    }
}
