// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>An element or an attribute that a row names, with the elements that it is in.</summary>
/// <param name="Path">The names with their prefixes, the element last.</param>
/// <param name="Attribute">The attribute, or null.</param>
/// <param name="Parent">What the parent of a single name has to be, or null.</param>
internal sealed record ChartMarkupTarget(string[] Path, string? Attribute, Regex? Parent)
{
    /// <summary>The namespaces of the prefixes that the tables use.</summary>
    public static readonly IReadOnlyDictionary<string, string> Namespaces = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["c"] = "http://schemas.openxmlformats.org/drawingml/2006/chart",
        ["a"] = "http://schemas.openxmlformats.org/drawingml/2006/main",
        ["cx"] = ChartDecks.ExtendedNamespace,
        ["cdr"] = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing",
        ["cs"] = "http://schemas.microsoft.com/office/drawing/2012/chartStyle",
        ["c14"] = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart",
        ["c15"] = "http://schemas.microsoft.com/office/drawing/2012/chart",
        ["c16"] = "http://schemas.microsoft.com/office/drawing/2014/chart",
        ["c16r2"] = "http://schemas.microsoft.com/office/drawing/2015/06/chart",
        ["c16r3"] = "http://schemas.microsoft.com/office/drawing/2017/03/chart",
        ["mc"] = "http://schemas.openxmlformats.org/markup-compatibility/2006",
        ["x"] = "urn:powersharp:kept",
    };

    /// <summary>Reads a path such as <c>c:legend/c:legendPos@val</c>.</summary>
    /// <param name="text">The path.</param>
    /// <param name="parent">What the parent of a path with one name has to be.</param>
    public static ChartMarkupTarget Parse(string text, string? parent = null)
    {
        string[] parts = text.Split('@');
        string[] path = parts[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        return new ChartMarkupTarget(path, parts.Length > 1 ? parts[1] : null, path.Length == 1 && parent is not null ? new Regex(parent, RegexOptions.CultureInvariant) : null);
    }

    /// <summary>Tells whether an element has the names, and the attribute when one is asked for.</summary>
    public bool IsMatch(XElement element)
    {
        return IsElement(element) && (Attribute is null || element.Attribute(Attribute) is not null);
    }

    /// <summary>Tells whether an element has the names.</summary>
    public bool IsElement(XElement element)
    {
        XElement? step = element;
        for (int i = Path.Length - 1; i >= 0; i--)
        {
            string[] name = Path[i].Split(':');
            if (step is null || name.Length != 2 || step.Name.LocalName != name[1] || step.Name.NamespaceName != Namespaces.GetValueOrDefault(name[0]))
            {
                return false;
            }

            step = step.Parent;
        }

        return Parent is null || (element.Parent is { } parent && Parent.IsMatch(parent.Name.LocalName));
    }

    public override string ToString()
    {
        return string.Join('/', Path) + (Attribute is null ? string.Empty : "@" + Attribute);
    }
}

/// <summary>One place in a chart part, which a test reads or changes.</summary>
internal static class ChartMarkup
{
    /// <summary>What <see cref="Get"/> gives when the place is not there.</summary>
    public const string Absent = "(absent)";

    /// <summary>Gets a value.</summary>
    /// <param name="root">The root of the part.</param>
    /// <param name="at">The path of an attribute or of an element, with <c>#2</c> behind it for the second one.</param>
    /// <returns>The value of the attribute, the text of an element without children, or the names of the children.</returns>
    public static string Get(XElement root, string at)
    {
        ChartMarkupTarget target = Split(at, out int index);
        if (Find(root, target, index) is not { } element)
        {
            return Absent;
        }

        return target.Attribute is { } attribute
            ? element.Attribute(attribute)?.Value ?? Absent
            : element.HasElements ? string.Join(' ', element.Elements().Select(static child => child.Name.LocalName)) : element.Value;
    }

    /// <summary>Tells whether a part has the element of a path.</summary>
    public static bool Has(XElement root, string at)
    {
        ChartMarkupTarget target = Split(at, out int index);
        return Find(root, target, index) is not null;
    }

    /// <summary>Tells whether a path is one of an element with children.</summary>
    public static bool IsParent(XElement root, string at)
    {
        ChartMarkupTarget target = Split(at, out int index);
        return target.Attribute is null && Find(root, target, index) is { HasElements: true };
    }

    /// <summary>Changes a place.</summary>
    /// <param name="root">The root of the part.</param>
    /// <param name="at">The path.</param>
    /// <param name="value">The value of the attribute or the text of the element; markup that takes the place of the element; markup behind a plus that becomes its last child; or nothing, which takes the element away.</param>
    public static void Set(XElement root, string at, string value)
    {
        ChartMarkupTarget target = Split(at, out int index);
        XElement element = Find(root, target, index)!;
        if (target.Attribute is { } attribute)
        {
            element.SetAttributeValue(attribute, value);
        }
        else if (value.Length == 0)
        {
            element.Remove();
        }
        else if (value[0] == '+')
        {
            element.Add(Parse(value[1..]));
        }
        else if (value[0] == '<')
        {
            element.ReplaceWith(Parse(value));
        }
        else
        {
            element.Value = value;
        }
    }

    private static XElement Parse(string markup)
    {
        return XElement.Parse("<all " + string.Join(' ', ChartMarkupTarget.Namespaces.Select(static pair => $"xmlns:{pair.Key}=\"{pair.Value}\"")) + ">" + markup + "</all>", System.Xml.Linq.LoadOptions.PreserveWhitespace).Elements().Single();
    }

    private static ChartMarkupTarget Split(string at, out int index)
    {
        string[] parts = at.Split('#');
        index = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) - 1 : 0;
        return ChartMarkupTarget.Parse(parts[0]);
    }

    private static XElement? Find(XElement root, ChartMarkupTarget target, int index)
    {
        return root.DescendantsAndSelf().Where(target.IsElement).ElementAtOrDefault(index);
    }
}
