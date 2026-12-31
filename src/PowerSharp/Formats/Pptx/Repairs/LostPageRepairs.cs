// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Repairs;

/// <summary>A slide that no entry of <c>p:sldIdLst</c> could be matched with and that follows the listed ones.</summary>
/// <param name="RelationshipId">The identifier of the relationship that the main part was given.</param>
/// <param name="FileId">The slide ID, which the list does not have.</param>
internal readonly record struct AppendedSlide(string RelationshipId, uint FileId);

/// <summary>
/// PS2126 (spec 21 section 6.10): gives the pages of a deck back that lost their relationship because the relationships part of the main part is damaged
/// (<see cref="RelationshipList.IsIncomplete"/>).
/// </summary>
/// <remarks>
/// <para>
/// The ID lists of the main part still say how many pages there are and which identifiers they had, and the parts of the pages are still in the package. When a list has as many
/// entries without a relationship as the package has parts of the kind that the main part does not name, the entries get the parts in the order of the numbers in the part names. When
/// the counts differ, or an entry has an identifier that no relationship can have, no entry can be told its slide: the slides follow the known ones then, under identifiers that the list does not have, and masters are left to PS2124.
/// </para>
/// <para>Relationships of other parts do not count: a link from slide to slide and the notes of a slide name the slide without giving it a place in the deck.</para>
/// </remarks>
internal static class LostPageRepairs
{
    private const uint FirstSlideId = 256;
    private const uint SlideIdLimit = 0x8000_0000;

    /// <summary>Adds the lost relationships to the main part; does nothing when its relationships are whole. The part graph is built after it.</summary>
    /// <param name="package">The package.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <param name="repairs">The log of the repairs, or <see langword="null"/> to report to the diagnostics only.</param>
    /// <returns>The slides that no list entry was matched with, in their order.</returns>
    public static ImmutableArray<AppendedSlide> Run(OpcPackage package, OperationScope scope, RepairLog? repairs)
    {
        if (FindMain(package) is not { Relationships.IsIncomplete: true } main || ReadLists(main, scope) is not { } lists)
        {
            return [];
        }

        var named = new HashSet<PartName>(main.Relationships.Where(static relationship => relationship.ResolvedTarget is not null).Select(static relationship => relationship.ResolvedTarget!.Value));
        ImmutableArray<AppendedSlide> appended = [];
        foreach ((PartKind kind, List<string> ids) in lists.Pages)
        {
            string[] open = [.. ids.Where(id => main.Relationships.GetById(id) is null).Distinct(StringComparer.Ordinal)];
            if (open.Length == 0)
            {
                continue;
            }

            PartName[] parts = [.. package.Parts.Where(part => IsKind(part, kind) && !named.Contains(part.Name)).Select(static part => part.Name).OrderBy(NumberOf).ThenBy(static name => name.Value, StringComparer.Ordinal)];
            string type = PptxPartTable.Get(kind).RelationshipTypes[0];
            if (parts.Length == open.Length && open.All(CanName))
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    _ = main.Relationships.AddInternal(type, parts[i], open[i]);
                    Report(parts[i], scope, repairs);
                }
            }
            else if (kind == PartKind.Slide)
            {
                appended = Append(main, type, parts, lists, scope, repairs);
            }
        }

        return appended;
    }

    // Whether a relationship can have the identifier: an XML name without a colon (FR-PKG-151).
    private static bool CanName(string id)
    {
        return id.Length > 0 && XmlConvert.IsStartNCNameChar(id[0]) && id.All(XmlConvert.IsNCNameChar);
    }

    private static ImmutableArray<AppendedSlide> Append(OpcPart main, string type, PartName[] parts, MainPartLists lists, OperationScope scope, RepairLog? repairs)
    {
        ImmutableArray<AppendedSlide>.Builder appended = ImmutableArray.CreateBuilder<AppendedSlide>(parts.Length);
        int number = 0;
        uint fileId = lists.SlideIds.Count == 0 ? FirstSlideId : Math.Max(FirstSlideId, lists.SlideIds.Max() + 1);
        foreach (PartName part in parts)
        {
            string id;
            do
            {
                number++;
                id = "rId" + number.ToString(CultureInfo.InvariantCulture);
            }
            while (lists.UsedIds.Contains(id) || main.Relationships.GetById(id) is not null);

            if (fileId >= SlideIdLimit)
            {
                fileId = FirstSlideId;
            }

            while (!lists.SlideIds.Add(fileId))
            {
                fileId++;
            }

            _ = main.Relationships.AddInternal(type, part, id);
            appended.Add(new AppendedSlide(id, fileId));
            Report(part, scope, repairs);
        }

        return appended.ToImmutable();
    }

    private static OpcPart? FindMain(OpcPackage package)
    {
        foreach (Relationship relationship in package.Relationships)
        {
            if (relationship.ResolvedTarget is { } target && PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) && row.Kind == PartKind.Presentation)
            {
                return package.GetPart(target);
            }
        }

        return null;
    }

    // The identifiers of the ID lists, and every relationship identifier that the main part uses anywhere; null when the part cannot be read, which the load of the part reports.
    private static MainPartLists? ReadLists(OpcPart main, OperationScope scope)
    {
        var lists = new MainPartLists();
        try
        {
            using Stream content = main.OpenRead();
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, main.Name.Value);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    ReadElement(reader, lists);
                }
            }

            return lists;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static void ReadElement(XmlReader reader, MainPartLists lists)
    {
        List<string>? ids = IsPresentationMl(reader.NamespaceURI)
            ? reader.LocalName switch
            {
                "sldMasterId" => lists.Pages[0].Ids,
                "notesMasterId" => lists.Pages[1].Ids,
                "handoutMasterId" => lists.Pages[2].Ids,
                "sldId" => lists.Pages[3].Ids,
                _ => null,
            }
            : null;
        if (ids == lists.Pages[3].Ids && uint.TryParse(reader.GetAttribute("id"), NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint fileId) && fileId < SlideIdLimit)
        {
            _ = lists.SlideIds.Add(fileId);
        }

        while (reader.MoveToNextAttribute())
        {
            if (IsRelationships(reader.NamespaceURI) && reader.Value.Length > 0)
            {
                _ = lists.UsedIds.Add(reader.Value);
                if (ids is not null && reader.LocalName == "id")
                {
                    ids.Add(reader.Value);
                }
            }
        }

        _ = reader.MoveToElement();
    }

    private static bool IsPresentationMl(string namespaceUri)
    {
        return namespaceUri is PptxNames.PresentationMl or OoxmlNamespaces.PresentationMlStrict;
    }

    private static bool IsRelationships(string namespaceUri)
    {
        return namespaceUri is PptxNames.Relationships or OoxmlNamespaces.RelationshipsStrict;
    }

    private static bool IsKind(OpcPart part, PartKind kind)
    {
        return PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) && row.Kind == kind;
    }

    // The number at the end of the name before the extension (slide12.xml); a name without one comes last.
    private static ulong NumberOf(PartName name)
    {
        ReadOnlySpan<char> stem = name.Value.AsSpan();
        int dot = stem.LastIndexOf('.');
        stem = dot > stem.LastIndexOf('/') ? stem[..dot] : stem;
        int start = stem.Length;
        while (start > 0 && char.IsAsciiDigit(stem[start - 1]))
        {
            start--;
        }

        return ulong.TryParse(stem[start..], NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) ? number : ulong.MaxValue;
    }

    private static void Report(PartName part, OperationScope scope, RepairLog? repairs)
    {
        if (repairs is not null)
        {
            _ = repairs.Report(DiagnosticDescriptors.PagePlacedByPartName, part.Value);
            return;
        }

        scope.Diagnostics.Report(DiagnosticDescriptors.PagePlacedByPartName, new DiagnosticLocation(PartName: part.Value), deduplicationKey: part.Value);
    }

    private sealed class MainPartLists
    {
        public (PartKind Kind, List<string> Ids)[] Pages { get; } = [(PartKind.SlideMaster, []), (PartKind.NotesMaster, []), (PartKind.HandoutMaster, []), (PartKind.Slide, [])];

        public HashSet<string> UsedIds { get; } = new(StringComparer.Ordinal);

        public HashSet<uint> SlideIds { get; } = [];
    }
}
