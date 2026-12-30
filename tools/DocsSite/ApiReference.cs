// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace PowerSharp.DocsSite;

/// <summary>A page of the reference.</summary>
/// <param name="Path">Its file on the site.</param>
/// <param name="Name">What the lists and the search call it.</param>
/// <param name="Namespace">Its namespace.</param>
/// <param name="Kind">class, record, struct, interface, enum, delegate or static class.</param>
/// <param name="Summary">Its first sentence, as text.</param>
internal sealed record ApiPage(string Path, string Name, string Namespace, string Package, string Kind, string Summary, string Html, IReadOnlyList<Heading> Headings, IReadOnlyList<string> Members);

/// <summary>The reference of the public API, from the built assemblies and their XML documentation: a page for each public type.</summary>
internal sealed class ApiReference
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly Dictionary<Type, string> s_words = new()
    {
        [typeof(void)] = "void",
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(sbyte)] = "sbyte",
        [typeof(char)] = "char",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(float)] = "float",
        [typeof(double)] = "double",
        [typeof(decimal)] = "decimal",
        [typeof(string)] = "string",
        [typeof(object)] = "object",
    };

    private readonly XmlDocs _docs = new();
    private readonly Dictionary<string, string> _addresses = new(StringComparer.Ordinal);
    private readonly NullabilityInfoContext _nullability = new();
    private readonly ILookup<Type, MethodInfo> _extensions;
    private readonly List<Type> _types;

    public ApiReference(IEnumerable<Assembly> assemblies)
    {
        _types = [.. assemblies.SelectMany(static a => a.GetExportedTypes()).Where(static t => !IsHidden(t)).OrderBy(static t => t.Namespace, StringComparer.Ordinal).ThenBy(static t => Short(t), StringComparer.Ordinal)];
        foreach (Assembly assembly in _types.Select(static t => t.Assembly).Distinct())
        {
            _docs.Load(Path.ChangeExtension(assembly.Location, ".xml"));
        }

        foreach (Type type in _types)
        {
            _addresses[XmlDocs.Id(type)] = File(type);
            foreach ((MemberInfo member, string anchor) in Anchors(type))
            {
                _addresses[XmlDocs.Id(member)] = File(type) + "#" + anchor;
            }
        }

        _docs.Resolve = id => _addresses.TryGetValue(id, out string? address) ? "../../" + address : null;
        _extensions = _types.Where(static t => t.IsAbstract && t.IsSealed).SelectMany(static t => t.GetMethods(Declared)).Where(static m => m.IsPublic && m.IsDefined(typeof(ExtensionAttribute), false))
            .ToLookup(static m => Definition(m.GetParameters()[0].ParameterType));
    }

    /// <summary>The address of a type by its full name, for the links of the guides.</summary>
    public string? Find(string fullName)
    {
        return _addresses.GetValueOrDefault("T:" + fullName);
    }

    public IEnumerable<ApiPage> Pages()
    {
        return _types.Select(Page);
    }

    private static Type Definition(Type type)
    {
        return type.IsGenericType ? type.GetGenericTypeDefinition() : type;
    }

    private static bool IsHidden(MemberInfo member)
    {
        return member.IsDefined(typeof(CompilerGeneratedAttribute), false) || member.Name.Contains('<', StringComparison.Ordinal);
    }

    private static string File(Type type)
    {
        return $"api/{type.Namespace}/{Short(type).Replace('<', '-').Replace(">", "", StringComparison.Ordinal).Replace(", ", "-", StringComparison.Ordinal)}.html";
    }

    // Outer.Inner<T>
    private static string Short(Type type)
    {
        string name = type.Name.Split('`')[0];
        int outer = type.DeclaringType?.GetGenericArguments().Length ?? 0;
        Type[] own = [.. type.GetGenericArguments().Skip(outer)];
        return (type.DeclaringType is null ? "" : Short(type.DeclaringType) + ".") + name + (own.Length == 0 ? "" : "<" + string.Join(", ", own.Select(static a => a.Name)) + ">");
    }

    private static bool IsRecord(Type type)
    {
        return type.GetMethod("<Clone>$", Declared) is not null || (type.IsValueType && type.GetMethod("PrintMembers", Declared) is not null);
    }

    private static string Kind(Type type)
    {
        return type switch
        {
            { IsEnum: true } => "enum",
            { IsInterface: true } => "interface",
            _ when typeof(Delegate).IsAssignableFrom(type) => "delegate",
            { IsValueType: true } => IsRecord(type) ? "record struct" : "struct",
            { IsAbstract: true, IsSealed: true } => "static class",
            _ => IsRecord(type) ? "record" : "class",
        };
    }

    private static bool IsVisible(MethodBase? method)
    {
        return method is { IsPublic: true } or { IsFamily: true } or { IsFamilyOrAssembly: true };
    }

    private static List<MemberInfo> Members(Type type)
    {
        bool record = IsRecord(type);
        var members = new List<MemberInfo>();
        members.AddRange(type.GetConstructors(Declared).Where(static c => IsVisible(c) && !c.IsStatic));
        members.AddRange(type.GetFields(Declared).Where(static f => (f.IsPublic || f.IsFamily) && !f.IsSpecialName));
        members.AddRange(type.GetProperties(Declared).Where(p => (IsVisible(p.GetMethod) || IsVisible(p.SetMethod)) && !(record && p.Name == "EqualityContract")));
        members.AddRange(type.GetEvents(Declared).Where(static e => IsVisible(e.AddMethod)));
        // What the compiler writes for a record, and the usual overrides, say nothing about the type.
        members.AddRange(type.GetMethods(Declared).Where(m => IsVisible(m) && (!m.IsSpecialName || (m.Name.StartsWith("op_", StringComparison.Ordinal) && m.Name is not ("op_Equality" or "op_Inequality")))
            && m.Name is not ("Equals" or "GetHashCode" or "ToString" or "PrintMembers" or "Finalize") && !(record && m.Name == "Deconstruct") && !m.IsPrivate));
        return [.. members.Where(static m => !IsHidden(m) || m is PropertyInfo or ConstructorInfo).Where(static m => !m.Name.Contains('<', StringComparison.Ordinal))];
    }

    private static IEnumerable<(MemberInfo Member, string Anchor)> Anchors(Type type)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (MemberInfo member in Members(type))
        {
            string name = member is ConstructorInfo ? "ctor" : member.Name;
            int count = seen[name] = seen.GetValueOrDefault(name) + 1;
            yield return (member, count == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}-{count}"));
        }
    }

    private ApiPage Page(Type type)
    {
        string id = XmlDocs.Id(type);
        var html = new StringBuilder();
        var headings = new List<Heading>();
        var names = new List<string>();
        _ = html.Append(CultureInfo.InvariantCulture, $"<p class=\"lead\">{_docs.Html(id, "summary")}</p>\n");
        _ = html.Append(CultureInfo.InvariantCulture, $"<p class=\"facts\"><span>Package <code>{type.Assembly.GetName().Name}</code></span> <span>Namespace <a href=\"../index.html#{type.Namespace}\"><code>{type.Namespace}</code></a></span></p>\n");
        _ = html.Append(MarkdownHtml.CodeBlock(Declaration(type), "csharp"));
        Section(html, "p", _docs.Html(id, "remarks"));
        (MemberInfo Member, string Anchor)[] members = [.. Anchors(type)];
        if (type.IsEnum)
        {
            Head(html, headings, "values", "Values");
            _ = html.Append(MarkdownHtml.TableStart("Name", "Meaning") + "<thead><tr><th scope=\"col\">Name</th><th scope=\"col\">Meaning</th></tr></thead><tbody>");
            foreach ((MemberInfo member, string anchor) in members)
            {
                names.Add(member.Name);
                _ = html.Append(CultureInfo.InvariantCulture, $"<tr id=\"{anchor}\"><td><code>{member.Name}</code></td><td>{_docs.Html(XmlDocs.Id(member), "summary")}</td></tr>\n");
            }

            _ = html.Append("</tbody></table></div>\n");
        }
        else if (!typeof(Delegate).IsAssignableFrom(type))
        {
            foreach ((string title, Func<MemberInfo, bool> kind) in new (string, Func<MemberInfo, bool>)[]
            {
                ("Constructors", static m => m is ConstructorInfo), ("Properties", static m => m is PropertyInfo), ("Methods", static m => m is MethodInfo { IsSpecialName: false }),
                ("Operators", static m => m is MethodInfo { IsSpecialName: true }), ("Events", static m => m is EventInfo), ("Fields", static m => m is FieldInfo),
            })
            {
                (MemberInfo Member, string Anchor)[] group = [.. members.Where(m => kind(m.Member)).OrderBy(static m => m.Member.Name, StringComparer.Ordinal)];
                if (group.Length == 0)
                {
                    continue;
                }

                Head(html, headings, title.ToLowerInvariant(), title);
                foreach ((MemberInfo member, string anchor) in group)
                {
                    names.Add(member.Name);
                    Write(html, member, anchor);
                }
            }
        }

        MethodInfo[] extensions = [.. _extensions[type].OrderBy(static m => m.Name, StringComparer.Ordinal).ThenBy(static m => m.GetParameters().Length)];
        if (extensions.Length > 0)
        {
            Head(html, headings, "extension-methods", "Extension methods");
            _ = html.Append(MarkdownHtml.TableStart("Method", "What it does") + "<thead><tr><th scope=\"col\">Method</th><th scope=\"col\">What it does</th></tr></thead><tbody>");
            foreach (MethodInfo method in extensions)
            {
                string address = "../../" + _addresses[XmlDocs.Id(method)];
                _ = html.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{MarkdownHtml.Escape(address)}\"><code>{method.Name}</code></a><br><small>{method.DeclaringType!.Assembly.GetName().Name}</small></td><td>{_docs.Html(XmlDocs.Id(method), "summary")}</td></tr>\n");
            }

            _ = html.Append("</tbody></table></div>\n");
        }

        return new ApiPage(File(type), Short(type), type.Namespace!, type.Assembly.GetName().Name!, Kind(type), _docs.Text(id, "summary"), html.ToString(), headings, names);
    }

    private static void Head(StringBuilder html, List<Heading> headings, string id, string title)
    {
        headings.Add(new Heading(2, id, title));
        _ = html.Append(CultureInfo.InvariantCulture, $"<h2 id=\"{id}\">{title}<a class=\"anchor\" href=\"#{id}\" aria-label=\"Link to {title}\"></a></h2>\n");
    }

    private static void Section(StringBuilder html, string tag, string text)
    {
        if (text.Length > 0)
        {
            // Paragraphs of its own may stand in the text, so it gets a neutral box.
            _ = html.Append(CultureInfo.InvariantCulture, $"<div class=\"{(tag == "p" ? "remarks" : tag)}\">{text}</div>\n");
        }
    }

    private void Write(StringBuilder html, MemberInfo member, string anchor)
    {
        string id = XmlDocs.Id(member);
        string name = member is ConstructorInfo ? member.DeclaringType!.Name.Split('`')[0] : member.Name;
        _ = html.Append(CultureInfo.InvariantCulture, $"<section class=\"member\" id=\"{MarkdownHtml.Escape(anchor)}\"><h3>{MarkdownHtml.Escape(name)}<a class=\"anchor\" href=\"#{MarkdownHtml.Escape(anchor)}\" aria-label=\"Link to {MarkdownHtml.Escape(name)}\"></a></h3>");
        _ = html.Append(CultureInfo.InvariantCulture, $"<pre class=\"signature\"><code>{MarkdownHtml.Code(Signature(member), "csharp")}</code></pre>");
        Section(html, "p", _docs.Html(id, "summary"));
        Named(html, "Parameters", _docs.Named(id, "param", "name"));
        if (_docs.Html(id, "returns") is { Length: > 0 } returns)
        {
            _ = html.Append(CultureInfo.InvariantCulture, $"<dl><dt>Returns</dt><dd>{returns}</dd></dl>");
        }

        Named(html, "Throws", _docs.Named(id, "exception", "cref").Select(static e => (e.Name.Split('.')[^1], e.Html)));
        Section(html, "p", _docs.Html(id, "remarks"));
        _ = html.Append("</section>\n");
    }

    private static void Named(StringBuilder html, string title, IEnumerable<(string Name, string Html)> items)
    {
        (string Name, string Html)[] all = [.. items];
        if (all.Length > 0)
        {
            _ = html.Append("<dl><dt>").Append(title).Append("</dt>").AppendJoin("", all.Select(static i => $"<dd><code>{MarkdownHtml.Escape(i.Name)}</code> {i.Html}</dd>")).Append("</dl>");
        }
    }

    private string Declaration(Type type)
    {
        if (typeof(Delegate).IsAssignableFrom(type))
        {
            MethodInfo invoke = type.GetMethod("Invoke")!;
            return $"public delegate {Return(invoke)} {Short(type)}({List(invoke.GetParameters())});";
        }

        string modifier = type is { IsClass: true, IsAbstract: true, IsSealed: false } ? "abstract " : type is { IsClass: true, IsSealed: true, IsAbstract: false } ? "sealed " : type.IsDefined(typeof(IsReadOnlyAttribute), false) ? "readonly " : "";
        IEnumerable<Type> bases = type.BaseType is { } b && b != typeof(object) && b != typeof(ValueType) && b != typeof(Enum) ? [b] : [];
        string[] parents = [.. bases.Concat(type.IsEnum ? [] : Interfaces(type)).Where(t => !(IsRecord(type) && t.Name == "IEquatable`1")).Select(static t => Name(t, null))];
        return $"public {modifier}{Kind(type)} {Short(type)}{(parents.Length == 0 ? "" : " : " + string.Join(", ", parents))}";
    }

    // Only what the type itself names: not what its base or another interface brings along.
    private static IEnumerable<Type> Interfaces(Type type)
    {
        Type[] all = type.GetInterfaces();
        return all.Where(i => i.IsPublic && !(type.BaseType?.GetInterfaces().Contains(i) ?? false) && !all.Any(other => other != i && other.GetInterfaces().Contains(i))).OrderBy(static i => i.Name, StringComparer.Ordinal);
    }

    private string Signature(MemberInfo member)
    {
        switch (member)
        {
            case ConstructorInfo constructor:
                return $"{Access(constructor)}{constructor.DeclaringType!.Name.Split('`')[0]}({List(constructor.GetParameters())})";
            case PropertyInfo property:
                MethodInfo any = property.GetMethod ?? property.SetMethod!;
                string set = !IsVisible(property.SetMethod) ? "" : property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) ? " init;" : " set;";
                string name = property.GetIndexParameters() is { Length: > 0 } index ? $"this[{List(index)}]" : property.Name;
                string required = property.IsDefined(typeof(RequiredMemberAttribute), false) ? "required " : "";
                return $"{Access(any)}{required}{Name(property.PropertyType, _nullability.Create(property))} {name} {{{(IsVisible(property.GetMethod) ? " get;" : "")}{set} }}";
            case EventInfo @event:
                return $"{Access(@event.AddMethod!)}event {Name(@event.EventHandlerType!, _nullability.Create(@event))} {@event.Name}";
            case FieldInfo field:
                string value = field is { IsLiteral: true, TextFieldKind.IsEnum: false } ? " = " + Literal(field.GetRawConstantValue()) : "";
                return $"{(field.IsPublic ? "public" : "protected")} {(field.IsLiteral ? "const " : field.IsStatic ? "static readonly " : "")}{Name(field.FieldType, _nullability.Create(field))} {field.Name}{value}";
            default:
                var method = (MethodInfo)member;
                string called = method.IsSpecialName ? "operator " + method.Name[3..] : method.Name;
                string generic = method.IsGenericMethod ? "<" + string.Join(", ", method.GetGenericArguments().Select(static a => a.Name)) + ">" : "";
                string self = method.IsDefined(typeof(ExtensionAttribute), false) ? "this " : "";
                return $"{Access(method)}{Return(method)} {called}{generic}({self}{List(method.GetParameters())})";
        }
    }

    private static string Access(MethodBase method)
    {
        return method.DeclaringType!.IsInterface ? "" : (method.IsPublic ? "public " : "protected ") + (method.IsStatic ? "static " : method.IsAbstract ? "abstract " : method is MethodInfo { IsVirtual: true, IsFinal: false } m ? m.GetBaseDefinition().DeclaringType != m.DeclaringType ? "override " : method.DeclaringType.IsSealed ? "" : "virtual " : "");
    }

    private string Return(MethodInfo method)
    {
        return Name(method.ReturnType, method.ReturnType.IsGenericParameter ? null : _nullability.Create(method.ReturnParameter));
    }

    private string List(ParameterInfo[] parameters)
    {
        IEnumerable<string> items = parameters.Select(p =>
        {
            string modifier = p.IsOut ? "out " : p.ParameterType.IsByRef ? p.IsIn ? "in " : "ref " : p.IsDefined(typeof(ParamArrayAttribute), false) ? "params " : "";
            string optional = p.HasDefaultValue ? " = " + (p.ParameterType is { IsEnum: true } e && p.RawDefaultValue is { } raw ? e.Name + "." + (Enum.GetName(e, raw) ?? raw.ToString()) : p.RawDefaultValue is null && p.ParameterType.IsValueType && Nullable.GetUnderlyingType(p.ParameterType) is null ? "default" : Literal(p.RawDefaultValue)) : "";
            return $"{modifier}{Name(p.ParameterType, _nullability.Create(p))} {p.Name}{optional}";
        });
        string one = string.Join(", ", items);
        return one.Length <= 90 ? one : "\n    " + string.Join(",\n    ", items);
    }

    private static string Literal(object? value)
    {
        return value switch
        {
            null => "null",
            bool flag => flag ? "true" : "false",
            string text => "\"" + text + "\"",
            char c => "'" + c + "'",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()!,
        };
    }

    private static string Name(Type type, NullabilityInfo? info)
    {
        if (type.IsByRef)
        {
            return Name(type.GetElementType()!, info?.ElementType ?? info);
        }

        string mark = info is { ReadState: NullabilityState.Nullable } or { WriteState: NullabilityState.Nullable } && !type.IsValueType ? "?" : "";
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            return Name(inner, null) + "?";
        }

        if (type.IsArray)
        {
            return Name(type.GetElementType()!, info?.ElementType) + "[" + new string(',', type.GetArrayRank() - 1) + "]" + mark;
        }

        if (type.IsPointer)
        {
            return Name(type.GetElementType()!, null) + "*";
        }

        if (s_words.TryGetValue(type, out string? word))
        {
            return word + mark;
        }

        if (!type.IsGenericType)
        {
            return (type is { IsNested: true, IsGenericParameter: false } ? Name(type.DeclaringType!, null) + "." : "") + type.Name + mark;
        }

        Type[] arguments = type.GetGenericArguments();
        string list = string.Join(", ", arguments.Select((a, i) => Name(a, info is not null && i < info.GenericTypeArguments.Length ? info.GenericTypeArguments[i] : null)));
        return type.FullName?.StartsWith("System.ValueTuple`", StringComparison.Ordinal) == true ? "(" + list + ")" : type.Name.Split('`')[0] + "<" + list + ">" + mark;
    }
}
