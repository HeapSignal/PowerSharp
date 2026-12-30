// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The timing of a slide as the ODF file has it. The model holds it as PowerPoint does, with what that needs in addition and without what it has no place for, so the elements are written again as long as nobody
/// has changed the slide (FR-ODP-371).
/// </summary>
/// <param name="elements">The elements of the namespace <c>anim</c>.</param>
/// <param name="targets">The slide, the shapes and the paragraphs that the elements refer to, by their identifiers in the file.</param>
internal sealed class OdfSourceAnimations(IReadOnlyList<OdfStyleElement> elements, IReadOnlyDictionary<string, ModelNode> targets)
{
    public IReadOnlyList<OdfStyleElement> Elements { get; } = elements;

    public IReadOnlyDictionary<string, ModelNode> Targets { get; } = targets;

    /// <summary>Takes the timing of a slide.</summary>
    /// <param name="elements">The elements.</param>
    /// <param name="find">Finds what has an identifier.</param>
    /// <returns>The timing, or <see langword="null"/> when it names a file of the package or something that is not there.</returns>
    internal static OdfSourceAnimations? From(IReadOnlyList<OdfStyleElement> elements, Func<string, ModelNode?> find)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(find);
        var targets = new Dictionary<string, ModelNode>(StringComparer.Ordinal);
        return elements.All(IsWhole) ? new OdfSourceAnimations(elements, targets) : null;

        // The depth of the elements is bounded by the XML limits of the part.
        bool IsWhole(OdfStyleElement element)
        {
            foreach (OdfStyleAttribute attribute in element.Attributes)
            {
                if (attribute.LocalName is "href" or "id")
                {
                    return false;
                }

                foreach (string id in IdsOf(attribute))
                {
                    if (find(id) is not { } target)
                    {
                        return false;
                    }

                    targets[id] = target;
                }
            }

            return element.Children.All(IsWhole);
        }
    }

    /// <summary>Gives the targets of an element other identifiers.</summary>
    /// <param name="element">The element.</param>
    /// <param name="names">The new identifiers by those of the file.</param>
    /// <returns>The element with the new identifiers.</returns>
    internal static OdfStyleElement Rename(OdfStyleElement element, IReadOnlyDictionary<string, string> names)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(names);
        return new OdfStyleElement(
            element.NamespaceUri,
            element.LocalName,
            element.Prefix,
            [.. element.Attributes.Select(attribute => IdsOf(attribute).Any() ? attribute with { Value = Rename(attribute, names) } : attribute)],
            [.. element.Children.Select(child => Rename(child, names))],
            element.Text);
    }

    private static string Rename(OdfStyleAttribute attribute, IReadOnlyDictionary<string, string> names)
    {
        return attribute.LocalName == "targetElement"
            ? names[attribute.Value.Trim()]
            : string.Join(';', attribute.Value.Split(';').Select(part => EventOf(part) is { } id ? part.Replace(id + ".", names[id] + ".", StringComparison.Ordinal) : part));
    }

    // The target of an element, and the events of others that it waits for (begin="id1.click+1s;3s").
    private static IEnumerable<string> IdsOf(OdfStyleAttribute attribute)
    {
        return attribute.LocalName switch
        {
            "targetElement" => [attribute.Value.Trim()],
            "begin" or "end" => attribute.Value.Split(';').Select(EventOf).OfType<string>(),
            _ => [],
        };
    }

    private static string? EventOf(string condition)
    {
        ReadOnlySpan<char> text = condition.AsSpan().Trim();
        int dot = text.IndexOf('.');
        return dot > 0 && dot + 1 < text.Length && (char.IsLetter(text[0]) || text[0] == '_') && char.IsLetter(text[dot + 1]) ? text[..dot].ToString() : null;
    }
}
