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
/// <param name="ownIds">The identifiers of the elements themselves, in the order of the file: an effect has one when another element starts with it or after it.</param>
internal sealed class OdfSourceAnimations(IReadOnlyList<OdfStyleElement> elements, IReadOnlyDictionary<string, ModelNode> targets, IReadOnlyList<string> ownIds)
{
    public IReadOnlyList<OdfStyleElement> Elements { get; } = elements;

    public IReadOnlyDictionary<string, ModelNode> Targets { get; } = targets;

    public IReadOnlyList<string> OwnIds { get; } = ownIds;

    /// <summary>Takes the timing of a slide.</summary>
    /// <param name="elements">The elements.</param>
    /// <param name="find">Finds what has an identifier.</param>
    /// <param name="hasSound">Tells whether the package has the sound at an address. An <c>anim:audio</c> with another address is left out: LibreOffice names the sounds of effects and does not write them.</param>
    /// <returns>The timing, or <see langword="null"/> when it names a file of the package, something that is not there, or two things by one identifier.</returns>
    internal static OdfSourceAnimations? From(IReadOnlyList<OdfStyleElement> elements, Func<string, ModelNode?> find, Func<string, bool> hasSound)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(hasSound);
        elements = [.. elements.Where(HasItsSound).Select(WithoutLostSounds)];
        var targets = new Dictionary<string, ModelNode>(StringComparer.Ordinal);
        var ownIds = new List<string>();
        foreach (OdfStyleElement element in elements)
        {
            CollectIds(element, ownIds);
        }

        var own = new HashSet<string>(ownIds, StringComparer.Ordinal);
        return own.Count == ownIds.Count && !ownIds.Exists(id => find(id) is not null) && elements.All(IsWhole) ? new OdfSourceAnimations(elements, targets, ownIds) : null;

        bool HasItsSound(OdfStyleElement element)
        {
            return element.LocalName != "audio" || !element.Attributes.Any(static attribute => attribute.LocalName == "href") || element.Attributes.Any(attribute => attribute.LocalName == "href" && hasSound(attribute.Value.Trim()));
        }

        OdfStyleElement WithoutLostSounds(OdfStyleElement element)
        {
            return new OdfStyleElement(element.NamespaceUri, element.LocalName, element.Prefix, element.Attributes, [.. element.Children.Where(HasItsSound).Select(WithoutLostSounds)], element.Text);
        }

        // The depth of the elements is bounded by the XML limits of the part.
        bool IsWhole(OdfStyleElement element)
        {
            foreach (OdfStyleAttribute attribute in element.Attributes)
            {
                if (attribute.LocalName == "href")
                {
                    return false;
                }

                foreach (string id in IdsOf(attribute))
                {
                    if (own.Contains(id))
                    {
                        continue;
                    }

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

    // An element can have its identifier twice: as xml:id, and as anim:id, which is the older name.
    private static void CollectIds(OdfStyleElement element, List<string> ids)
    {
        ids.AddRange(element.Attributes.Where(static attribute => attribute.LocalName == "id").Select(static attribute => attribute.Value.Trim()).Distinct(StringComparer.Ordinal));
        foreach (OdfStyleElement child in element.Children)
        {
            CollectIds(child, ids);
        }
    }

    /// <summary>Gives an element and its targets other identifiers.</summary>
    /// <param name="element">The element.</param>
    /// <param name="names">The new identifiers by those of the file.</param>
    /// <returns>The element with the new identifiers.</returns>
    internal static OdfStyleElement Rename(OdfStyleElement element, IReadOnlyDictionary<string, string> names)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(names);
        List<OdfStyleAttribute> attributes = [.. element.Attributes.Select(attribute => IdsOf(attribute).Any() ? attribute with { Value = Rename(attribute, names) } : attribute)];

        // The schemas allow anim:id only beside xml:id; LibreOffice writes it alone.
        if (attributes.FindIndex(static attribute => attribute.LocalName == "id") is var id and >= 0 && !attributes.Exists(static attribute => attribute.Namespace == OdfNamespace.Xml && attribute.LocalName == "id"))
        {
            attributes.Add(new OdfStyleAttribute(OdfNamespace.Xml, OdfNamespaces.XmlUri, "id", "xml", attributes[id].Value));
        }

        return new OdfStyleElement(
            element.NamespaceUri,
            element.LocalName,
            element.Prefix,
            attributes,
            [.. element.Children.Select(child => Rename(child, names))],
            element.Text);
    }

    private static string Rename(OdfStyleAttribute attribute, IReadOnlyDictionary<string, string> names)
    {
        return attribute.LocalName is "targetElement" or "master-element" or "id"
            ? names[attribute.Value.Trim()]
            : string.Join(';', attribute.Value.Split(';').Select(part => EventOf(part) is { } id ? part.Replace(id + ".", names[id] + ".", StringComparison.Ordinal) : part));
    }

    // The identifier of an element and its target, the effect that it belongs to, and the events of others that it waits for (begin="id1.click+1s;3s").
    private static IEnumerable<string> IdsOf(OdfStyleAttribute attribute)
    {
        return attribute.LocalName switch
        {
            "targetElement" or "master-element" or "id" => [attribute.Value.Trim()],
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
