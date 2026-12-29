// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using PowerSharp.Conformance.Corpora;

namespace PowerSharp.Conformance.Charts.Injection;

/// <summary>Where the injector puts something, by the kinds of anchors that preserved content has (S01.05).</summary>
internal enum InjectionKind
{
    /// <summary>An unknown element before all children.</summary>
    First,

    /// <summary>An unknown element between two children.</summary>
    Between,

    /// <summary>An unknown element behind all children, but before a list of extensions.</summary>
    Last,

    /// <summary>An unknown attribute.</summary>
    Attribute,

    /// <summary>An entry of the list of extensions.</summary>
    Extension,

    /// <summary>An unknown relationship of the part, with its target.</summary>
    Part,
}

/// <summary>
/// Puts content that nothing knows into the parts of a chart: chart, extended chart, style, colors and drawing (T16.02.05). Each piece has a number. An extension refers to a picture of its own by a relationship, which a
/// writer may rename.
/// </summary>
internal static class ChartInjector
{
    public const string Unknown = "urn:powersharp:injected";

    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string StrictC = "http://purl.oclc.org/ooxml/drawingml/chart";
    private const string Cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private const string Cs = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";
    private const string R = FixtureDeck.OfficeRelationship;

    private static readonly XNamespace s_x = Unknown;
    // A Strict file has the relationships of what it keeps in its own namespace.
    private static readonly XNamespace s_strict = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // The elements with a list of extensions in the schemas, but for those of the data, which have a value for each point.
    private static readonly HashSet<string> s_extensible = new(StringComparer.Ordinal)
    {
        "chartSpace", "chart", "plotArea", "ser", "dPt", "dLbls", "dLbl", "catAx", "valAx", "dateAx", "serAx", "legend", "legendEntry", "title", "view3D", "marker", "trendline", "trendlineLbl", "errBars", "manualLayout", "layout",
        "scaling", "numRef", "strRef", "multiLvlStrRef", "numCache", "strCache", "barChart", "bar3DChart", "lineChart", "line3DChart", "areaChart", "area3DChart", "pieChart", "pie3DChart", "doughnutChart", "ofPieChart",
        "radarChart", "scatterChart", "surfaceChart", "surface3DChart", "stockChart", "bubbleChart", "upDownBars", "dTable", "dispUnits", "series", "axis", "dataLabels", "dataLabel", "dataPt", "chartStyle", "colorStyle",
    };

    // Elements with a text or with nothing but values, and those of DrawingML that charts give another namespace.
    private static readonly HashSet<string> s_skipped = new(StringComparer.Ordinal)
    {
        "v", "f", "pt", "lvl", "x", "y", "formatCode", "rich", "txPr", "spPr", "bodyPr", "lstStyle", "style", "extLst", "ext", "clrMapOvr", "txBody", "defRPr", "binary", "geoCache", "nvSpPr", "nvPicPr", "nvCxnSpPr",
        "nvGrpSpPr", "nvGraphicFramePr", "grpSpPr", "blipFill", "xfrm", "from", "to",
    };

    /// <summary>Tells whether a part gets something: a chart or what belongs to one.</summary>
    /// <param name="root">Its root.</param>
    public static bool IsChartPart(XElement root)
    {
        return root.Name.NamespaceName is C or StrictC or Cs or ChartDecks.ExtendedNamespace;
    }

    /// <summary>Adds everything to one part.</summary>
    /// <param name="package">The package.</param>
    /// <param name="part">The part.</param>
    /// <returns>How much of each kind was added.</returns>
    public static Dictionary<InjectionKind, int> Inject(ChartPackage package, string part)
    {
        XElement root = package.Xml(part);
        Dictionary<InjectionKind, int> counts = Enum.GetValues<InjectionKind>().ToDictionary(static kind => kind, static _ => 0);
        int number = 0;
        string own = root.Name.NamespaceName;
        foreach (XElement element in root.DescendantsAndSelf().Where(element => IsTarget(element, own)).ToArray())
        {
            XElement[] children = [.. element.Elements().Where(static child => child.Name.LocalName != "extLst")];
            children[0].AddBeforeSelf(New(InjectionKind.First));
            if (children.Length > 1)
            {
                children[children.Length / 2].AddBeforeSelf(New(InjectionKind.Between));
            }

            children[^1].AddAfterSelf(New(InjectionKind.Last));
            counts[InjectionKind.Attribute]++;
            element.SetAttributeValue(s_x + "note", (++number).ToString(CultureInfo.InvariantCulture));
            if (element.Name.NamespaceName != Cdr && s_extensible.Contains(element.Name.LocalName))
            {
                XElement? list = element.Element(element.Name.Namespace + "extLst");
                if (list is null)
                {
                    element.Add(list = new XElement(element.Name.Namespace + "extLst"));
                }

                counts[InjectionKind.Extension]++;
                list.Add(new XElement(list.Name.Namespace + "ext", new XAttribute("uri", "{0F0F0F0F-1111-2222-3333-" + (++number).ToString("D12", CultureInfo.InvariantCulture) + "}"),
                    new XElement(s_x + "future", new XAttribute(XNamespace.Xmlns + "x", Unknown), new XAttribute(s_r + "id", "rIdInjected"), new XElement(s_x + "text", " kept  text "))));
            }
        }

        package.SetXml(part, root);
        package.AddDefault("png", "image/png");
        package["ppt/media/injected.png"] = FixtureDeck.Png;
        package.AddRelationship(part, "rIdInjected", R + "image", "../media/injected.png");
        package["ppt/injected/" + part.Replace('/', '-').Replace(".xml", ".png", StringComparison.Ordinal)] = [.. FixtureDeck.Png, 0];
        package.AddRelationship(part, "rIdUnknown", "urn:powersharp:injected:relationship", "../injected/" + part.Replace('/', '-').Replace(".xml", ".png", StringComparison.Ordinal));
        counts[InjectionKind.Part]++;
        return counts;

        XElement New(InjectionKind kind)
        {
            counts[kind]++;
            return new XElement(s_x + "thing", new XAttribute(XNamespace.Xmlns + "x", Unknown), new XAttribute("n", ++number), new XElement(s_x + "inner", "a b"));
        }
    }

    /// <summary>Lists what was injected into a part with its place: the path of the owner, the nearest known sibling on each side, and the markup. A relationship is its type and the hash of its target.</summary>
    /// <param name="package">The package.</param>
    /// <param name="part">The part.</param>
    public static IReadOnlyList<string> Find(ChartPackage package, string part, XElement? input = null)
    {
        XElement root = package.Xml(part);
        Dictionary<string, (string Type, string Target, bool IsLink)> relationships = package.Relationships(part);
        var known = input?.Descendants().Select(static element => Path(element.Parent!) + "/" + element.Name.LocalName).ToHashSet(StringComparer.Ordinal);
        List<string> found = [];
        foreach (XElement element in root.DescendantsAndSelf())
        {
            if (element.Attribute(s_x + "note") is { } note)
            {
                found.Add(Path(element) + " @note=" + note.Value);
            }

            if (element.Name == s_x + "thing")
            {
                found.Add(Path(element.Parent!) + " after " + Sibling(element.ElementsBeforeSelf().Reverse().Where(IsOfInput)) + " before " + Sibling(element.ElementsAfterSelf().Where(IsOfInput)) + ": " + Text(element));
            }
            else if (element.Name == s_x + "future")
            {
                found.Add(Path(element.Parent!.Parent!.Parent!) + " " + element.Parent.Attribute("uri")!.Value + ": " + Text(element));
            }
        }

        found.AddRange(relationships.Values.Where(static relationship => relationship.Type.StartsWith(Unknown, StringComparison.Ordinal)).Select(relationship => "part " + relationship.Type + " " + Hash(relationship.Target)));
        return found;

        // The writer adds elements that the input leaves out (SR-CHM-131); they are no neighbours.
        bool IsOfInput(XElement element)
        {
            return known is null || known.Contains(Path(element.Parent!) + "/" + element.Name.LocalName);
        }

        string Text(XElement element)
        {
            var copy = new XElement(element);
            foreach (XAttribute strict in copy.DescendantsAndSelf().Attributes(s_strict + "id").ToArray())
            {
                XElement owner = strict.Parent!;
                strict.Remove();
                owner.SetAttributeValue(s_r + "id", strict.Value);
            }

            foreach (XAttribute id in copy.DescendantsAndSelf().Attributes(s_r + "id"))
            {
                id.Value = relationships.TryGetValue(id.Value, out (string Type, string Target, bool IsLink) relationship) ? relationship.Type.Replace(s_strict.NamespaceName, s_r.NamespaceName, StringComparison.Ordinal) + " " + Hash(relationship.Target) : "no relationship " + id.Value;
            }

            copy.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
            return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        string Hash(string target)
        {
            return package.Has(target) ? Convert.ToHexString(SHA256.HashData(package[target]))[..8] : "no part " + target;
        }
    }

    private static bool IsTarget(XElement element, string own)
    {
        return (element.Name.NamespaceName == own || element.Name.NamespaceName == Cdr)
            && !s_skipped.Contains(element.Name.LocalName)
            && element.Elements().Any(child => child.Name.NamespaceName == element.Name.NamespaceName && child.Name.LocalName != "extLst")
            && !element.Ancestors().Any(static ancestor => ancestor.Name.LocalName is "ext" or "AlternateContent" || s_skipped.Contains(ancestor.Name.LocalName));
    }

    private static string Sibling(IEnumerable<XElement> siblings)
    {
        return siblings.FirstOrDefault(static sibling => sibling.Name.Namespace != s_x) is { } sibling ? sibling.Name.LocalName : "-";
    }

    private static string Path(XElement element)
    {
        return string.Join('/', element.AncestorsAndSelf().Reverse().Select(static step => step.Name.LocalName + "[" + step.ElementsBeforeSelf(step.Name).Count().ToString(CultureInfo.InvariantCulture) + "]"));
    }
}
