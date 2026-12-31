// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// The rules of a presentation package that no schema states and that PowerPoint asks for: relationships with their targets, content types, parts that are reached, IDs that are unique, in range and point to something,
/// the grid of tables and the caches of charts. A package that breaks one of them is repaired or refused.
/// </summary>
internal static partial class PackageIntegrity
{
    private const string RelationshipIdNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationshipIdNamespace = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const uint FirstMasterId = 0x8000_0000;

    /// <summary>Finds what is wrong with a package.</summary>
    /// <param name="content">The package.</param>
    /// <returns>One line for each fault.</returns>
    public static IReadOnlyList<string> Find(byte[] content)
    {
        var faults = new List<string>();
        var parts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var zip = new ZipArchive(new MemoryStream(content)))
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                using Stream stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                if (!parts.TryAdd("/" + entry.FullName, copy.ToArray()))
                {
                    faults.Add("two parts are named /" + entry.FullName);
                }
            }
        }

        ContentTypes(parts, faults);
        var documents = new Dictionary<string, XDocument>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, byte[] data) in parts)
        {
            if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    documents[name] = XDocument.Load(new MemoryStream(data));
                }
                catch (System.Xml.XmlException exception)
                {
                    faults.Add($"{name}: {exception.Message}");
                }
            }
        }

        Dictionary<string, Dictionary<string, Link>> links = Relationships(parts, documents, faults);
        Reachable(parts, links, faults);
        foreach ((string name, XDocument document) in documents)
        {
            if (!name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase) && document.Root is { } root)
            {
                References(name, root, links.GetValueOrDefault(name), faults);
                Compatibility(name, root, faults);
                Extensions(name, root, faults);
                Tables(name, root, faults);
                Page(name, root, faults);
                Charts(name, root, faults);
            }
        }

        if (documents.TryGetValue("/ppt/presentation.xml", out XDocument? presentation))
        {
            Presentation(presentation.Root!, documents, links, faults);
        }

        // An embedded workbook is a package too.
        foreach ((string name, byte[] data) in parts.Where(static part => part.Key.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)))
        {
            faults.AddRange(Find(data).Select(fault => name + ": " + fault));
        }

        return faults;
    }

    private static void ContentTypes(Dictionary<string, byte[]> parts, List<string> faults)
    {
        if (!parts.TryGetValue("/[Content_Types].xml", out byte[]? data))
        {
            faults.Add("no content types");
            return;
        }

        XElement types = XDocument.Load(new MemoryStream(data)).Root!;
        string[] defaults = [.. types.Elements().Where(static element => element.Name.LocalName == "Default").Select(static element => (string)element.Attribute("Extension")!)];
        string[] overrides = [.. types.Elements().Where(static element => element.Name.LocalName == "Override").Select(static element => (string)element.Attribute("PartName")!)];
        faults.AddRange(defaults.Concat(overrides).GroupBy(static name => name, StringComparer.OrdinalIgnoreCase).Where(static group => group.Count() > 1).Select(static group => "two content types for " + group.Key));
        faults.AddRange(overrides.Where(name => !parts.ContainsKey(name) && !parts.ContainsKey(Uri.UnescapeDataString(name))).Select(static name => "a content type for the missing part " + name));
        foreach (string name in parts.Keys.Where(static name => name != "/[Content_Types].xml"))
        {
            string extension = Path.GetExtension(name).TrimStart('.');
            if (!overrides.Contains(name, StringComparer.OrdinalIgnoreCase) && !defaults.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                faults.Add("no content type for " + name);
            }
            else if (!overrides.Contains(name, StringComparer.OrdinalIgnoreCase) && extension == "xml" && !name.StartsWith("/customXml/", StringComparison.OrdinalIgnoreCase))
            {
                faults.Add("only the content type of XML for " + name);
            }
        }
    }

    private static Dictionary<string, Dictionary<string, Link>> Relationships(Dictionary<string, byte[]> parts, Dictionary<string, XDocument> documents, List<string> faults)
    {
        var all = new Dictionary<string, Dictionary<string, Link>>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, XDocument document) in documents.Where(static pair => pair.Key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
        {
            string source = name.Replace("/_rels/", "/", StringComparison.Ordinal)[..^5];
            if (source != "/" && !parts.ContainsKey(source))
            {
                faults.Add("relationships of the missing part " + source);
            }

            var own = new Dictionary<string, Link>(StringComparer.Ordinal);
            all[source] = own;
            foreach (XElement element in document.Root!.Elements())
            {
                string id = (string)element.Attribute("Id")!;
                string target = (string)element.Attribute("Target")!;
                bool isExternal = (string?)element.Attribute("TargetMode") == "External";
                if (!isExternal)
                {
                    target = Uri.UnescapeDataString(new Uri(new Uri("http://package" + source), target).AbsolutePath);
                    if (!parts.ContainsKey(target))
                    {
                        faults.Add($"{source}: {id} points to the missing part {target}");
                    }
                }
                else if (target.Length == 0 || !Uri.TryCreate(target, UriKind.RelativeOrAbsolute, out _) || IsNoTarget(target, isLink: ((string)element.Attribute("Type")!).EndsWith("/hyperlink", StringComparison.Ordinal)))
                {
                    faults.Add($"{source}: the target of {id} is no URI: {target}");
                }

                if (!own.TryAdd(id, new Link(((string)element.Attribute("Type")!).Split('/')[^1], target, isExternal)))
                {
                    faults.Add($"{source}: two relationships {id}");
                }
            }
        }

        return all;
    }

    private static void Reachable(Dictionary<string, byte[]> parts, Dictionary<string, Dictionary<string, Link>> links, List<string> faults)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var open = new Stack<string>(["/"]);
        while (open.TryPop(out string? source))
        {
            foreach (Link link in links.GetValueOrDefault(source)?.Values.Where(static link => !link.IsExternal) ?? [])
            {
                if (seen.Add(link.Target))
                {
                    open.Push(link.Target);
                }
            }
        }

        faults.AddRange(parts.Keys.Where(name => !seen.Contains(name) && name != "/[Content_Types].xml" && !name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)).Select(static name => "nothing leads to " + name));
    }

    // The target of a link is an IRI: PowerPoint 16.118.1 for macOS writes letters outside of ASCII, a bar and everything behind the first number sign as they were typed.
    private static bool IsNoTarget(string target, bool isLink)
    {
        string address = isLink ? target.Split('#')[0] : target;
        return address.Any(character => character is <= ' ' or '\u007F' or '<' or '>' or '"' or '{' or '}' or '\\' or '^' or '`' || (!isLink && character is (> '~' or '|'))) || BadEscape().IsMatch(address);
    }

    private static void References(string name, XElement root, Dictionary<string, Link>? links, List<string> faults)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (XAttribute attribute in root.DescendantsAndSelf().Attributes().Where(static attribute => attribute.Name.NamespaceName is RelationshipIdNamespace or StrictRelationshipIdNamespace))
        {
            if (attribute.Value.Length == 0)
            {
                if (attribute.Parent!.Name.LocalName is not ("hlinkClick" or "hlinkHover" or "hlinkMouseOver" or "blip"))
                {
                    faults.Add($"{name}: an empty relationship ID in {attribute.Parent.Name.LocalName}");
                }
                else if (attribute.Parent.Name.LocalName != "blip" && attribute.Parent.Attribute("action") is null && attribute.Parent.Attribute("invalidUrl") is null && !attribute.Parent.Elements().Any())
                {
                    faults.Add($"{name}: a link without target and action");
                }
            }
            else if (links is null || !links.ContainsKey(attribute.Value))
            {
                faults.Add($"{name}: {attribute.Parent!.Name.LocalName} uses the missing relationship {attribute.Value}");
            }

            _ = used.Add(attribute.Value);

            // PowerPoint removes an image layer whose original has another relationship type or format.
            if (attribute.Parent!.Name.LocalName == "imgLayer" && links?.GetValueOrDefault(attribute.Value) is { } original && (original.Type != "hdphoto" || !original.Target.EndsWith(".wdp", StringComparison.OrdinalIgnoreCase)))
            {
                faults.Add($"{name}: the original of an image layer is not HD Photo ({original.Type}, {original.Target})");
            }
        }

        // These are found by their type and need no reference in the markup.
        faults.AddRange((links ?? []).Where(link => !used.Contains(link.Key) && link.Value.Type is "image" or "hyperlink" or "chart" or "chartEx" or "oleObject" or "audio" or "video" or "media" or "package" or "font" or "tags" or "control").Select(link => $"{name}: nothing uses {link.Key} ({link.Value.Type})"));
    }

    private static void Compatibility(string name, XElement root, List<string> faults)
    {
        foreach (XElement element in root.DescendantsAndSelf())
        {
            string? prefixes = element.Name == XName.Get("Choice", CompatibilityNamespace) ? (string?)element.Attribute("Requires") : (string?)element.Attribute(XName.Get("Ignorable", CompatibilityNamespace));
            foreach (string prefix in prefixes?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [])
            {
                if (element.GetNamespaceOfPrefix(prefix) is null)
                {
                    faults.Add($"{name}: the prefix {prefix} of {element.Name.LocalName} is not declared");
                }
            }
        }
    }

    private static void Extensions(string name, XElement root, List<string> faults)
    {
        // Every series that a filter hides has an extension of its own.
        foreach (XElement list in root.Descendants().Where(static element => element.Name.LocalName == "extLst"))
        {
            faults.AddRange(list.Elements().Where(static element => !element.Elements().Any(static child => child.Name.LocalName.StartsWith("filtered", StringComparison.Ordinal))).GroupBy(static element => (string?)element.Attribute("uri"), StringComparer.OrdinalIgnoreCase).Where(static group => group.Key is not null && group.Count() > 1).Select(group => $"{name}: two extensions {group.Key} in {list.Parent?.Name.LocalName}"));
        }
    }

    private static void Tables(string name, XElement root, List<string> faults)
    {
        foreach (XElement table in root.Descendants().Where(static element => element.Name.LocalName == "tbl" && element.Name.NamespaceName.Contains("drawingml", StringComparison.Ordinal)))
        {
            int columns = table.Elements().Single(static element => element.Name.LocalName == "tblGrid").Elements().Count(static element => element.Name.LocalName == "gridCol");
            XElement[][] rows = [.. table.Elements().Where(static element => element.Name.LocalName == "tr").Select(static row => row.Elements().Where(static cell => cell.Name.LocalName == "tc").ToArray())];
            if (columns == 0 || rows.Length == 0)
            {
                faults.Add($"{name}: a table of {rows.Length} rows and {columns} columns");
            }

            for (int row = 0; row < rows.Length; row++)
            {
                if (rows[row].Length != columns)
                {
                    faults.Add($"{name}: row {row} has {rows[row].Length} cells for {columns} columns");
                    continue;
                }

                for (int column = 0; column < columns; column++)
                {
                    XElement cell = rows[row][column];
                    int width = (int?)cell.Attribute("gridSpan") ?? 1;
                    int height = (int?)cell.Attribute("rowSpan") ?? 1;
                    if (width < 1 || height < 1 || column + width > columns || row + height > rows.Length)
                    {
                        faults.Add($"{name}: the cell {row},{column} spans {height} rows and {width} columns of a table of {rows.Length} by {columns}");
                        continue;
                    }

                    for (int y = row; y < row + height; y++)
                    {
                        for (int x = column; x < column + width; x++)
                        {
                            if ((x > column && rows[y][x].Attribute("hMerge") is null) || (y > row && rows[y][x].Attribute("vMerge") is null))
                            {
                                faults.Add($"{name}: the cell {y},{x} belongs to {row},{column} and does not say so");
                            }
                        }
                    }
                }
            }
        }
    }

    private static void Page(string name, XElement root, List<string> faults)
    {
        XElement? tree = root.Elements().FirstOrDefault(static element => element.Name.LocalName == "cSld")?.Elements().FirstOrDefault(static element => element.Name.LocalName == "spTree");
        if (tree is null)
        {
            return;
        }

        // The two forms of an alternative may have one ID, and Office gives the picture of an OLE object the ID 0.
        string[] ids = [.. tree.Descendants().Where(static element => element.Name.LocalName == "cNvPr" && !element.Ancestors().Any(static ancestor => ancestor.Name == XName.Get("Fallback", CompatibilityNamespace) || ancestor.Name.LocalName == "oleObj")).Select(static element => (string)element.Attribute("id")!)];
        faults.AddRange(ids.GroupBy(static id => id, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(group => $"{name}: {group.Count()} shapes have the ID {group.Key}"));
        faults.AddRange(ids.Where(static id => !uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out uint value) || value is 0 or > int.MaxValue).Select(id => $"{name}: the shape ID {id} is out of range"));
        HashSet<string> known = ids.ToHashSet(StringComparer.Ordinal);

        // PowerPoint repairs a slide with any other connector and removes its shapes.
        foreach (XElement connector in tree.Descendants().Where(static element => element.Name.LocalName == "cxnSp"))
        {
            string? preset = (string?)connector.Descendants().FirstOrDefault(static element => element.Name.LocalName == "prstGeom")?.Attribute("prst");
            if (preset is not ("line" or "straightConnector1" or "bentConnector2" or "bentConnector3" or "bentConnector4" or "bentConnector5" or "curvedConnector2" or "curvedConnector3" or "curvedConnector4" or "curvedConnector5"))
            {
                faults.Add($"{name}: a connector with the geometry {preset ?? "of no preset"}");
            }
        }

        foreach (XElement element in root.Descendants())
        {
            string? target = element.Name.LocalName switch
            {
                "spTgt" or "bldP" or "bldGraphic" or "bldDgm" or "bldOleChart" or "inkTgt" => (string?)element.Attribute("spid"),
                "stCxn" or "endCxn" => (string?)element.Attribute("id"),
                _ => null,
            };
            if (target is not null && !known.Contains(target))
            {
                faults.Add($"{name}: {element.Name.LocalName} points to the missing shape {target}");
            }

            if (element.Name.LocalName == "ph" && element.Ancestors().Any(static ancestor => ancestor.Name.LocalName == "grpSp"))
            {
                faults.Add($"{name}: a placeholder inside a group");
            }
        }

        XElement? timing = root.Elements().FirstOrDefault(static element => element.Name.LocalName == "timing");
        if (timing is not null)
        {
            string?[] nodes = [.. timing.Descendants().Where(static element => element.Name.LocalName == "cTn").Select(static element => (string?)element.Attribute("id"))];
            faults.AddRange(nodes.GroupBy(static id => id, StringComparer.Ordinal).Where(static group => group.Key is not null && group.Count() > 1).Select(group => $"{name}: two time nodes {group.Key}"));
            faults.AddRange(timing.Descendants().Where(static element => element.Name.LocalName == "tn" && element.Attribute("val") is not null).Select(static element => (string)element.Attribute("val")!).Where(value => !nodes.Contains(value, StringComparer.Ordinal)).Select(value => $"{name}: a condition waits for the missing time node {value}"));
            foreach (XElement build in timing.Elements().Where(static element => element.Name.LocalName == "bldLst").Elements())
            {
                string? shape = (string?)build.Attribute("spid");
                string? group = (string?)build.Attribute("grpId");
                if (!timing.Descendants().Any(element => element.Name.LocalName == "cTn" && (string?)element.Attribute("grpId") == group && element.Descendants().Any(target => target.Name.LocalName == "spTgt" && (string?)target.Attribute("spid") == shape)))
                {
                    faults.Add($"{name}: the build of shape {shape} in group {group} has no effect");
                }
            }

            faults.AddRange(timing.Descendants().Where(static element => element.Name.LocalName is "childTnLst" or "subTnLst" or "tnLst" or "bldLst" && !element.HasElements).Select(element => $"{name}: an empty {element.Name.LocalName}"));
        }
    }

    private static void Charts(string name, XElement root, List<string> faults)
    {
        if (root.Name.LocalName != "chartSpace")
        {
            return;
        }

        if (root.Descendants().Any(static element => element.Name.LocalName == "scatterStyle" && (string?)element.Attribute("val") == "none"))
        {
            faults.Add($"{name}: PowerPoint repairs a chart with the scatter style none");
        }

        foreach (XElement cache in root.Descendants().Where(static element => element.Name.LocalName is "numCache" or "strCache" or "numLit" or "strLit" or "lvl"))
        {
            XElement[] points = [.. cache.Elements().Where(static element => element.Name.LocalName == "pt")];
            XElement? count = (cache.Name.LocalName == "lvl" ? cache.Parent! : cache).Elements().FirstOrDefault(static element => element.Name.LocalName == "ptCount");
            int size = (int?)count?.Attribute("val") ?? int.MaxValue;
            int previous = -1;
            foreach (XElement point in points)
            {
                int index = (int?)point.Attribute("idx") ?? -1;
                string? value = point.Elements().FirstOrDefault(static element => element.Name.LocalName == "v")?.Value;
                if (index <= previous || index >= size)
                {
                    faults.Add($"{name}: the point {index} of {size} comes after {previous}");
                }

                previous = index;
                if (cache.Name.LocalName.StartsWith("num", StringComparison.Ordinal) && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && value?.StartsWith('#') != true)
                {
                    faults.Add($"{name}: '{value}' is no number");
                }
                else if (cache.Name.LocalName.StartsWith("num", StringComparison.Ordinal) && value is "NaN" or "INF" or "-INF" or "Infinity" or "-Infinity" or "∞" or "-∞")
                {
                    faults.Add($"{name}: '{value}' is no number of a workbook");
                }
            }
        }

        XElement[] series = [.. root.Descendants().Where(static element => element.Name.LocalName == "ser" && element.Parent!.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal))];
        foreach (string child in new[] { "idx", "order" })
        {
            faults.AddRange(series.Select(one => (string?)one.Elements().FirstOrDefault(element => element.Name.LocalName == child)?.Attribute("val")).GroupBy(static value => value, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(group => $"{name}: {group.Count()} series have the {child} {group.Key}"));
        }

        XElement? plot = root.Descendants().FirstOrDefault(static element => element.Name.LocalName == "plotArea");
        if (plot is not null && plot.Name.NamespaceName.EndsWith("/chart", StringComparison.Ordinal))
        {
            string[] axes = [.. plot.Elements().Where(static element => element.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal)).Select(static axis => (string)axis.Elements().First(static element => element.Name.LocalName == "axId").Attribute("val")!)];
            string[] uses = [.. plot.Elements().Where(static element => element.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal)).Elements().Where(static element => element.Name.LocalName == "axId").Select(static element => (string)element.Attribute("val")!)];
            string[] crossings = [.. plot.Descendants().Where(static element => element.Name.LocalName == "crossAx").Select(static element => (string)element.Attribute("val")!)];
            faults.AddRange(axes.GroupBy(static id => id, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(group => $"{name}: two axes {group.Key}"));
            faults.AddRange(uses.Concat(crossings).Where(id => id != "0" && !axes.Contains(id, StringComparer.Ordinal)).Select(id => $"{name}: the axis {id} is missing"));
            faults.AddRange(axes.Where(id => !uses.Contains(id, StringComparer.Ordinal)).Select(id => $"{name}: no group uses the axis {id}"));
            if (!plot.Elements().Any(static element => element.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal)))
            {
                faults.Add($"{name}: a plot area without a chart");
            }
        }
    }

    private static void Presentation(XElement root, Dictionary<string, XDocument> documents, Dictionary<string, Dictionary<string, Link>> links, List<string> faults)
    {
        Dictionary<string, Link> own = links["/ppt/presentation.xml"];
        string RelationshipId(XElement element)
        {
            return element.Attributes().Single(static attribute => attribute.Name.LocalName == "id" && attribute.Name.NamespaceName.Length > 0).Value;
        }

        IEnumerable<XElement> List(string list)
        {
            return root.Elements().Where(element => element.Name.LocalName == list).Elements().Where(static element => element.Name.LocalName != "extLst");
        }

        uint[] slides = [.. List("sldIdLst").Select(static element => (uint)element.Attribute("id")!)];
        faults.AddRange(slides.Where(static id => id is < 256 or >= FirstMasterId - 1).Select(static id => $"the slide ID {id} is out of range"));
        faults.AddRange(slides.GroupBy(static id => id).Where(static group => group.Count() > 1).Select(static group => $"two slides have the ID {group.Key}"));
        faults.AddRange(List("sldIdLst").Select(RelationshipId).GroupBy(static id => id, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(static group => $"the slide {group.Key} is there twice"));

        var ids = new List<uint?>();
        foreach (XElement element in List("sldMasterIdLst"))
        {
            ids.Add((uint?)element.Attribute("id"));
            string master = own[RelationshipId(element)].Target;
            if (!documents.TryGetValue(master, out XDocument? page))
            {
                continue;
            }

            XElement[] layouts = [.. page.Root!.Elements().Where(static child => child.Name.LocalName == "sldLayoutIdLst").Elements()];
            ids.AddRange(layouts.Select(static layout => (uint?)layout.Attribute("id")));
            string[] listed = [.. layouts.Select(layout => links[master][RelationshipId(layout)].Target)];
            string[] linked = [.. links[master].Values.Where(static link => link.Type == "slideLayout").Select(static link => link.Target)];
            faults.AddRange(linked.Except(listed, StringComparer.OrdinalIgnoreCase).Select(layout => $"{master} does not list {layout}"));
            faults.AddRange(listed.Where(layout => links[layout].Values.Single(static link => link.Type == "slideMaster").Target is { } target && !string.Equals(target, master, StringComparison.OrdinalIgnoreCase)).Select(layout => $"{layout} has another master than {master}"));
        }

        faults.AddRange(ids.Where(static id => id is null or < FirstMasterId).Select(static id => $"the ID {id} of a master or layout is out of range"));
        faults.AddRange(ids.GroupBy(static id => id).Where(static group => group.Count() > 1).Select(static group => $"two masters or layouts have the ID {group.Key}"));

        foreach ((string name, Dictionary<string, Link> page) in links.Where(static pair => pair.Key.StartsWith("/ppt/slides/", StringComparison.Ordinal) || pair.Key.StartsWith("/ppt/notesSlides/", StringComparison.Ordinal)))
        {
            foreach (string type in name.StartsWith("/ppt/slides/", StringComparison.Ordinal) ? new[] { "slideLayout" } : ["slide", "notesMaster"])
            {
                if (page.Values.Count(link => link.Type == type) is not 1 and int count)
                {
                    faults.Add($"{name} has {count} relationships of the type {type}");
                }
            }
        }

        XElement[] sections = [.. root.Descendants().Where(static element => element.Name.LocalName == "sectionLst").Elements()];
        uint[] placed = [.. sections.Descendants().Where(static element => element.Name.LocalName == "sldId").Select(static element => (uint)element.Attribute("id")!)];
        if (sections.Length > 0 && !placed.Order().SequenceEqual(slides.Order()))
        {
            faults.Add("the sections do not hold every slide once");
        }

        faults.AddRange(sections.GroupBy(static section => (string)section.Attribute("id")!, StringComparer.OrdinalIgnoreCase).Where(static group => group.Count() > 1).Select(static group => $"two sections {group.Key}"));
        faults.AddRange(List("custShowLst").Descendants().Where(static element => element.Name.LocalName == "sld").Select(RelationshipId).Where(id => own.GetValueOrDefault(id)?.Type != "slide" || !List("sldIdLst").Any(slide => RelationshipId(slide) == id)).Select(static id => $"a custom show has the missing slide {id}"));
        faults.AddRange(List("custShowLst").GroupBy(static show => (string)show.Attribute("id")!, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(static group => $"two custom shows {group.Key}"));
    }

    [GeneratedRegex("%(?![0-9A-Fa-f]{2})")]
    private static partial Regex BadEscape();

    private sealed record Link(string Type, string Target, bool IsExternal);
}
