// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Charts;

/// <summary>The parts of a saved deck with charts, for the suites of S16.02. A name has no slash at the start.</summary>
internal sealed class ChartPackage
{
    private static readonly string[] s_families = ["ppt/charts/", "ppt/drawings/"];

    private readonly SortedDictionary<string, byte[]> _parts = new(StringComparer.Ordinal);

    private ChartPackage()
    {
    }

    /// <summary>Gets the names of all parts, in order.</summary>
    public IEnumerable<string> Names => _parts.Keys;

    /// <summary>Gets the XML parts of the charts: charts, extended charts, styles, colors, theme overrides and drawings.</summary>
    public IEnumerable<string> ChartFamily => Names.Where(static name => s_families.Any(folder => name.StartsWith(folder, StringComparison.Ordinal)) && name.EndsWith(".xml", StringComparison.Ordinal));

    public byte[] this[string name]
    {
        get => _parts[name];
        set => _parts[name] = value;
    }

    public static ChartPackage Read(byte[] package)
    {
        var result = new ChartPackage();
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream content = entry.Open();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            result._parts.Add(entry.FullName, copy.ToArray());
        }

        return result;
    }

    public bool Has(string name)
    {
        return _parts.ContainsKey(name);
    }

    public XElement Xml(string name)
    {
        return XElement.Load(new MemoryStream(_parts[name]), System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    public void SetXml(string name, XElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(stream, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            root.Save(writer);
        }

        _parts[name] = stream.ToArray();
    }

    /// <summary>Gets the relationships of a part: the type, the target as a part name or as the link that it is, by ID.</summary>
    public Dictionary<string, (string Type, string Target, bool IsLink)> Relationships(string part)
    {
        string name = ChartCorpus.RelationshipsOf(part);
        return Has(name)
            ? Xml(name).Elements().ToDictionary(static relationship => relationship.Attribute("Id")!.Value, relationship =>
            {
                bool isLink = (string?)relationship.Attribute("TargetMode") == "External";
                string target = relationship.Attribute("Target")!.Value;
                return (relationship.Attribute("Type")!.Value, isLink ? target : new Uri(new Uri("pack:///" + part), target).AbsolutePath.TrimStart('/'), isLink);
            })
            : [];
    }

    /// <summary>Adds a relationship.</summary>
    public void AddRelationship(string part, string id, string type, string target)
    {
        string name = ChartCorpus.RelationshipsOf(part);
        XNamespace ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        XElement root = Has(name) ? Xml(name) : new XElement(ns + "Relationships");
        root.Add(new XElement(ns + "Relationship", new XAttribute("Id", id), new XAttribute("Type", type), new XAttribute("Target", target)));
        SetXml(name, root);
    }

    /// <summary>Adds the content type of an extension when it is not there.</summary>
    public void AddDefault(string extension, string contentType)
    {
        XElement root = Xml("[Content_Types].xml");
        if (!root.Elements().Any(element => string.Equals((string?)element.Attribute("Extension"), extension, StringComparison.OrdinalIgnoreCase)))
        {
            root.AddFirst(new XElement(root.Name.Namespace + "Default", new XAttribute("Extension", extension), new XAttribute("ContentType", contentType)));
            SetXml("[Content_Types].xml", root);
        }
    }

    public byte[] ToArray()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string name in Names.OrderBy(static name => name == "[Content_Types].xml" ? 0 : 1))
            {
                using Stream entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write(_parts[name]);
            }
        }

        return stream.ToArray();
    }
}
