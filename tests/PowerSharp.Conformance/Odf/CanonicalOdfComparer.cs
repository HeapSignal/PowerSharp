// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Odf;

/// <summary>A difference between two OpenDocument files in canonical form.</summary>
/// <param name="Path">The file in the package and the elements down to the place.</param>
/// <param name="Kind"><c>missing</c>, <c>added</c> or <c>changed</c>.</param>
/// <param name="Name">The element, or the element and the attribute.</param>
/// <param name="Detail">The values.</param>
public sealed record OdfDifference(string Path, string Kind, string Name, string Detail)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return Kind + " " + Path + " " + Name + ": " + Detail;
    }
}

/// <summary>
/// Compares two OpenDocument presentations in a canonical form (T23.25.02, TR-ODP-002). An automatic style has no name of its own: every reference to it is replaced by a hash of what the style says, with the
/// styles that it refers to, so renamed, shared and unused automatic styles make no difference. Neither do the order of attributes, prefixes, white space between elements, the unit of a length and an
/// <c>xml:id</c> as long as the same elements refer to each other, nor the round-trip markers of the library, which only add something. The files of the package are compared by their content wherever they are referred to, because their names are free as well.
/// </summary>
internal static partial class CanonicalOdfComparer
{
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
    private static readonly XNamespace s_animation = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";
    private const string MarkerNamespace = "urn:powersharp:odf:2026";
    private const string SvgNamespace = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    private static readonly (string Declaration, string Reference)[] s_declarations = [("header-decl", "use-header-name"), ("footer-decl", "use-footer-name"), ("date-time-decl", "use-date-time-name")];
    private static readonly string[] s_parts = ["content.xml", "styles.xml"];

    /// <summary>Compares two files.</summary>
    /// <param name="expected">The source, a package or a flat file.</param>
    /// <param name="actual">What was written, in the same form.</param>
    /// <returns>The differences in the order of the source.</returns>
    public static IReadOnlyList<OdfDifference> Compare(byte[] expected, byte[] actual)
    {
        var differences = new List<OdfDifference>();
        Dictionary<string, XElement> left = Read(expected);
        Dictionary<string, XElement> right = Read(actual);
        foreach (string part in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
        {
            if (left.TryGetValue(part, out XElement? first) && right.TryGetValue(part, out XElement? second))
            {
                RemoveNewFaces(first, second);
                Compare(first, second, part, differences);
            }
            else
            {
                differences.Add(new OdfDifference(part, left.ContainsKey(part) ? "missing" : "added", part, "file"));
            }
        }

        return differences;
    }

    // A new font face that no style in use names says nothing, like an automatic style that nothing names. One that is lost is a difference. An inlined style has the name in its text.
    private static void RemoveNewFaces(XElement expected, XElement actual)
    {
        var known = expected.Descendants(s_style + "font-face").Select(static face => (string?)face.Attribute(s_style + "name")).ToHashSet(StringComparer.Ordinal);
        string[] named = [.. actual.Descendants().Attributes().Where(static attribute => attribute.Value.StartsWith('{') || attribute.Name.LocalName.StartsWith("font-name", StringComparison.Ordinal)).Select(static attribute => attribute.Value)];
        foreach (XElement face in actual.Descendants(s_style + "font-face").ToArray())
        {
            string name = (string?)face.Attribute(s_style + "name") ?? string.Empty;
            if (!known.Contains(name) && !named.Any(value => value == name || value.Contains("font-name=" + name, StringComparison.Ordinal) || value.Contains("-asian=" + name, StringComparison.Ordinal) || value.Contains("-complex=" + name, StringComparison.Ordinal)))
            {
                face.Remove();
            }
        }

        actual.Descendants(s_office + "font-face-decls").Where(static faces => !faces.HasElements).Remove();
    }

    private static Dictionary<string, XElement> Read(byte[] file)
    {
        if (!file.AsSpan().StartsWith("PK"u8))
        {
            using var flat = XmlReader.Create(new MemoryStream(file, writable: false), Settings());
            var document = XElement.Load(flat);

            // Of a package the parts with the metadata and the settings are not compared either.
            document.Elements().Where(static element => element.Name == s_office + "meta" || element.Name == s_office + "settings").Remove();
            return new Dictionary<string, XElement>(StringComparer.Ordinal) { ["flat.xml"] = Canonicalize(document, static _ => null) };
        }

        using var zip = new ZipArchive(new MemoryStream(file, writable: false));
        var hashes = zip.Entries.Where(static entry => entry.Length > 0).ToDictionary(static entry => entry.FullName, Hash, StringComparer.Ordinal);
        var parts = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (string name in s_parts)
        {
            if (zip.GetEntry(name) is { } entry)
            {
                using Stream stream = entry.Open();
                using var reader = XmlReader.Create(stream, Settings());
                parts.Add(name, Canonicalize(XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace), hashes.GetValueOrDefault));
            }
        }

        return parts;

        static string Hash(ZipArchiveEntry entry)
        {
            using Stream stream = entry.Open();
            return "#" + Convert.ToHexString(SHA256.HashData(stream).AsSpan(0, 8));
        }
    }

    private static XmlReaderSettings Settings()
    {
        return new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
    }

    private static XElement Canonicalize(XElement root, Func<string, string?> file)
    {
        // White space between elements says nothing where an element has only elements. Of the text elements only what is in a paragraph or a heading has characters, and a list with its items does not.
        foreach (XText text in root.DescendantNodes().OfType<XText>().Where(static text => string.IsNullOrWhiteSpace(text.Value) && !text.Parent!.Nodes().OfType<XText>().Any(static node => !string.IsNullOrWhiteSpace(node.Value))
            && (text.Parent.Name.Namespace != s_text || !text.Ancestors().Any(static element => element.Name == s_text + "p" || element.Name == s_text + "h"))).ToArray())
        {
            text.Remove();
        }

        root.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();

        // The round-trip markers of the library (FR-ODP-089, FR-ODP-113, FR-ODP-410) are an addition in a namespace of their own that no other program reads; what they restore is compared itself.
        root.Descendants().Where(static element => element.Name.NamespaceName == MarkerNamespace).ToList().ForEach(static element => element.Remove());
        root.DescendantsAndSelf().Attributes().Where(static attribute => attribute.Name.NamespaceName == MarkerNamespace).Remove();
        Normalize(root);

        // draw:id is the older name of xml:id, and the library writes both. Two values that are not the same stay, and are a difference.
        foreach (XAttribute old in root.Descendants().Attributes(s_draw + "id").Where(static old => old.Parent!.Attribute(XNamespace.Xml + "id") is null).ToArray())
        {
            XElement element = old.Parent!;
            old.Remove();
            element.SetAttributeValue(XNamespace.Xml + "id", old.Value);
        }

        var identifiers = new Dictionary<string, string>(StringComparer.Ordinal);
        var references = root.Descendants().Attributes().Where(static attribute => attribute.Name.LocalName != "id").SelectMany(static attribute => attribute.Value.Split(' ', ';')).Select(static value => EventPattern().Replace(value.TrimStart('#'), "$1")).ToHashSet(StringComparer.Ordinal);
        foreach (XAttribute identifier in root.Descendants().Attributes().Where(static attribute => attribute.Name.LocalName == "id").ToArray())
        {
            if (!references.Contains(identifier.Value) && identifier.Parent!.Attributes().Count(static attribute => attribute.Name.LocalName == "id") == 1)
            {
                identifier.Remove();
                continue;
            }

            _ = identifiers.TryAdd(identifier.Value, string.Create(CultureInfo.InvariantCulture, $"id-{identifiers.Count + 1}"));
        }

        foreach (XAttribute attribute in root.Descendants().Attributes().ToArray())
        {
            attribute.Value = attribute.Name == s_xlink + "href" ? file(attribute.Value.StartsWith("./", StringComparison.Ordinal) ? attribute.Value[2..] : attribute.Value) ?? FolderPattern().Replace(attribute.Value, "$1")
                : attribute.Name.LocalName is "id" or "targetElement" or "control" ? identifiers.GetValueOrDefault(attribute.Value, attribute.Value)
                : attribute.Name.LocalName is "begin" or "end" && EventPattern().Match(attribute.Value) is { Success: true } begin ? identifiers.GetValueOrDefault(begin.Groups[1].Value, begin.Groups[1].Value) + "." + begin.Groups[2].Value
                : LengthPattern().Replace(attribute.Value, Length);
        }

        foreach (XElement geometry in root.Descendants().Where(static element => element.Name.LocalName == "enhanced-geometry"))
        {
            FillEmptyViewBox(geometry);
        }

        InlineStyles(root);
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.ReplaceAttributes(element.Attributes().OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal).ToArray());
        }

        return root;
    }

    // What says nothing or cannot be said in a valid file; the list with the reasons is in docs/spec/23-odp-io.md, section 10.
    private static void Normalize(XElement root)
    {
        // An empty list of styles or fonts is none.
        root.Elements().Where(static element => element.Name.Namespace == s_office && element.Name.LocalName is "styles" or "font-face-decls" && !element.HasElements && !element.HasAttributes).Remove();
        foreach (XElement element in root.Descendants())
        {
            // draw:id is the old name of xml:id, and has to have the same value.
            if (element.Attribute(s_draw + "id") is { } old && old.Value == (string?)element.Attribute(XNamespace.Xml + "id"))
            {
                old.Remove();
            }

            // LibreOffice writes the rounding error of its own arithmetic as a skew, such as 7.75778871992116E-017, and more decimals of an angle than the model has units.
            if (element.Attribute(s_draw + "transform") is { } transform)
            {
                transform.Value = TurnPattern().Replace(transform.Value, Turn).Trim();
            }

            foreach (XAttribute attribute in element.Attributes().Where(static attribute => SaysNothing(attribute)).ToArray())
            {
                attribute.Remove();
            }

            if (element.Name == s_style + "style")
            {
                // The schemas give the sets of properties of a style an order, which LibreOffice does not keep for the cells of a table.
                XElement[] sets = [.. element.Elements().OrderBy(static set => set.Name.LocalName, StringComparer.Ordinal)];
                element.ReplaceNodes(sets.Cast<object>().ToArray());
            }

            // The schemas know replace and sum only. PowerSharp keeps these two as a marker; they are what happens without the attribute.
            if (element.Attribute(s_smil + "additive") is { Value: "base" or "none" } additive)
            {
                additive.Remove();
            }

            // The schemas require a name, and a motion has only this one.
            if (element.Name == s_animation + "animateMotion" && element.Attribute(s_smil + "attributeName") is null)
            {
                element.SetAttributeValue(s_smil + "attributeName", "x,y");
            }
        }

        // A link in a span of its own is a span in a link.
        foreach (XElement span in root.Descendants().Where(static element => element.Name.LocalName == "span" && element.Nodes().Count() == 1 && element.Elements().FirstOrDefault()?.Name == element.Name.Namespace + "a").ToArray())
        {
            XElement link = span.Elements().Single();
            span.ReplaceNodes(link.Nodes().ToArray());
            span.ReplaceWith(link);
            link.ReplaceNodes(span);
        }

        // A span without content in a paragraph with other content says nothing. In an empty paragraph it gives the height of the line.
        root.Descendants(s_text + "span").Where(static element => !element.Nodes().Any() && element.Ancestors().First(static parent => parent.Name == s_text + "p" || parent.Name == s_text + "h") is { } paragraph
            && (paragraph.Value.Length > 0 || paragraph.Descendants().Any(static other => other.Name != s_text + "span"))).ToList().ForEach(static element => element.Remove());

        // Programs break the lines of Base64 in different places.
        foreach (XElement data in root.Descendants(s_office + "binary-data"))
        {
            data.Value = string.Concat(data.Value.Where(static character => !char.IsWhiteSpace(character)));
        }

        // The order of the named styles is free.
        if (root.Element(s_office + "styles") is { } styles)
        {
            XElement[] sorted = [.. styles.Elements().OrderBy(static style => style.Name.LocalName, StringComparer.Ordinal).ThenBy(static style => (string?)style.Attributes().FirstOrDefault(static attribute => attribute.Name.LocalName is "family"), StringComparer.Ordinal)
                .ThenBy(static style => (string?)style.Attributes().FirstOrDefault(static attribute => attribute.Name.LocalName is "name"), StringComparer.Ordinal)];
            styles.ReplaceNodes(sorted.Cast<object>().ToArray());
        }

        // An empty title or description is none.
        root.Descendants().Where(static element => element.Name.NamespaceName == SvgNamespace && element.Name.LocalName is "title" or "desc" && element.IsEmptyOrBlank()).ToList().ForEach(static element => element.Remove());

        // The version of the format belongs to the file and not to what it says: a file without one gets the version that is written.
        if (root.Attribute(s_office + "version") is { } version)
        {
            version.Remove();
        }

        InlineDeclarations(root);
    }

    // What an attribute says that has the default of the schema, or an empty list.
    private static bool SaysNothing(XAttribute attribute)
    {
        return (attribute.Name.LocalName, attribute.Value) is ("class-names" or "cond-style-name" or "default-cell-style-name", "")
            or ("c", "1")
            or ("fixed" or "placeholder", "false")
            or ("show", "replace")
            or ("style-name", "")
            or ("use-banding-columns-styles" or "use-banding-rows-styles" or "use-first-column-styles" or "use-first-row-styles" or "use-last-column-styles" or "use-last-row-styles", "false")
            && !attribute.IsNamespaceDeclaration;
    }

    // The declarations of headers, footers and dates have names that only the pages refer to: each reference becomes what it stands for.
    private static void InlineDeclarations(XElement root)
    {
        foreach ((string declaration, string reference) in s_declarations)
        {
            XElement[] found = [.. root.Descendants().Where(element => element.Name.LocalName == declaration)];
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (XElement element in found)
            {
                _ = texts.TryAdd(element.Attributes().First(static attribute => attribute.Name.LocalName == "name").Value, "[" + element.Value + "]");
                element.Remove();
            }

            foreach (XAttribute attribute in root.Descendants().Attributes().Where(attribute => attribute.Name.LocalName == reference).ToArray())
            {
                attribute.Value = texts.GetValueOrDefault(attribute.Value, attribute.Value);
            }
        }
    }

    private static bool IsEmptyOrBlank(this XElement element)
    {
        return !element.HasElements && string.IsNullOrWhiteSpace(element.Value);
    }

    // Two styles with the same family and content are one. A style can refer to a list style, a data style or a page layout, so the names settle from the inside out.
    private static void InlineStyles(XElement root)
    {
        if (root.Element(s_office + "automatic-styles") is not { } automatic)
        {
            return;
        }

        var styles = new Dictionary<(string Family, string Name), XElement>();
        foreach (XElement style in automatic.Elements())
        {
            if ((string?)style.Attribute(s_style + "name") is { } name)
            {
                _ = styles.TryAdd((Family(style), name), style);
            }
        }

        var hashes = new Dictionary<XElement, string>();
        foreach (XElement style in styles.Values)
        {
            _ = Hash(style);
        }

        // The references outside of the automatic styles; the styles themselves go, because what refers to them now says what they are.
        foreach (XElement element in root.Descendants().Where(element => !element.Ancestors().Contains(automatic)).ToArray())
        {
            Resolve(element);
        }

        automatic.Remove();

        string Hash(XElement style)
        {
            if (hashes.TryGetValue(style, out string? known))
            {
                return known;
            }

            hashes[style] = "(cycle)";
            foreach (XElement element in style.DescendantsAndSelf())
            {
                Resolve(element);
            }

            var copy = new XElement(style);
            copy.SetAttributeValue(s_style + "name", null);
            foreach (XElement element in copy.DescendantsAndSelf())
            {
                element.ReplaceAttributes(element.Attributes().OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal).ToArray());
            }

            // A group of properties without any says nothing.
            copy.Elements().Where(static element => element.Name.LocalName.EndsWith("-properties", StringComparison.Ordinal) && !element.HasElements && !element.HasAttributes).Remove();

            // The text of the style itself instead of a hash, so that a difference can be read.
            StringBuilder text = new();
            foreach (XElement element in copy.DescendantsAndSelf())
            {
                text.Append(element.Name.LocalName).Append('(').AppendJoin(' ', element.Attributes().Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value)).Append(')');
            }

            return hashes[style] = "{" + text + "}";
        }

        void Resolve(XElement element)
        {
            foreach (XAttribute attribute in element.Attributes().ToArray())
            {
                string[] families = attribute.Name.LocalName switch
                {
                    "style-name" => ["style", "list-style", "page-layout"],
                    "text-style-name" or "parent-style-name" or "default-cell-style-name" => ["style"],
                    "list-style-name" => ["list-style"],
                    "page-layout-name" => ["page-layout"],
                    "data-style-name" => ["number"],
                    _ => [],
                };
                foreach (string family in families)
                {
                    XElement? style = styles.FirstOrDefault(pair => pair.Key.Name == attribute.Value && pair.Key.Family.StartsWith(family, StringComparison.Ordinal) && Fits(element, attribute, pair.Key.Family)).Value;
                    if (style is not null)
                    {
                        attribute.Value = Hash(style);
                        break;
                    }
                }
            }
        }
    }

    // The family that a reference means, where a name can stand for several styles.
    private static bool Fits(XElement element, XAttribute attribute, string family)
    {
        if (!family.StartsWith("style:", StringComparison.Ordinal))
        {
            return true;
        }

        string wanted = (attribute.Name.Namespace.NamespaceName, attribute.Name.LocalName, element.Name.LocalName) switch
        {
            (_, "text-style-name", _) => "paragraph",
            (_, "default-cell-style-name", _) or (_, _, "table-cell" or "covered-table-cell") => "table-cell",
            (_, _, "table-row") => "table-row",
            (_, _, "table-column") => "table-column",
            (_, _, "table") => "table",
            (_, _, "p" or "h") => "paragraph",
            (_, _, "span" or "a" or "list-level-style-bullet" or "list-level-style-number") => "text",
            (_, _, "page" or "master-page" or "handout-master" or "notes") when attribute.Name.Namespace.NamespaceName.EndsWith(":drawing:1.0", StringComparison.Ordinal) => "drawing-page",
            _ => string.Empty,
        };
        return wanted.Length == 0 || family == "style:" + wanted;
    }

    private static string Family(XElement style)
    {
        return style.Name.LocalName switch
        {
            "style" => "style:" + (string?)style.Attribute(s_style + "family"),
            "list-style" or "page-layout" => style.Name.LocalName,
            _ => "number",
        };
    }

    // An empty view box and one with the size of the shape in hundredths of a millimetre are the same coordinates.
    private static void FillEmptyViewBox(XElement geometry)
    {
        XAttribute? box = geometry.Attributes().FirstOrDefault(static attribute => attribute.Name.LocalName == "viewBox");
        string? width = Size(geometry.Parent, "width");
        string? height = Size(geometry.Parent, "height");
        if (box?.Value == "0 0 0 0" && width is not null && height is not null)
        {
            box.Value = "0 0 " + width + " " + height;
        }

        static string? Size(XElement? shape, string name)
        {
            string? length = shape?.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name)?.Value;
            return length?.EndsWith("hmm", StringComparison.Ordinal) == true ? length[..^3] : null;
        }
    }

    // A length in hundredths of a millimetre, the unit that LibreOffice counts in.
    private static string Length(Match match)
    {
        double value = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        double scale = match.Groups[2].Value switch { "cm" => 1000, "mm" => 100, "in" => 2540, "pt" => 2540 / 72.0, "pc" => 2540 / 6.0, _ => 2540 / 96.0 };
        return Math.Round(value * scale).ToString(CultureInfo.InvariantCulture) + "hmm";
    }

    // An angle in radians with the nine decimals that the writer has; a skew that is zero then is none.
    private static string Turn(Match match)
    {
        double angle = Math.Round(double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 9, MidpointRounding.AwayFromZero);
        return angle == 0 && match.Groups[1].Value != "rotate" ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{match.Groups[1].Value} ({angle}) ");
    }

    private static void Compare(XElement expected, XElement actual, string path, List<OdfDifference> differences)
    {
        string name = Name(expected);
        foreach (XName attribute in expected.Attributes().Concat(actual.Attributes()).Select(static attribute => attribute.Name).Distinct())
        {
            string? first = (string?)expected.Attribute(attribute);
            string? second = (string?)actual.Attribute(attribute);
            if (first != second)
            {
                differences.Add(new OdfDifference(path, first is null ? "added" : second is null ? "missing" : "changed", name + "@" + attribute.LocalName, (first ?? "none") + " and " + (second ?? "none")));
            }
        }

        string text = string.Concat(expected.Nodes().OfType<XText>().Select(static node => node.Value));
        string other = string.Concat(actual.Nodes().OfType<XText>().Select(static node => node.Value));
        if (text != other)
        {
            differences.Add(new OdfDifference(path, "changed", name, text + " and " + other));
        }

        XElement[] left = [.. expected.Elements()];
        XElement[] right = [.. actual.Elements()];
        int[,] length = new int[left.Length + 1, right.Length + 1];
        for (int i = left.Length - 1; i >= 0; i--)
        {
            for (int j = right.Length - 1; j >= 0; j--)
            {
                length[i, j] = Key(left[i]) == Key(right[j]) ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
            }
        }

        for (int i = 0, j = 0; i < left.Length || j < right.Length;)
        {
            if (i < left.Length && j < right.Length && Key(left[i]) == Key(right[j]))
            {
                Compare(left[i], right[j], string.Create(CultureInfo.InvariantCulture, $"{path}/{Name(left[i])}[{i}]"), differences);
                i++;
                j++;
            }
            else if (j == right.Length || (i < left.Length && length[i + 1, j] >= length[i, j + 1]))
            {
                differences.Add(new OdfDifference(path, "missing", Name(left[i]), Key(left[i])));
                i++;
            }
            else
            {
                differences.Add(new OdfDifference(path, "added", Name(right[j]), Key(right[j])));
                j++;
            }
        }
    }

    // Named things are matched by their name, everything else by its kind.
    private static string Key(XElement element)
    {
        string? name = element.Name.Namespace == s_style || element.Name.LocalName is "master-page" or "decl" ? (string?)element.Attributes().FirstOrDefault(static attribute => attribute.Name.LocalName == "name") : null;
        return element.Name.LocalName + (name is null ? string.Empty : " " + name);
    }

    private static string Name(XElement element)
    {
        return element.Name.LocalName;
    }

    [GeneratedRegex(@"(?<![\w.#-])(-?\d+(?:\.\d+)?)(cm|mm|in|pt|pc|px)\b")]
    private static partial Regex LengthPattern();

    [GeneratedRegex(@"(rotate|skewX|skewY)\s*\(\s*(-?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?)\s*\)\s*")]
    private static partial Regex TurnPattern();

    // The click of a shape as the start of an effect.
    [GeneratedRegex(@"^([^\s.;]+)\.(click|begin|end)$")]
    private static partial Regex EventPattern();

    // The folder of an object in the package: LibreOffice and PowerPoint write its path in two ways.
    [GeneratedRegex(@"^(?:\./)?(Object [^/]+)/?$")]
    private static partial Regex FolderPattern();
}
