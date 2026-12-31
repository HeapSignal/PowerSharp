// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.DocsSite;

/// <summary>Writes a batch of operations as a person would: one operation in a line, and a long one in lines that break between its members.</summary>
internal static class OperationsFormatter
{
    private const int Width = 130;

    // Items that are longer than this have a line of their own.
    private const int LongItem = 60;

    private static readonly JsonSerializerOptions s_text = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="ops">The operations. Null is an empty line.</param>
    public static string Format(IReadOnlyList<JsonObject?> ops)
    {
        var text = new StringBuilder("{\n  \"ops\": [\n");
        int left = ops.Count(static op => op is not null);
        foreach (JsonObject? op in ops)
        {
            if (op is not null)
            {
                string line = Compact(op);
                if (line.Length + 4 > Width)
                {
                    var lines = new Lines(4);
                    lines.Write("{ ");
                    lines.Fill(op, 6);
                    lines.Write(" }");
                    line = lines.ToString();
                }

                _ = text.Append("    ").Append(line).Append(--left > 0 ? "," : "");
            }

            _ = text.Append('\n');
        }

        return text.Append("  ]\n}\n").ToString();
    }

    private static string Compact(JsonNode? node)
    {
        return node switch
        {
            JsonObject { Count: 0 } => "{}",
            JsonObject o => "{ " + string.Join(", ", o.Select(static m => Name(m.Key) + Compact(m.Value))) + " }",
            JsonArray a => "[" + string.Join(", ", a.Select(Compact)) + "]",
            null => "null",
            _ => node.ToJsonString(s_text),
        };
    }

    private static string Name(string name)
    {
        return $"\"{name}\": ";
    }

    // Text that fills lines. What does not fit begins a new line, and what fits in no line is broken itself.
    private sealed class Lines(int start)
    {
        private readonly StringBuilder _text = new();
        private int _column = start;

        public void Write(string text)
        {
            _ = _text.Append(text);
            _column += text.Length;
        }

        public void Fill(JsonNode node, int indent)
        {
            (string Name, JsonNode? Value)[] items = node is JsonObject o ? [.. o.Select(static m => (OperationsFormatter.Name(m.Key), m.Value))] : [.. ((JsonArray)node).Select(static v => ("", v))];
            bool isList = node is JsonArray && items.Any(static i => i.Value is JsonObject or JsonArray && Compact(i.Value).Length > LongItem);
            for (int i = 0; i < items.Length; i++)
            {
                (string name, JsonNode? value) = items[i];
                string whole = name + Compact(value);
                // Room for the comma, or for what closes the operation.
                int room = Width - (i == items.Length - 1 ? 3 : 1);
                if (i > 0)
                {
                    Write(",");
                    int wanted = indent + whole.Length <= room || value is not (JsonObject or JsonArray) ? whole.Length : name.Length + 1;
                    if (isList || _column + 1 + wanted > room)
                    {
                        NewLine(indent);
                    }
                    else
                    {
                        Write(" ");
                    }
                }

                if (_column + whole.Length <= room || value is not (JsonObject or JsonArray))
                {
                    Write(whole);
                }
                else
                {
                    bool isArray = value is JsonArray;
                    Write(name + (isArray ? "[" : "{"));
                    NewLine(indent + 2);
                    Fill(value, indent + 2);
                    Write(isArray ? "]" : " }");
                }
            }
        }

        private void NewLine(int indent)
        {
            _ = _text.Append('\n').Append(' ', indent);
            _column = indent;
        }

        public override string ToString()
        {
            return _text.ToString();
        }
    }
}
