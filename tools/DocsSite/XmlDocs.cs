// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.DocsSite;

/// <summary>The XML documentation of the assemblies, and its text as HTML.</summary>
internal sealed partial class XmlDocs
{
    private readonly Dictionary<string, XElement> _members = new(StringComparer.Ordinal);

    /// <summary>Gives the address of a documentation ID, or nothing when the site has no page for it.</summary>
    public Func<string, string?> Resolve { get; set; } = static _ => null;

    public void Load(string file)
    {
        foreach (XElement member in XDocument.Load(file, System.Xml.Linq.LoadOptions.PreserveWhitespace).Descendants("member"))
        {
            _members[(string)member.Attribute("name")!] = member;
        }
    }

    public string Html(string id, string part)
    {
        return _members.TryGetValue(id, out XElement? member) && member.Element(part) is { } element ? Html(element).Trim() : "";
    }

    public string Text(string id, string part)
    {
        return Tags().Replace(Html(id, part), "").Trim();
    }

    public IEnumerable<(string Name, string Html)> Named(string id, string part, string attribute)
    {
        return _members.TryGetValue(id, out XElement? member) ? member.Elements(part).Select(element => ((string?)element.Attribute(attribute) ?? "", Html(element).Trim())) : [];
    }

    /// <summary>The documentation ID of a type or member (ECMA-334, annex D).</summary>
    public static string Id(MemberInfo member)
    {
        return member switch
        {
            Type type => "T:" + Name(type),
            MethodBase method => "M:" + Name(method.DeclaringType!) + "." + method.Name.Replace('.', '#') + (method.IsGenericMethod ? string.Create(CultureInfo.InvariantCulture, $"``{method.GetGenericArguments().Length}") : "")
                + Parameters(method.GetParameters()) + (method.Name is "op_Implicit" or "op_Explicit" ? "~" + Reference(((MethodInfo)method).ReturnType) : ""),
            PropertyInfo property => "P:" + Name(property.DeclaringType!) + "." + property.Name + Parameters(property.GetIndexParameters()),
            EventInfo @event => "E:" + Name(@event.DeclaringType!) + "." + @event.Name,
            _ => "F:" + Name(member.DeclaringType!) + "." + member.Name,
        };
    }

    private static string Name(Type type)
    {
        return type.FullName!.Replace('+', '.');
    }

    private static string Parameters(ParameterInfo[] parameters)
    {
        return parameters.Length == 0 ? "" : "(" + string.Join(",", parameters.Select(static p => Reference(p.ParameterType))) + ")";
    }

    private static string Reference(Type type)
    {
        if (type.IsGenericParameter)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(type.DeclaringMethod is null ? "`" : "``")}{type.GenericParameterPosition}");
        }

        if (type.IsByRef)
        {
            return Reference(type.GetElementType()!) + "@";
        }

        if (type.IsPointer)
        {
            return Reference(type.GetElementType()!) + "*";
        }

        if (type.IsArray)
        {
            return Reference(type.GetElementType()!) + (type.GetArrayRank() == 1 ? "[]" : "[" + string.Join(",", Enumerable.Repeat("0:", type.GetArrayRank())) + "]");
        }

        if (!type.IsGenericType)
        {
            return Name(type);
        }

        // The arguments of the outer types come first in the list of a nested type.
        var arguments = new Queue<Type>(type.GetGenericArguments());
        var text = new StringBuilder();
        foreach (string piece in Name(type.GetGenericTypeDefinition()).Split('.'))
        {
            int tick = piece.IndexOf('`', StringComparison.Ordinal);
            _ = text.Append(text.Length == 0 ? "" : ".").Append(tick < 0 ? piece : piece[..tick]);
            if (tick >= 0)
            {
                int count = int.Parse(piece.AsSpan(tick + 1), CultureInfo.InvariantCulture);
                _ = text.Append('{').AppendJoin(',', Enumerable.Range(0, count).Select(_ => Reference(arguments.Dequeue()))).Append('}');
            }
        }

        return text.ToString();
    }

    private string Html(XElement element)
    {
        var html = new StringBuilder();
        foreach (XNode node in element.Nodes())
        {
            if (node is XText text)
            {
                _ = html.Append(MarkdownHtml.Escape(Spaces().Replace(text.Value, " ")));
            }
            else if (node is XElement child)
            {
                _ = html.Append(child.Name.LocalName switch
                {
                    "see" or "seealso" => Link(child),
                    "c" or "paramref" or "typeparamref" => "<code>" + MarkdownHtml.Escape((string?)child.Attribute("name") ?? child.Value) + "</code>",
                    "para" => "<p>" + Html(child).Trim() + "</p>",
                    "code" => MarkdownHtml.CodeBlock(Unindent(child.Value), "csharp"),
                    "list" => "<ul>" + string.Concat(child.Elements("item").Select(item => "<li>" + Html(item).Trim() + "</li>")) + "</ul>",
                    "term" => "<strong>" + Html(child).Trim() + "</strong> ",
                    _ => Html(child),
                });
            }
        }

        return ProjectNotes().Replace(html.ToString(), "");
    }

    private string Link(XElement see)
    {
        if ((string?)see.Attribute("langword") is { } word)
        {
            return "<code>" + MarkdownHtml.Escape(word) + "</code>";
        }

        if ((string?)see.Attribute("href") is { } address)
        {
            return $"<a href=\"{MarkdownHtml.Escape(address)}\">{MarkdownHtml.Escape(see.Value.Length == 0 ? address : see.Value)}</a>";
        }

        string id = (string?)see.Attribute("cref") ?? "";
        string label = see.Value.Length > 0 ? see.Value : Label(id);
        return Resolve(id) is { } target ? $"<a href=\"{MarkdownHtml.Escape(target)}\"><code>{MarkdownHtml.Escape(label)}</code></a>" : $"<code>{MarkdownHtml.Escape(label)}</code>";
    }

    // T:A.B.C -> C, M:A.B.C.Do(System.String) -> C.Do
    private static string Label(string id)
    {
        string name = Ticks().Replace(id.Length > 2 ? id[2..].Split('(')[0] : id, "");
        string[] parts = name.Split('.');
        string last = parts[^1] == "#ctor" ? parts[^2] : parts[^1];
        return id.StartsWith("T:", StringComparison.Ordinal) || parts.Length < 2 || parts[^1] == "#ctor" || id.StartsWith('!') ? last : parts[^2] + "." + last;
    }

    private static string Unindent(string code)
    {
        string[] lines = code.ReplaceLineEndings("\n").Trim('\n').TrimEnd().Split('\n');
        int indent = lines.Where(static line => line.Trim().Length > 0).Select(static line => line.Length - line.TrimStart().Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', lines.Select(line => line.Length >= indent ? line[indent..] : ""));
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>A remark in parentheses that names a requirement, a task or a chapter: it is for the people who work on PowerSharp, not for its readers.</summary>
    [GeneratedRegex(@"\s*\((?=[^()]*(?:\bspec \d|\b(?:FR|NFR|TR|INV|ADR|AP)-[A-Z0-9]|\bD-\d|\bT\d\d\.\d\d))[^()<>]*\)")]
    public static partial Regex ProjectNotes();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"`+\d+")]
    private static partial Regex Ticks();
}
