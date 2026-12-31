// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx;

// The slides that were not read since the load (LoadOptions.DeferSlideParsing, FR-PPTX-035, T21.21.02). Their parts, those of their notes and all that these lead to are copied; only the
// relationships can follow a change elsewhere. ChooseRawSlides reads the slides for which that is not enough, and it is the only step that decides: every later step asks _raw.
internal sealed partial class PptxPresentationSaver
{
    // The kinds of parts that belong to a page and that a save writes anew for an edit of that page. When two slides share such a part, the one that is not read must not get the edit.
    private static readonly HashSet<PartKind> s_sharedKinds =
    [
        PartKind.Chart, PartKind.ChartEx, PartKind.ChartStyle, PartKind.ChartColorStyle, PartKind.ChartUserShapes, PartKind.DiagramData, PartKind.DiagramLayout, PartKind.DiagramQuickStyle,
        PartKind.DiagramColors, PartKind.DiagramDrawing, PartKind.EmbeddedPackage, PartKind.OleObject, PartKind.ActiveXControl, PartKind.VmlDrawing, PartKind.Tags, PartKind.ThemeOverride,
    ];

    private readonly Dictionary<Slide, DeferredSlide> _raw = new(ReferenceEqualityComparer.Instance);

    private IEnumerable<PartName> RawNotes => _raw.Values.Select(static slide => slide.NotesPart).OfType<PartGraphNode>().Select(static part => part.Name);

    // Reads the slides that cannot be saved as they are, and lists the others.
    private void ChooseRawSlides()
    {
        if (_loaded.Content?.DeferredSlides is not { } deferred)
        {
            return;
        }

        if (NeedsEverySlide())
        {
            deferred.LoadAll();
        }
        else if (deferred.Count > 0)
        {
            if (_options.Layout.Thumbnail is not null)
            {
                // The service may draw on another thread, which could not read the slide while this one holds it.
                _ = FirstShown(SavedSlides)?.Shapes;
            }

            HashSet<PartName> removed = FindRemovedPages();
            _ = deferred.LoadWhere(slide => NeedsModel(slide, removed));

            // What was read can share parts with a slide that was not, and bring comments that need a plan.
            while (deferred.LoadWhere(SharesPart(deferred.Waiting)) || (NeedsCommentPlan(deferred.Waiting) && deferred.LoadWhere(static slide => slide.CommentParts.Count > 0)))
            {
            }
        }

        foreach (DeferredSlide slide in deferred.Waiting)
        {
            if (slide.Slide.IsAttached)
            {
                _raw.Add(slide.Slide, slide);
            }
        }

        // A damaged slide has no content in the model, so its part is saved as it was read, until somebody edits the slide or removes the part.
        foreach (DeferredSlide slide in deferred.Damaged)
        {
            if (slide.Slide.IsAttached && !_loaded.IsDirty(slide.Part.Name) && !_presentation.IsPreservedPartRemoved(slide.Part.Name) && _subset is null)
            {
                _raw.Add(slide.Slide, slide);
            }
        }
    }

    // The options that write every page anew, or that look at the content of every page.
    private bool NeedsEverySlide()
    {
        bool dropsMacros = !_variant.IsMacroEnabled && _loaded.FindRelated(_loaded.MainName!.Value, PartKind.MacroProject) is not null;
        return Force
            || dropsMacros
            || _subset is not null
            || _options.Pptx.ImageDeduplication == ImageDeduplication.Full
            || _options.Pptx.PictureCompression is not null
            || _presentation.TextOptions.FieldCache == FieldCacheUpdate.All;
    }

    private bool NeedsModel(DeferredSlide slide, HashSet<PartName> removed)
    {
        if (!slide.Slide.IsAttached)
        {
            return false;
        }

        PartName[] parts = [slide.Part.Name, .. slide.NotesPart is { } notes ? [notes.Name] : Array.Empty<PartName>(), .. slide.CommentParts.Select(static part => part.Name)];
        if (parts.Any(_loaded.IsDirty))
        {
            return true;
        }

        if (slide.CommentParts.Count > 0 && _settings.CommentStorage != CommentStorage.AsLoaded)
        {
            return true;
        }

        bool omitsDrawings = _options.Pptx.SmartArtDrawing == SmartArtSavePolicy.Omit;
        bool replacesFallbacks = _options.Charts.ExtendedFallback is ExtendedChartFallback.Snapshot or ExtendedChartFallback.Placeholder;
        foreach (Relationship relationship in PagesOf(slide).SelectMany(page => _loaded.RelationshipsOf(page.Name)))
        {
            PartKind kind = CommentPartsWiring.KindOf(relationship);
            if (LeadsTo(relationship, removed)
                || (_settings.DiscardsImageEditingData && relationship.Type == ImageDataRelationshipType)
                || (omitsDrawings && kind == PartKind.DiagramData)
                || (replacesFallbacks && kind == PartKind.ChartEx))
            {
                return true;
            }
        }

        // The number fields of the part show the number that the slide had.
        return _presentation.TextOptions.FieldCache != FieldCacheUpdate.None && slide.Slide.Number != slide.Number && PagesOf(slide).Any(HasField);
    }

    private static PartGraphNode[] PagesOf(DeferredSlide slide)
    {
        return slide.NotesPart is { } notes ? [slide.Part, notes] : [slide.Part];
    }

    private static bool LeadsTo(Relationship relationship, HashSet<PartName> parts)
    {
        return relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target);
    }

    // The parts of the pages that were read and are not in the presentation any more. A slide is read before it is removed.
    private HashSet<PartName> FindRemovedPages()
    {
        var removed = new HashSet<PartName>();
        foreach (KeyValuePair<SlideBase, SourcePage> page in _loaded.Source!.Pages)
        {
            if (!ReferenceEquals(page.Key.Presentation, _presentation))
            {
                _ = removed.Add(page.Value.Part.Name);
            }
        }

        return removed;
    }

    // Whether the XML of a page can hold a text field (a:fld). An encoding of two bytes for each character is not looked into.
    private static bool HasField(PartGraphNode page)
    {
        using var content = new PooledByteStream();
        using (Stream source = page.Part.OpenRead())
        {
            source.CopyTo(content);
        }

        ReadOnlySpan<byte> bytes = content.Written;
        bool hasWideCharacters = bytes.Length < 2 || bytes[0] is 0 or 0xFE or 0xFF || bytes[1] == 0;
        return hasWideCharacters || bytes.IndexOf("fld"u8) >= 0;
    }

    private bool NeedsCommentPlan(IReadOnlyList<DeferredSlide> waiting)
    {
        return waiting.Any(static slide => slide.CommentParts.Count > 0)
            && (HasNewAuthor || HasDirtyAuthors || SavedSlides.Any(slide => !slide.IsDeferred && HasChangedComments(slide)));
    }

    // A test for the slides that share a part of their content with a slide that was read.
    private Predicate<DeferredSlide> SharesPart(IReadOnlyList<DeferredSlide> waiting)
    {
        if (!waiting.Any(static slide => PagesOf(slide).Any(static page => page.Outgoing.Any(IsContent))))
        {
            return static _ => false;
        }

        HashSet<PartGraphNode> read = ContentOf(_loaded.Source!.Pages.Where(static page => page.Key is Slide or NotesPage).Select(static page => page.Value.Part));
        return slide => read.Count > 0 && ContentOf(PagesOf(slide)).Overlaps(read);
    }

    private static HashSet<PartGraphNode> ContentOf(IEnumerable<PartGraphNode> pages)
    {
        var found = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        var open = new Stack<PartGraphNode>(pages);
        while (open.TryPop(out PartGraphNode? part))
        {
            foreach (PartGraphEdge edge in part.Outgoing.Where(IsContent))
            {
                if (found.Add(edge.Target))
                {
                    open.Push(edge.Target);
                }
            }
        }

        return found;
    }

    private static bool IsContent(PartGraphEdge edge)
    {
        return PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? row) && s_sharedKinds.Contains(row.Kind);
    }

    private void NameRawSlides()
    {
        foreach (DeferredSlide slide in _raw.Values)
        {
            _pageNames.Add(slide.Slide, slide.Part.Name);
            EnsurePageDraft(slide.Part.Name, PartKind.Slide);
            if (slide.NotesPart is { } notes)
            {
                EnsurePageDraft(notes.Name, PartKind.NotesPage);
            }
        }

        // A slide that could not be read when it was removed.
        foreach (DeferredSlide slide in _loaded.Content?.DeferredSlides?.Waiting ?? [])
        {
            if (!slide.Slide.IsAttached)
            {
                _ = _removedPages.Add(slide.Part.Name);
                _ = _drafts.Remove(slide.Part.Name);
            }
        }
    }

    // The relationships of a raw page follow the model: the layout and the notes master can have another part, and a relationship that is preserved comes back.
    private void PlanRawSlides()
    {
        foreach (DeferredSlide slide in _raw.Values)
        {
            _checkpoint.Check();
            PartName name = slide.Part.Name;
            ImmutableArray<Relationship> existing = _loaded.RelationshipsOf(name);
            Relate(name, existing, SlidePartMapper.PlanRelationships(existing, name, _pageNames[RequireLayout(slide.Slide)], slide.NotesPart?.Name));
            if (slide.NotesPart is { } notes)
            {
                existing = _loaded.RelationshipsOf(notes.Name);
                Relate(notes.Name, existing, NotesSlidePartMapper.PlanRelationships(existing, notes.Name, name, _pageNames[RequireNotesMaster()]));
            }
        }

        void Relate(PartName page, ImmutableArray<Relationship> existing, ImmutableArray<Relationship> planned)
        {
            planned = RestorePreserved(page, planned, null);
            if (!SameRelationships(planned, existing))
            {
                _drafts[page].Relationships = planned;
            }
        }
    }

    // Every page in the order of the presentation, with the ID of a slide.
    private IEnumerable<(PartName Part, uint SlideId)> EnumeratePageParts()
    {
        foreach (SlideBase page in EnumeratePages().TakeWhile(static page => page is not Slide))
        {
            yield return (_pageNames[page], 0);
        }

        foreach (Slide slide in SavedSlides)
        {
            yield return (_pageNames[slide], slide.Id);
            if (_raw.TryGetValue(slide, out DeferredSlide? raw))
            {
                if (raw.NotesPart is { } notesPart)
                {
                    yield return (notesPart.Name, 0);
                }
            }
            else if (slide.Notes is { } notes)
            {
                yield return (_pageNames[notes], 0);
            }
        }
    }
}
