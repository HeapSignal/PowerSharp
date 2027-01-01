// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf;

/// <summary>Reads the section markers that <see cref="SectionMarkerWriter"/> writes and makes the sections of them (T23.19.01, FR-ODP-410).</summary>
/// <remarks>
/// The pages may have been moved, copied or removed by another program since. Each section holds the slides from its marker to the next one, so every slide is in
/// one section whatever happened; slides before the first marker are in a default section.
/// <para>
/// LibreOffice has an extension of its own for the sections since version 26.8: <c>loext:section-list</c> behind the pages, with the names of the slides of each section.
/// It counts when the pages have no markers. A page without a name is there as "Slide 3" in the language of the program that wrote the file, so what does not name a page goes by its place.
/// </para>
/// </remarks>
internal sealed class SectionMarkerReader
{
    // A name is shown in a list; a longer one is no name that a save wrote.
    private const int MaxNameLength = 4096;

    private readonly Presentation _presentation;
    private readonly OperationScope _scope;
    private readonly List<Marker> _markers = [];
    private readonly List<ListedSection> _listed = [];

    /// <summary>Initializes a reader.</summary>
    /// <param name="presentation">The presentation that is loaded.</param>
    /// <param name="scope">The operation.</param>
    public SectionMarkerReader(Presentation presentation, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(scope);
        _presentation = presentation;
        _scope = scope;
    }

    /// <summary>Reads a child of a page when it is a marker.</summary>
    /// <param name="reader">The reader on the element; it is after the element when the result is <see langword="true"/>.</param>
    /// <param name="slide">The slide of the page.</param>
    /// <returns><see langword="true"/> when the element was a marker.</returns>
    public bool TryRead(XmlReader reader, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slide);
        if (!OdfNamespaces.IsElement(reader, OdfNamespace.PowerSharp, SectionMarkerWriter.ElementName))
        {
            return false;
        }

        string name = OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "name") ?? string.Empty;
        _ = Guid.TryParseExact(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "id"), "B", out Guid id);
        bool isAfter = OdfBoolean.TryParse(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "after"), out bool after) && after;
        _markers.Add(new Marker(slide, name.Length > MaxNameLength ? name[..MaxNameLength] : name, id, isAfter));
        reader.Skip();
        return true;
    }

    /// <summary>Reads the list of sections of LibreOffice.</summary>
    /// <param name="reader">The reader on a child of <c>office:presentation</c>; it is after the element when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the element was the list.</returns>
    public bool TryReadList(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (!OdfNamespaces.IsElement(reader, OdfNamespace.Loext, SectionMarkerWriter.ListElementName))
        {
            return false;
        }

        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!OdfNamespaces.IsElement(child, OdfNamespace.Loext, SectionMarkerWriter.ElementName))
            {
                child.Skip();
                return;
            }

            string name = OdfNamespaces.GetAttribute(child, OdfNamespace.Loext, "name") ?? string.Empty;
            _ = Guid.TryParseExact(OdfNamespaces.GetAttribute(child, OdfNamespace.Loext, "identifier"), "B", out Guid id);
            string? first = null;
            int count = 0;
            OdfXmlWalk.ReadChildren(child, slide =>
            {
                if (OdfNamespaces.IsElement(slide, OdfNamespace.Loext, SectionMarkerWriter.SlideElementName))
                {
                    first ??= OdfNamespaces.GetAttribute(slide, OdfNamespace.Loext, "name") ?? string.Empty;
                    count++;
                }

                slide.Skip();
            });
            _listed.Add(new ListedSection(name.Length > MaxNameLength ? name[..MaxNameLength] : name, id, first, count));
        });
        return true;
    }

    // The sections of the list as markers. The sections hold the slides in their order, so a section begins behind the slides of the one before, unless its first slide has a name that says otherwise.
    private void UseList(Func<string, Slide?> findSlide)
    {
        SlideList slides = _presentation.Slides;
        int next = 0;
        foreach (ListedSection section in _listed)
        {
            int start = section.First is { } first && findSlide(first) is { } named ? slides.IndexOf(named) : next;
            start = Math.Min(Math.Max(start, next), slides.Count);
            next = Math.Min(start + section.Count, slides.Count);
            _markers.Add(start < slides.Count ? new Marker(slides[start], section.Name, section.Id, isAfter: false) : new Marker(slides[^1], section.Name, section.Id, isAfter: true));
        }
    }

    /// <summary>Makes the sections, once every slide is attached.</summary>
    /// <param name="findSlide">Finds a slide by the name of its page.</param>
    /// <returns>The number of sections that the round-trip markers of PowerSharp stand for.</returns>
    public int Complete(Func<string, Slide?> findSlide)
    {
        ArgumentNullException.ThrowIfNull(findSlide);
        bool hasMarkers = _markers.Count > 0;
        if (!hasMarkers && _presentation.Slides.Count > 0)
        {
            UseList(findSlide);
        }

        if (_markers.Count == 0)
        {
            return 0;
        }

        SectionList sections = _presentation.Sections;
        sections.Limits = _scope.Limits;
        int end = _presentation.Slides.Count;
        int[] starts = new int[_markers.Count];
        for (int i = 0; i < starts.Length; i++)
        {
            starts[i] = _presentation.Slides.IndexOf(_markers[i].Slide) + (_markers[i].IsAfter ? 1 : 0);
        }

        if (starts[0] > 0)
        {
            Section first = sections.CreateSection(SectionList.DefaultSectionName);
            first.SetRun(0, starts[0]);
            sections.AttachLastForRead(first);
        }

        for (int i = 0; i < starts.Length; i++)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            Section section = sections.CreateSection(_markers[i].Id, _markers[i].Name, out _);
            section.SetRun(starts[i], (i + 1 < starts.Length ? starts[i + 1] : end) - starts[i]);
            sections.AttachLastForRead(section);
        }

        return hasMarkers ? sections.Count : 0;
    }

    private sealed record ListedSection(string Name, Guid Id, string? First, int Count);

    private sealed class Marker(Slide slide, string name, Guid id, bool isAfter)
    {
        public Slide Slide { get; } = slide;

        public string Name { get; } = name;

        public Guid Id { get; } = id;

        public bool IsAfter { get; } = isAfter;
    }
}
