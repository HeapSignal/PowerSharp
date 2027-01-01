// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The styles of an ODF file that a save as ODF can use again. The named styles of shapes that the file offers its users (the common styles of the family <c>graphic</c>) are written whole, with the
/// font faces of the file (FR-ODP-058): the model resolves what the shapes take from them and has no such styles. The automatic styles are for the shapes that nobody has changed (FR-ODP-371).
/// </summary>
internal sealed class OdfKeptStyles
{
    private const string Family = "graphic";
    private const string CellFamily = "table-cell";
    private const string NoResource = "";

    /// <summary>The kind of the resource that an <c>xlink:href</c> names: the file of a picture.</summary>
    internal const string PictureFile = "href";

    private const string FillImage = "fill-image";

    private readonly Dictionary<string, OdfFontFace> _faces = new(StringComparer.Ordinal);
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cellNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _templateNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pageLayoutNames = new(StringComparer.Ordinal);
    private readonly HashSet<(string Kind, string Name)> _used = [];
    private readonly OdfStyle? _default;

    private OdfKeptStyles(OdfStyleIndex? index, ImmutableDictionary<string, ImageReference> pictures)
    {
        Index = index;
        Pictures = pictures;
        if (index is null)
        {
            Styles = [];
            Resources = [];
            CellStyles = [];
            Templates = [];
            TableDefaults = [];
            PageLayouts = [];
            return;
        }

        _default = index.TryFindDefault(OdfStyleFamily.Graphic, out OdfStyle style) ? style : null;
        foreach (OdfFontFace face in index.FontFaces.Faces)
        {
            // A face with a font file has it from the presentation, and the writer names its own faces after their typefaces.
            if (face is { Name.Length: > 0, Element.Children.Count: 0 } && (face.Name == face.Typeface || !index.FontFaces.Faces.Any(other => other.Typeface == face.Name)))
            {
                _ = _faces.TryAdd(face.Name, face);
            }
        }

        Resources = [.. index.Resources.Where(resource => resource is { Kind: OdfStyleKind.Common, Name.Length: > 0 } && resource.Element.Namespace == OdfNamespace.Draw && (resource.Element.LocalName != FillImage || HasPicture(resource.Element))).Select(static resource => resource.Element)];
        Styles = [.. FindStyles(index, Family, _names)];
        CellStyles = [.. FindStyles(index, CellFamily, _cellNames)];
        TableDefaults = [.. ((OdfStyleFamily[])[OdfStyleFamily.Table, OdfStyleFamily.TableColumn, OdfStyleFamily.TableRow, OdfStyleFamily.TableCell])
            .Select(family => index.TryFindDefault(family, out OdfStyle known) ? known.Element : null).OfType<OdfStyleElement>()];
        Templates = [.. index.Resources.Where(resource => resource is { Kind: OdfStyleKind.Common, Name.Length: > 0 } && resource.Element.Is(OdfNamespace.Table, "table-template") && IsWhole(resource.Element)).Select(static resource => resource.Element)];
        _templateNames.UnionWith(Templates.Select(static template => template.GetAttribute(OdfNamespace.Table, "name")!));

        PageLayouts = [.. index.Resources.Where(static resource => resource is { Kind: OdfStyleKind.Common, Name.Length: > 0 } && resource.Element.Is(OdfNamespace.Style, "presentation-page-layout")).Select(static resource => resource.Element)];
        _pageLayoutNames.UnionWith(PageLayouts.Select(static layout => layout.GetAttribute(OdfNamespace.Style, "name")!));

        // A picture that is in the element, or that the file does not have, is not in the model.
        bool HasPicture(OdfStyleElement image)
        {
            return image.Children.Count == 0 && image.GetAttribute(OdfNamespace.Xlink, PictureFile) is { } href && pictures.ContainsKey(href);
        }

        // A template names the cell style of each of its parts.
        bool IsWhole(OdfStyleElement template)
        {
            return template.Children.All(part => part.GetAttribute(OdfNamespace.Table, "style-name") is { } name && HasCellStyle(name));
        }
    }

    /// <summary>Gets the value for a file without styles.</summary>
    internal static OdfKeptStyles None { get; } = new(null, ImmutableDictionary<string, ImageReference>.Empty);

    /// <summary>Gets the styles of the file, or <see langword="null"/> without a file.</summary>
    internal OdfStyleIndex? Index { get; }

    /// <summary>Gets the default style of the shapes, or <see langword="null"/>.</summary>
    internal OdfStyleElement? Default => _default?.Element;

    /// <summary>Gets the named styles, in the order of the file.</summary>
    internal ImmutableArray<OdfStyleElement> Styles { get; }

    /// <summary>Gets the default styles of tables, their columns, rows and cells.</summary>
    internal ImmutableArray<OdfStyleElement> TableDefaults { get; }

    /// <summary>Gets the named styles of table cells, in the order of the file.</summary>
    internal ImmutableArray<OdfStyleElement> CellStyles { get; }

    /// <summary>Gets the presentation page layouts, in the order of the file.</summary>
    internal ImmutableArray<OdfStyleElement> PageLayouts { get; }

    /// <summary>Gets the table templates, in the order of the file.</summary>
    internal ImmutableArray<OdfStyleElement> Templates { get; }

    /// <summary>Gets the images of the model that the pictures of the styles are, by the path that the file had for them.</summary>
    internal ImmutableDictionary<string, ImageReference> Pictures { get; }

    /// <summary>Gets the named gradients, hatches, pictures, markers and dashes, in the order of the file.</summary>
    internal ImmutableArray<OdfStyleElement> Resources { get; }

    /// <summary>Gets the resources that <see cref="Styles"/> name: the kind, which is the local name of the element, and the name.</summary>
    internal IReadOnlyCollection<(string Kind, string Name)> UsedResources => _used;

    /// <summary>Gets the font faces that can be declared as they were.</summary>
    internal IReadOnlyCollection<OdfFontFace> Faces => _faces.Values;

    /// <summary>Takes the styles of a file. One that names something that is not kept, such as a picture, is left out, and so are its children.</summary>
    /// <param name="index">The styles of the file.</param>
    /// <param name="pictures">The images that the load found, by the path that the file has for them.</param>
    /// <returns>The styles.</returns>
    internal static OdfKeptStyles From(OdfStyleIndex index, IEnumerable<KeyValuePair<string, ImageReference>>? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(index);
        return new OdfKeptStyles(index, pictures?.ToImmutableDictionary(StringComparer.Ordinal) ?? ImmutableDictionary<string, ImageReference>.Empty);
    }

    /// <summary>Tells whether <see cref="Styles"/> has a style.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool Has(string name)
    {
        return _names.Contains(name);
    }

    /// <summary>Tells whether a cell can name a style: one of <see cref="CellStyles"/> or, as LibreOffice does, one of <see cref="Styles"/>.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    internal bool HasCellStyle(string name)
    {
        return _cellNames.Contains(name) || _names.Contains(name);
    }

    /// <summary>Tells whether <see cref="PageLayouts"/> has a layout.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool HasPageLayout(string name)
    {
        return _pageLayoutNames.Contains(name);
    }

    /// <summary>Tells whether <see cref="Templates"/> has a template.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool HasTemplate(string name)
    {
        return _templateNames.Contains(name);
    }

    /// <summary>Finds the presentation styles of a master page.</summary>
    /// <param name="names">The names of all of them.</param>
    /// <param name="useResource">Is asked for each resource that they name, by its kind and its name.</param>
    /// <returns>The styles in the order of the file, or an empty list when one is missing or names something that is not kept.</returns>
    internal IReadOnlyList<OdfStyle> FindPresentationStyles(IReadOnlyList<string> names, Func<string, string, bool> useResource)
    {
        ArgumentNullException.ThrowIfNull(names);
        var found = new List<OdfStyle>(names.Count);
        foreach (string name in names)
        {
            if (Index is null
                || !Index.TryFindCommon(OdfStyleFamily.Presentation, name, out OdfStyle style)
                || style.ListStyleName is not null
                || (style.ParentName is { } parent && !names.Contains(parent))
                || !IsSelfContained(style.Element, style.Source, useResource))
            {
                return [];
            }

            found.Add(style);
        }

        return [.. found.OrderBy(static style => style.Order)];
    }

    /// <summary>Tells whether the file has one of the styles of a master page.</summary>
    /// <param name="names">The names that the styles of the page have.</param>
    /// <returns><see langword="true"/> when there is one, or no file.</returns>
    internal bool HasPresentationStyle(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Index is not { } index || names.Any(name => index.TryFindCommon(OdfStyleFamily.Presentation, name, out _));
    }

    /// <summary>Tells whether everything that an element of the styles names can be written.</summary>
    /// <param name="element">The element.</param>
    /// <param name="source">The file of the element.</param>
    /// <param name="useResource">Is asked for each resource, by its kind and its name.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    internal bool IsSelfContained(OdfStyleElement element, OdfStyleSource source, Func<string, string, bool> useResource)
    {
        foreach (OdfStyleAttribute attribute in element.Attributes)
        {
            string? kind = attribute.LocalName switch
            {
                "fill-gradient-name" => "gradient",
                "fill-hatch-name" => "hatch",
                "opacity-name" => "opacity",
                "stroke-dash" => "stroke-dash",
                "marker-start" or "marker-end" => "marker",
                "fill-image-name" => FillImage,
                PictureFile => PictureFile,
                "data-style-name" => NoResource,
                _ => null,
            };
            if (kind is not null && attribute.Value.Length > 0 && (kind.Length == 0 || !useResource(kind, attribute.Value)))
            {
                return false;
            }

            if (attribute.LocalName is "font-name" or "font-name-asian" or "font-name-complex"
                && !(Index!.FontFaces.TryGetFace(attribute.Value, source, out OdfFontFace face) && _faces.TryGetValue(attribute.Value, out OdfFontFace? kept) && kept.Typeface == face.Typeface))
            {
                return false;
            }
        }

        foreach (OdfStyleElement child in element.Children)
        {
            if (!IsSelfContained(child, source, useResource))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Adds what the default style of the file gives a style without a parent. It is for a save that writes the default style of the model, because the masters are other ones.
    /// </summary>
    /// <param name="style">The element of a style without a parent.</param>
    /// <returns>The element with the values that it had from the default style.</returns>
    internal OdfStyleElement AddDefaults(OdfStyleElement style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (_default is null)
        {
            return style;
        }

        List<OdfStyleElement> children = [.. style.Children];
        foreach (OdfStylePropertySet set in _default.PropertySets)
        {
            int at = children.FindIndex(child => child.NamespaceUri == set.Element.NamespaceUri && child.LocalName == set.Element.LocalName);
            OdfStyleElement own = at >= 0 ? children[at] : new OdfStyleElement(set.Element.NamespaceUri, set.Element.LocalName, set.Element.Prefix, [], [], string.Empty);
            List<OdfStyleAttribute> attributes = [.. own.Attributes];
            foreach (OdfStyleAttribute attribute in set.Element.Attributes)
            {
                if (!IsModelDefault(attribute) && !attributes.Exists(known => known.NamespaceUri == attribute.NamespaceUri && known.LocalName == attribute.LocalName))
                {
                    attributes.Add(attribute);
                }
            }

            List<OdfStyleElement> parts = [.. own.Children];
            foreach (OdfStyleElement part in set.Element.Children)
            {
                if ((part.Children.Count > 0 || part.Attributes.Count > 0) && !parts.Exists(known => known.NamespaceUri == part.NamespaceUri && known.LocalName == part.LocalName))
                {
                    parts.Add(part);
                }
            }

            if (attributes.Count == own.Attributes.Count && parts.Count == own.Children.Count)
            {
                continue;
            }

            var merged = new OdfStyleElement(own.NamespaceUri, own.LocalName, own.Prefix, attributes, parts, own.Text);
            if (at >= 0)
            {
                children[at] = merged;
            }
            else
            {
                // The text properties are the last of a style, and what is not a property comes after them.
                int last = children.FindLastIndex(static child => OdfPropertyGroups.Of(child) is not (OdfPropertyGroup.None or OdfPropertyGroup.Text));
                children.Insert(set.Group == OdfPropertyGroup.Text ? children.FindLastIndex(static child => OdfPropertyGroups.Of(child) != OdfPropertyGroup.None) + 1 : set.Group == OdfPropertyGroup.Graphic ? 0 : last + 1, merged);
            }
        }

        return new OdfStyleElement(style.NamespaceUri, style.LocalName, style.Prefix, style.Attributes, children, style.Text);
    }

    // The values that the writer gives its default style (OdfDocumentComposer.WriteDefaults).
    private static bool IsModelDefault(OdfStyleAttribute attribute)
    {
        return (attribute.LocalName, attribute.Value) is ("stroke" or "fill", "none") or ("tab-stop-distance", "2.54cm") or ("writing-mode", "lr-tb") or ("font-size", "18pt");
    }

    private List<OdfStyleElement> FindStyles(OdfStyleIndex index, string family, HashSet<string> names)
    {
        var styles = new Dictionary<string, OdfStyle>(StringComparer.Ordinal);
        foreach (OdfStyle style in index.Styles)
        {
            if (style is { Kind: OdfStyleKind.Common, Name.Length: > 0 } && style.FamilyName == family)
            {
                _ = styles.TryAdd(style.Name, style);
            }
        }

        var resources = new HashSet<(string Kind, string Name)>();
        foreach (OdfStyleElement resource in Resources)
        {
            _ = resources.Add((resource.LocalName, resource.GetAttribute(OdfNamespace.Draw, "name")!));
        }

        var known = new Dictionary<string, bool>(StringComparer.Ordinal);
        var kept = new List<OdfStyleElement>();
        foreach (OdfStyle style in styles.Values)
        {
            if (!IsWhole(style.Name))
            {
                continue;
            }

            _ = names.Add(style.Name);
            kept.Add(style.Element);
            _ = IsSelfContained(style.Element, style.Source, (kind, name) => _used.Add((kind, name)) || true);
        }

        return kept;

        // The parents of a style can be a circle in a damaged file, and a long chain.
        bool IsWhole(string name)
        {
            var chain = new List<string>();
            string? current = name;
            bool isWhole = true;
            while (current is not null && !known.TryGetValue(current, out isWhole))
            {
                if (chain.Count >= OdpLimits.DefaultMaxStyleChainDepth
                    || !styles.TryGetValue(current, out OdfStyle? style)
                    || style.ListStyleName is not null
                    || !IsSelfContained(style.Element, style.Source, (kind, resource) => resources.Contains((kind, resource))))
                {
                    isWhole = false;
                    break;
                }

                isWhole = true;
                known.Add(current, false);
                chain.Add(current);
                current = style.ParentName;
            }

            foreach (string link in chain)
            {
                known[link] = isWhole;
            }

            return isWhole;
        }
    }
}
