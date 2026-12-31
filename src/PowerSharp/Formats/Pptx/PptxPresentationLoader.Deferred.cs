// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx;

// Slides that are read at their first access (LoadOptions.DeferSlideParsing, FR-PPTX-035, T21.21.02). The load decides which slides wait (TryDefer); DeferredSlideLoader decides
// when one is read, and Read below reads it with the same steps as the load: the same mappers, the same repairs and the same limits, in an operation of its own.
internal sealed partial class PptxPresentationLoader
{
    // The slides that wait, and the parts of them that the last pass of the load leaves alone, because the read of the slide checks them.
    private DeferredSlideLoader? _deferred;
    private HashSet<PartGraphNode>? _deferredParts;

    // What the search for preserved parts needs again when the read of a slide finds a damaged part.
    private PresentationPartReadResult? _mainRead;
    private StructureFindings? _findings;

    // The page part whose root the load has looked at, and the show attribute of the root that was looked at last.
    private PartGraphNode? _checkedPage;
    private string? _show;

    // Reads deferred slides of the load of another loader: the results of that load are shared, the operation and the reports are not.
    private PptxPresentationLoader(PptxPresentationLoader load, OperationScope scope, LoadReportBuilder report)
    {
        _options = load._options;
        _requested = load._requested;
        _scope = scope;
        _source = load._source;
        _presentation = load._presentation;
        _observer = load._observer;
        _report = report;
        _content = load._content;
        _context = CreateContext(load._context.Names);
        _lateDiagramReads = load._lateDiagramReads;
        _diagramClaims = load._diagramClaims;
        _unreadable = new UnreadablePartRepairs(_context, report, _requested);
        _load = load._load;
        _pageOptions = load._pageOptions with { Report = report };
        _layoutsByPart = load._layoutsByPart;
        _slidesByPart = load._slidesByPart;
        _checkedParts = load._checkedParts;
        _images = load._images;
        _mainRead = load._mainRead;
        _findings = load._findings;
        _hyperlinks = CreateHyperlinks();
        _checkpoint = scope.CreateCheckpoint();
    }

    // Lets a slide wait when all that the load needs of it is known without its content. A slide that needs a repair of its place in the package is read now: its part has another
    // root, its layout is missing or was not read, or it shares its notes or comments with another slide, which the first one in the list gets.
    private bool TryDefer(Slide slide, PartGraphNode part)
    {
        if (CommonSlideDataMapper.FindRelated(part, PartKind.SlideLayout) is not { } layoutPart
            || !_layoutsByPart.TryGetValue(layoutPart, out SlideLayout? layout)
            || !IsDispatchedAs(part, PartKind.Slide))
        {
            return false;
        }

        PartGraphNode? notes = CommonSlideDataMapper.FindRelated(part, PartKind.NotesPage);
        if (notes is not null && (_presentation.NotesMaster is null || !IsDispatchedAs(notes, PartKind.NotesPage) || !IsOwned(notes, PartKind.NotesPage)))
        {
            return false;
        }

        PartGraphNode[] comments = [.. part.Outgoing.Where(static edge => IsComments(edge)).Select(static edge => edge.Target)];
        if (!comments.All(static target => IsOwned(target, PartKind.LegacyComments) && IsOwned(target, PartKind.ModernComments)))
        {
            return false;
        }

        _show = null;
        _checkpoint.Check();
        if (!HasExpectedRoot(part, PartKind.Slide, out _))
        {
            return false;
        }

        slide.Layout = layout;
        _content.Tracker!.Register(slide, part.Name);
        _deferredParts ??= new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        _deferredParts.UnionWith(comments);
        PartGraphNode[] pages = notes is null ? [part] : [part, notes];
        foreach (PartGraphEdge edge in pages.SelectMany(static page => page.Outgoing))
        {
            if (PresentationPartReader.IsKind(edge, PartKind.Slide) && _slidesByPart.TryGetValue(edge.Target.Name, out Slide? target))
            {
                // A link that is not read yet: when its target is removed, the slides have to be looked at (HyperlinkTargetTracker, ZoomTargetTracker).
                target.MayBeTarget = true;
            }
            else if (PresentationPartReader.IsKind(edge, PartKind.ThemeOverride))
            {
                _ = _deferredParts.Add(edge.Target);
            }
        }

        _deferred ??= new DeferredSlideLoader(_presentation, Read);
        _deferred.Add(slide, part, notes, comments, isHidden: OoxmlValues.ParseBoolean(_show) is { HasValue: true, Value: false });
        Count(part);
        return true;
    }

    private bool IsDispatchedAs(PartGraphNode part, PartKind kind)
    {
        return _content.Parts!.TryGetPart(part.Name, out DispatchedPart? dispatched) && dispatched.Kind == kind;
    }

    private static bool IsComments(PartGraphEdge edge)
    {
        return PresentationPartReader.IsKind(edge, PartKind.LegacyComments) || PresentationPartReader.IsKind(edge, PartKind.ModernComments);
    }

    private static bool IsOwned(PartGraphNode part, PartKind kind)
    {
        return part.Incoming.Count(edge => PresentationPartReader.IsKind(edge, kind)) <= 1;
    }

    // Reads a slide that waited. Returns false when its part is damaged and the policy of the load repairs that: the slide has no content then.
    private bool Read(DeferredSlide slide)
    {
        var guard = RepairingDiagnosticsSink.Create(_options);
        return guard.Run(() =>
        {
            using var scope = new OperationScope(_options.Limits, guard.Reporter, null, _options.TimeProvider, _options.Blobs.TemporaryDirectory);
            _content.WideCoordinates.AttachTo(scope);
            bool isRead = scope.Run(read =>
            {
                try
                {
                    var report = new LoadReportBuilder(new RepairLog(read.Diagnostics), _content.Lazy, _options.TimeProvider);
                    bool succeeded;
                    using (report.Time(LoadStages.Parse))
                    {
                        succeeded = new PptxPresentationLoader(this, read, report).ReadContent(slide);
                    }

                    read.Diagnostics.ThrowIfAborted();
                    _presentation.SetLoadReport(_presentation.LoadReport.WithSlide(report.Build()));
                    return succeeded;
                }
                catch (Exception exception)
                {
                    Translate(exception, _requested, read);
                    throw;
                }
            });
            _presentation.AddLoadDiagnostics(guard.Reporter.Complete());
            return isRead;
        });
    }

    // The steps of ReadPages and Bind for one slide.
    private bool ReadContent(DeferredSlide deferred)
    {
        Slide slide = deferred.Slide;
        PartGraphNode part = deferred.Part;
        int kept = _content.KeptRaw.Count;
        bool isUnusable = false;
        _checkedPage = part;
        if (!TryReadPage(
            part,
            PartKind.Slide,
            (reader, options) => SlidePartMapper.Read(_context, reader, slide, part, options: options),
            out SlidePartReadResult? read,
            out UnreadablePart? failure))
        {
            // The slide list does not change while the presentation is read, so the slide stays, and its part is kept as it was read.
            _unreadable.ReportSlide(failure);
            _ = _content.KeptRaw.Add(part.Name);
            CollectPreserved(_content.Parts!, _mainRead!, _findings!);
            return false;
        }

        AddPage(slide, part, read.Layout);
        ReadThemeOverride(slide, part);
        CheckThemeOverride(part);
        ReadComments(slide, part);
        if (deferred.NotesPart is { } notes && ReadNotes(slide, notes))
        {
            CheckThemeOverride(notes);
        }

        PartGraphNode[] dropped = [.. _unreadable.DroppedParts.Where(node => !_content.KeptRaw.Contains(node.Name))];
        if (dropped.Length > 0)
        {
            _content.Dropped = [.. _content.Dropped, .. dropped];
        }

        if (isUnusable || _content.KeptRaw.Count > kept)
        {
            // A damaged part beside the slide is kept as it was read, which makes it a preserved part.
            CollectPreserved(_content.Parts!, _mainRead!, _findings!);
        }

        return true;

        void CheckThemeOverride(PartGraphNode page)
        {
            if (CommonSlideDataMapper.FindRelated(page, PartKind.ThemeOverride) is not { } themeOverride)
            {
                return;
            }

            if (_content.Themes.IsUnusable(themeOverride.Name))
            {
                isUnusable = true;
            }
            else
            {
                _ = CheckPart(themeOverride, PartKind.ThemeOverride);
            }
        }
    }
}
