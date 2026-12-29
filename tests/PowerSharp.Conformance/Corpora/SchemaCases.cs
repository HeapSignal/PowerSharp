// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using System.Xml.Schema;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Corpora;

/// <summary>Lists what the ECMA-376 schemas allow in an element as tokens of <see cref="MarkupTokens"/>: each element, each attribute and each value of an enumeration.</summary>
internal static class SchemaCases
{
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Presentation = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Math = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    /// <summary>Walks from an element of a type down to the elements whose content belongs to another chapter.</summary>
    /// <param name="roots">The elements, each with its type, as <c>a:tbl CT_Table</c>.</param>
    /// <param name="stops">The elements that are not looked into and not listed.</param>
    public static SortedSet<string> Walk(IEnumerable<string> roots, IReadOnlySet<string> stops)
    {
        XmlSchemaSet schemas = SchemaAssert.RequireSchemas().For(ConformanceClass.Transitional).Set;
        var cases = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<(string, XmlSchemaType)>();
        lock (schemas)
        {
            foreach (string root in roots)
            {
                string[] pair = root.Split(' ');
                var type = (XmlSchemaType)schemas.GlobalTypes[new XmlQualifiedName(pair[1], pair[0][0] switch { 'p' => Presentation, 'm' => Math, _ => Drawing })]!;
                Visit(pair[0], type);
            }
        }

        return cases;

        void Visit(string name, XmlSchemaType type)
        {
            if (stops.Contains(name) || !seen.Add((name, type)))
            {
                return;
            }

            cases.Add(name);
            if (type is not XmlSchemaComplexType complex)
            {
                return;
            }

            foreach (XmlSchemaAttribute attribute in complex.AttributeUses.Values)
            {
                string at = name + "@" + Prefix(attribute.QualifiedName.Namespace) + attribute.QualifiedName.Name;
                cases.Add(at);
                cases.UnionWith(Values(attribute.AttributeSchemaType!).Select(value => at + "=" + value));
            }

            foreach (XmlSchemaElement element in Elements(complex.ContentTypeParticle))
            {
                Visit(Prefix(element.QualifiedName.Namespace) + element.QualifiedName.Name, element.ElementSchemaType!);
            }
        }
    }

    // As in MarkupTokens.
    private static string Prefix(string name)
    {
        return name switch
        {
            "" => string.Empty,
            Drawing => "a:",
            Presentation => "p:",
            Math => "m:",
            "http://www.w3.org/XML/1998/namespace" => "xml:",
            _ => "r:",
        };
    }

    private static IEnumerable<XmlSchemaElement> Elements(XmlSchemaParticle? particle)
    {
        return particle switch
        {
            XmlSchemaElement element when element.QualifiedName.Namespace is Drawing or Presentation or Math => [element],
            XmlSchemaGroupBase group => group.Items.OfType<XmlSchemaParticle>().SelectMany(Elements),
            _ => [],
        };
    }

    private static IEnumerable<string> Values(XmlSchemaSimpleType type)
    {
        return type.Content switch
        {
            XmlSchemaSimpleTypeRestriction restriction => restriction.Facets.OfType<XmlSchemaEnumerationFacet>().Select(static facet => facet.Value!),
            _ => [],
        };
    }
}
