// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// The outlines of the regions of a map (<c>cx:geoCache</c>, SR-CHM-107). The element is kept content of the settings, so that it goes back into the file as it was; nothing fetches or refreshes it, and only outlines of the caller replace it. The content that
/// <see cref="RegionMapSettings.Cache"/> names is put into the blob store of the presentation when somebody asks for it.
/// </summary>
internal static class GeographyCacheMapper
{
    /// <summary>The name of the element that has the cache.</summary>
    public const string Geography = "geography";

    private static readonly ConditionalWeakTable<PreservedPayload, Entry> s_entries = [];

    /// <summary>Gets the cache of a map.</summary>
    /// <param name="settings">The settings of the map.</param>
    /// <returns>The cache, or <see langword="null"/> when the file has none.</returns>
    public static GeoCacheBlob? GetCache(RegionMapSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Find(settings) is not { } payload || !s_entries.TryGetValue(payload, out Entry? entry) && (entry = Read(payload)) is null)
        {
            return null;
        }

        s_entries.AddOrUpdate(payload, entry);
        if (settings.Presentation is { } presentation && !presentation.Blobs.Contains(entry.Blob.Content))
        {
            _ = presentation.Blobs.Add(entry.Content);
        }

        return entry.Blob;
    }

    /// <summary>Tells whether a map has outlines, without reading them.</summary>
    /// <param name="settings">The settings of the map.</param>
    /// <returns><see langword="true"/> when the element is there.</returns>
    public static bool HasCache(RegionMapSettings settings)
    {
        return Find(settings) is not null;
    }

    /// <summary>Gets what the outlines of a map are of.</summary>
    /// <param name="settings">The settings of the map.</param>
    /// <returns>The regions, none for a form that nobody can read; or <see langword="null"/> when the map has no outlines or an empty list of them.</returns>
    public static MapOutlines? GetOutlines(RegionMapSettings settings)
    {
        if (Find(settings) is not { } payload)
        {
            return null;
        }

        var outlines = new MapOutlines([], new HashSet<string>(StringComparer.OrdinalIgnoreCase), []);

        // The encoded form has neither of the brackets.
        if (payload.TextContains("binary>") || payload.Text is not { } text)
        {
            return outlines;
        }

        try
        {
            using XmlReader reader = CreateReader(payload, text);
            string? type = null;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != ChartExNamespaces.Cx)
                {
                    continue;
                }

                if (reader.LocalName == "geoDataEntityQuery")
                {
                    type = reader.GetAttribute("entityType");
                }
                else if (reader.LocalName == "geoData")
                {
                    _ = outlines.Ids.Add(reader.GetAttribute("entityId") ?? string.Empty);
                    _ = outlines.Names.Add(reader.GetAttribute("entityName") ?? string.Empty);
                    _ = type is not null && outlines.EntityTypes.Add(type);
                }
            }
        }
        catch (XmlException)
        {
            return new MapOutlines([], [], []);
        }

        return outlines.Ids.Count > 0 ? outlines : null;
    }

    /// <summary>Puts outlines of the caller in the place of those of the file, in the form that [MS-ODRAWXML] describes (<c>cx:clear</c>).</summary>
    /// <param name="settings">The settings of the map.</param>
    /// <param name="provider">The name of the source.</param>
    /// <param name="entityType">The kind of the regions (<c>ST_EntityType</c>).</param>
    /// <param name="regions">The outlines.</param>
    public static void SetOutlines(RegionMapSettings settings, string provider, string entityType, IReadOnlyList<RegionGeometry> regions)
    {
        var text = new StringBuilder();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        using (var xml = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            xml.WriteStartElement("cx", "geoCache", ChartExNamespaces.Cx);
            xml.WriteAttributeString("provider", provider);
            Start("clear");
            Start("geoDataEntityQueryResults");
            for (int index = 0; index < regions.Count; index++)
            {
                RegionGeometry region = regions[index] ?? throw new ArgumentException("A region is null.", nameof(regions));
                string id = region.Id ?? (index + 1).ToString(CultureInfo.InvariantCulture);
                if (id.Length == 0 || !ids.Add(id))
                {
                    throw new ArgumentException("The identifier \"" + id + "\" is empty or that of two regions.", nameof(regions));
                }

                Start("geoDataEntityQueryResult");
                Start("geoDataEntityQuery");
                xml.WriteAttributeString("entityType", entityType);
                xml.WriteAttributeString("entityId", id);
                xml.WriteEndElement();
                Write(region, id);
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();

            void Start(string name)
            {
                xml.WriteStartElement("cx", name, ChartExNamespaces.Cx);
            }

            void Write(RegionGeometry region, string id)
            {
                (double east, double west, double north, double south, int count) = (-180, 180, -90, 90, 0);
                var rings = new StringBuilder();
                foreach (IReadOnlyList<GeoPoint> ring in region.Rings)
                {
                    _ = rings.Length > 0 ? rings.Append(',') : rings;
                    PointCompression.Append(rings, ring);
                    count += ring.Count;
                    foreach (GeoPoint point in ring)
                    {
                        (east, west) = (Math.Max(east, point.Longitude), Math.Min(west, point.Longitude));
                        (north, south) = (Math.Max(north, point.Latitude), Math.Min(south, point.Latitude));
                    }
                }

                Start("geoData");
                xml.WriteAttributeString("entityName", region.Name);
                xml.WriteAttributeString("entityId", id);
                xml.WriteAttributeString("east", XmlConvert.ToString(east));
                xml.WriteAttributeString("west", XmlConvert.ToString(west));
                xml.WriteAttributeString("north", XmlConvert.ToString(north));
                xml.WriteAttributeString("south", XmlConvert.ToString(south));
                Start("geoPolygons");
                Start("geoPolygon");
                xml.WriteAttributeString("polygonId", "1");
                xml.WriteAttributeString("numPoints", XmlConvert.ToString(count));
                xml.WriteAttributeString("pcaRings", rings.ToString());
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
            }
        }

        var payload = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), ChartExNamespaces.Cx, "geoCache", text.ToString(), "cx");
        if (Find(settings) is { } old)
        {
            _ = settings.KeptChildren[Geography].Preserved.Replace(old, payload);
            return;
        }

        if (!settings.KeptChildren.TryGetValue(Geography, out KeptChartContent? geography))
        {
            geography = new KeptChartContent();
            settings.KeepChild(Geography, geography);
        }

        geography.Preserved.Add(payload);
    }

    private static PreservedPayload? Find(RegionMapSettings settings)
    {
        if (settings.KeptChildren.TryGetValue(Geography, out KeptChartContent? geography) && geography.HasPreserved)
        {
            foreach (PreservedPayload payload in geography.Preserved)
            {
                if (payload.LocalName == "geoCache" && payload.NamespaceUri == ChartExNamespaces.Cx && payload.Kind != PreservedKind.Attribute)
                {
                    return payload;
                }
            }
        }

        return null;
    }

    private static Entry? Read(PreservedPayload payload)
    {
        if (payload.Text is not { } text)
        {
            return null;
        }

        try
        {
            using XmlReader reader = CreateReader(payload, text);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            string provider = reader.GetAttribute("provider") ?? string.Empty;
            string content = reader.ReadInnerXml();
            bool isBinary = false;
            using XmlReader inner = CreateReader(payload, content);
            if (inner.MoveToContent() == XmlNodeType.Element && inner.LocalName == "binary" && inner.NamespaceURI == ChartExNamespaces.Cx)
            {
                isBinary = true;
                content = inner.ReadElementContentAsString();
            }

            byte[] bytes = Encoding.UTF8.GetBytes(content);
            return new Entry(new GeoCacheBlob(provider, BlobId.Compute(bytes), isBinary), bytes);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static XmlReader CreateReader(PreservedPayload payload, string text)
    {
        var names = new XmlNamespaceManager(new NameTable());
        foreach (PreservedNamespace name in payload.Namespaces)
        {
            names.AddNamespace(name.Prefix, name.NamespaceUri);
        }

        var settings = new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        return XmlReader.Create(new StringReader(text), settings, new XmlParserContext(null, names, null, XmlSpace.None));
    }

    private sealed record Entry(GeoCacheBlob Blob, byte[] Content);
}

/// <summary>What the outlines of a map are of.</summary>
/// <param name="ids">The identifiers of the regions.</param>
/// <param name="names">Their names, compared without regard to case.</param>
/// <param name="entityTypes">Their kinds (<c>ST_EntityType</c>).</param>
internal sealed class MapOutlines(HashSet<string> ids, HashSet<string> names, HashSet<string> entityTypes)
{
    public HashSet<string> Ids { get; } = ids;

    public HashSet<string> Names { get; } = names;

    public HashSet<string> EntityTypes { get; } = entityTypes;
}
