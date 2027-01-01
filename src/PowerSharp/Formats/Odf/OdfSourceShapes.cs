// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Odf;

/// <summary>What the element of a slide or a notes page said.</summary>
/// <param name="LayoutName">The presentation page layout that it named, or the page layout for the notes, or <see langword="null"/>.</param>
/// <param name="Flags">The visibility flags that its own style states, by their local names.</param>
internal sealed record OdfSourcePage(string? LayoutName, IReadOnlyDictionary<string, bool> Flags)
{
    /// <summary>Gets a value indicating whether it named a layout.</summary>
    internal bool HasLayoutName => !string.IsNullOrEmpty(LayoutName);
}

/// <summary>
/// What the drawing elements of the ODF file said that the model holds in another form, so that the next save says it again while it is still so (FR-ODP-371): the layer, the names that the load made up, and
/// the enhanced geometry, whose formulas the model rewrites as guides. Each is used only as long as the values of the model that came from it are the same.
/// </summary>
internal sealed class OdfSourceShapes
{
    private readonly Dictionary<SlideBase, (OdfSourcePage Source, SlideLayout? Layout)> _pages = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, Entry> _entries = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Slide, OdfSourceAnimations> _animations = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideBase> _touched = new(ReferenceEqualityComparer.Instance);

    // The shapes and the pages whose own values, texts or cells changed after the load.
    private readonly HashSet<ModelNode> _changed = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<EquationItem, OdfStyleElement> _frames = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModelNode> _otherStyles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Comment, (DateTimeOffset? Created, string Text)> _dates = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ModelNode, IReadOnlyList<OdfSourceListItem>> _lists = new(ReferenceEqualityComparer.Instance);
    private bool _isCurrent;

    /// <summary>Gets a value indicating whether the masters, the themes and the settings of the presentation are as they were loaded.</summary>
    internal bool IsCurrent => _isCurrent;

    /// <summary>Notes the timing of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="animations">The timing.</param>
    internal void AddAnimations(Slide slide, OdfSourceAnimations animations)
    {
        ArgumentNullException.ThrowIfNull(slide);
        _animations[slide] = animations;
    }

    /// <summary>Finds the timing of a slide on which nothing has changed.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The timing, or <see langword="null"/>.</returns>
    internal OdfSourceAnimations? FindAnimations(Slide slide)
    {
        return _isCurrent && !_touched.Contains(slide) ? _animations.GetValueOrDefault(slide) : null;
    }

    /// <summary>Notes a paragraph or an item of one whose look has more behind it than the style that it names, such as a span in another span.</summary>
    /// <param name="node">The paragraph or the item.</param>
    internal void AddOtherStyles(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _ = _otherStyles.Add(node);
    }

    /// <summary>Notes the frame of a formula that stands in the flow of a text.</summary>
    /// <param name="item">The formula.</param>
    /// <param name="frame">The <c>draw:frame</c>, without what is in it.</param>
    internal void AddInlineFrame(EquationItem item, OdfStyleElement frame)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(frame);
        _frames[item] = frame;
    }

    /// <summary>Gives the frame of a formula that stood in the flow of a text of the file.</summary>
    /// <param name="item">The formula.</param>
    /// <returns>The <c>draw:frame</c>, or <see langword="null"/>.</returns>
    internal OdfStyleElement? FindInlineFrame(EquationItem item)
    {
        return _frames.GetValueOrDefault(item);
    }

    /// <summary>Notes the date of a comment as the file has it: LibreOffice writes no time zone, and zeros where there is no date.</summary>
    /// <param name="comment">The comment.</param>
    /// <param name="created">What was read from it.</param>
    /// <param name="text">The text.</param>
    internal void AddDate(Comment comment, DateTimeOffset? created, string? text)
    {
        ArgumentNullException.ThrowIfNull(comment);
        if (text is { Length: > 0 })
        {
            _dates[comment] = (created, text);
        }
    }

    /// <summary>Gives the date of a comment as the file has it, while the comment has that date.</summary>
    /// <param name="comment">The comment.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    internal string? FindDate(Comment comment)
    {
        return _dates.TryGetValue(comment, out (DateTimeOffset? Created, string Text) date) && date.Created == comment.Created ? date.Text : null;
    }

    /// <summary>Notes the list items around a paragraph. A list that continues one that it names depends on what stands anywhere before it, so its paragraphs have other styles.</summary>
    /// <param name="node">The paragraph.</param>
    /// <param name="path">The items, the outermost first, or <see langword="null"/> when they are not known.</param>
    internal void AddLists(ModelNode node, IReadOnlyList<OdfSourceListItem>? path)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (path is null || path.Any(static item => item.List.ContinueList is not null))
        {
            AddOtherStyles(node);
        }
        else
        {
            _lists[node] = path;
        }
    }

    /// <summary>Gives the list items around a paragraph.</summary>
    /// <param name="node">The paragraph.</param>
    /// <returns>The items, the outermost first, or <see langword="null"/> for a paragraph outside lists.</returns>
    internal IReadOnlyList<OdfSourceListItem>? FindLists(ModelNode node)
    {
        return _lists.GetValueOrDefault(node);
    }

    /// <summary>Tells whether <see cref="AddOtherStyles"/> was called for a node.</summary>
    /// <param name="node">The paragraph or the item.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    internal bool HasOtherStyles(ModelNode node)
    {
        return _otherStyles.Contains(node);
    }

    /// <summary>Tells whether a shape is still as it was loaded, with everything that it inherits from.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal bool IsUnchanged(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!_isCurrent || !_entries.ContainsKey(shape))
        {
            return false;
        }

        for (ModelNode? node = shape; node is not null && _changed.Count > 0; node = node.Parent)
        {
            if (_changed.Contains(node))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Notes what the element of a page said.</summary>
    /// <param name="page">The slide or the notes page.</param>
    /// <param name="source">What it said.</param>
    internal void AddPage(SlideBase page, OdfSourcePage source)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(source);
        _pages[page] = (source, null);
    }

    /// <summary>Finds what the element of a page said.</summary>
    /// <param name="page">The slide or the notes page.</param>
    /// <returns>What it said, or <see langword="null"/> for a page that is new or has another layout now.</returns>
    internal OdfSourcePage? FindPage(SlideBase page)
    {
        return _pages.TryGetValue(page, out (OdfSourcePage Source, SlideLayout? Layout) known) && ReferenceEquals(known.Layout, (page as Slide)?.Layout) ? known.Source : null;
    }

    /// <summary>Notes what the attributes of an element said.</summary>
    /// <param name="shape">The shape of the element.</param>
    /// <param name="hasName">Whether the element has a name.</param>
    /// <param name="layer">The layer, or <see langword="null"/>.</param>
    /// <param name="hasPageNumber">Whether the element names the page that it shows by its number.</param>
    /// <param name="isTransformed">Whether the element says that its place is not that of the layout.</param>
    /// <param name="isUnnamed">Whether the element says that the shape has no name.</param>
    /// <param name="isEmpty">Whether the element says that it is an empty placeholder.</param>
    internal void Add(Shape shape, bool hasName, string? layer, bool hasPageNumber, bool isTransformed, bool isUnnamed, bool isEmpty)
    {
        ArgumentNullException.ThrowIfNull(shape);
        Entry entry = Get(shape);
        entry.HasName = hasName;
        entry.IsUnnamed = isUnnamed;
        entry.Layer = layer;
        entry.HasPageNumber = hasPageNumber;
        entry.IsTransformed = isTransformed;
        entry.IsEmpty = isEmpty;
    }

    /// <summary>Notes that the shape comes from the round-trip marker that stands next to the declarations of the page, and not from a frame of the page.</summary>
    /// <param name="shape">The date, the footer or the number of a slide.</param>
    internal void AddDeclared(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        Get(shape).IsDeclared = true;
    }

    /// <summary>Tells whether the date, the footer or the number of a slide was a frame of the page, and not a declaration.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    internal bool IsFrameOfPage(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _entries.TryGetValue(shape, out Entry? entry) && !entry.IsDeclared;
    }

    /// <summary>Tells whether the element of an unchanged shape said that it is an empty placeholder. The prompt of one on a master can be empty without that.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> or <see langword="false"/>, or <see langword="null"/> for a shape that is new or has changed.</returns>
    internal bool? IsEmptyPlaceholder(Shape shape)
    {
        return IsUnchanged(shape) ? _entries[shape].IsEmpty : null;
    }

    /// <summary>Notes the enhanced geometry of a custom shape, or the element of a basic shape with what it says about the outline.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="geometry">The element.</param>
    internal void AddGeometry(Shape shape, OdfStyleElement geometry)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(geometry);
        Get(shape).Element = geometry;
    }

    /// <summary>Notes the pictures, the medium or the object of a frame.</summary>
    /// <param name="shape">The shape of the frame.</param>
    /// <param name="content">What the frame had.</param>
    internal void AddContent(Shape shape, OdfSourceContent content)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(content);
        Get(shape).Content = content;
    }

    /// <summary>Finds the pictures, the medium or the object of an unchanged frame.</summary>
    /// <param name="shape">The shape of the frame.</param>
    /// <returns>What the frame had, or <see langword="null"/>.</returns>
    internal OdfSourceContent? FindContent(Shape shape)
    {
        return _entries.GetValueOrDefault(shape)?.Content is { } content && IsUnchanged(shape) ? content : null;
    }

    /// <summary>Notes how the file said the look of a table.</summary>
    /// <param name="table">The table.</param>
    /// <param name="source">What the file said.</param>
    internal void AddTable(Table table, OdfSourceTable source)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(source);
        Get(table).Table = source;
    }

    /// <summary>Finds how the file said the look of an unchanged table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>What the file said, or <see langword="null"/>.</returns>
    internal OdfSourceTable? FindTable(Table table)
    {
        return _entries.GetValueOrDefault(table)?.Table is { } source && IsUnchanged(table) ? source : null;
    }

    /// <summary>Notes the values of the model at the end of the load.</summary>
    /// <param name="presentation">The presentation.</param>
    internal void Complete(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        foreach ((SlideBase page, (OdfSourcePage source, _)) in _pages.ToArray())
        {
            _pages[page] = (source, (page as Slide)?.Layout);
        }

        foreach ((Shape shape, Entry entry) in _entries)
        {
            if (entry.IsUnnamed)
            {
                shape.Name = string.Empty;
            }

            entry.Name = shape.Name;
            entry.State = entry.Element is null ? default : ShapeState.Of(shape);
        }

        _isCurrent = true;
        presentation.VersionStamp.Mutated += OnMutated;
    }

    /// <summary>Tells whether the load made up the name that a shape has.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the element had no name and the shape has got none since.</returns>
    internal bool HasMadeUpName(Shape shape)
    {
        return _entries.TryGetValue(shape, out Entry? entry) && !entry.HasName && entry.Name == shape.Name;
    }

    /// <summary>Tells whether nothing has changed on a page, nor behind it.</summary>
    /// <param name="page">The slide or the notes page.</param>
    /// <returns><see langword="true"/> when the page is as it was loaded.</returns>
    internal bool IsUntouched(SlideBase page)
    {
        return _isCurrent && _pages.ContainsKey(page) && !_touched.Contains(page);
    }

    /// <summary>Tells whether an unchanged shape is on the place of its layout although it states one: many files leave out <c>presentation:user-transformed</c>.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when its element did not say that it was moved.</returns>
    internal bool IsOnPlaceOfLayout(Shape shape)
    {
        return IsUnchanged(shape) && !_entries[shape].IsTransformed;
    }

    /// <summary>Finds the layer that the element of a shape named.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The layer, or <see langword="null"/>.</returns>
    internal string? FindLayer(Shape shape)
    {
        return _entries.GetValueOrDefault(shape)?.Layer;
    }

    /// <summary>Tells whether the element of a slide image named its page by its number.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it did.</returns>
    internal bool HasPageNumber(Shape shape)
    {
        return _entries.TryGetValue(shape, out Entry? entry) && entry.HasPageNumber;
    }

    /// <summary>Notes that the element of a line was a <c>draw:connector</c>. One that holds on to no shape could be a <c>draw:line</c> too.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="source">What the element says about the way of the line.</param>
    internal void AddConnector(Shape shape, OdfSourceConnector source)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(source);
        Get(shape).Connector = source;
    }

    /// <summary>Tells whether the element of a line was a <c>draw:connector</c>.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    internal bool WasConnector(Shape shape)
    {
        return _entries.TryGetValue(shape, out Entry? entry) && entry.Connector is not null;
    }

    /// <summary>Finds what the element of a connector says about the way of the line, as long as neither the connector nor a shape at its ends has changed.</summary>
    /// <param name="shape">The connector.</param>
    /// <param name="start">The shape at its start, or <see langword="null"/>.</param>
    /// <param name="end">The shape at its end, or <see langword="null"/>.</param>
    /// <returns>What it says, or <see langword="null"/>.</returns>
    internal OdfSourceConnector? FindConnector(Shape shape, Shape? start, Shape? end)
    {
        return _entries.GetValueOrDefault(shape)?.Connector is { } source && IsUnchanged(shape) && (start is null || IsUnchanged(start)) && (end is null || IsUnchanged(end)) ? source : null;
    }

    /// <summary>Notes the presentation class of a frame on a master page that is no placeholder of the model, which has one of each of five kinds on a master.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="presentationClass">The class.</param>
    /// <param name="hidesIt">Whether only the class hides the shape, and not its layer.</param>
    internal void AddClass(Shape shape, string presentationClass, bool hidesIt)
    {
        if (_entries.TryGetValue(shape, out Entry? entry))
        {
            entry.PresentationClass = presentationClass;
            entry.IsHiddenByClass = hidesIt;
        }
    }

    /// <summary>Tells whether an unchanged shape is hidden because of its presentation class, which the writer repeats, so that the shape needs no layer for hidden shapes.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the class hides it.</returns>
    internal bool IsHiddenByClass(Shape shape)
    {
        return _entries.GetValueOrDefault(shape)?.IsHiddenByClass == true && IsUnchanged(shape);
    }

    /// <summary>Finds the presentation class of an unchanged frame that is no placeholder of the model.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The class, or <see langword="null"/>.</returns>
    internal string? FindClass(Shape shape)
    {
        return _entries.GetValueOrDefault(shape)?.PresentationClass is { } name && IsUnchanged(shape) ? name : null;
    }

    /// <summary>Finds the enhanced geometry, or the element of a basic shape such as <c>draw:rect</c>, that still says what the shape is.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The element, or <see langword="null"/>.</returns>
    internal OdfStyleElement? FindGeometry(Shape shape)
    {
        return _entries.TryGetValue(shape, out Entry? entry) && entry.Element is { } element && entry.State == ShapeState.Of(shape) ? element : null;
    }

    // An observer must not throw.
    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        if (!_isCurrent)
        {
            return;
        }

        switch (kind)
        {
            case ChangeKind.Remove when node is not null:
                _ = _changed.Add(node);
                break;
            case ChangeKind.Replace when previous is not null:
                _ = _changed.Add(previous);
                break;
            case ChangeKind.Clear when removed is not null:
                _changed.UnionWith(removed);
                break;
        }

        // The innermost shape around the change, and the page.
        ModelNode? own = null;
        var inside = scope as ModelNode;
        for (; inside is not (null or SlideBase); inside = inside.Parent)
        {
            own ??= inside as Shape;
        }

        if (inside is Slide or NotesPage)
        {
            _ = _touched.Add((SlideBase)inside);

            // A shape that comes, goes or moves says nothing about the others.
            if (own is not null || kind == ChangeKind.Property || node is not Shape)
            {
                _ = _changed.Add(own ?? inside);
            }
        }
        else if (inside is not null || kind == ChangeKind.Property || node is not Slide)
        {
            // The masters, the themes and the settings of the presentation are behind the look of every shape.
            _isCurrent = false;
        }
    }

    private Entry Get(Shape shape)
    {
        if (!_entries.TryGetValue(shape, out Entry? entry))
        {
            entry = new Entry();
            _entries.Add(shape, entry);
        }

        return entry;
    }

    // Everything of a shape that its enhanced geometry can say. The coordinates of a geometry can depend on the size.
    private readonly record struct ShapeState(
        ShapeGeometry? Geometry, Length Width, Length Height, bool FlipHorizontal, bool FlipVertical, Scene3D? Scene, Shape3D? Solid, TextWarp? Warp, bool? FromWordArt, Angle? TextRotation)
    {
        internal static ShapeState Of(Shape shape)
        {
            ShapePlacement frame = shape.GetEffectiveFrame().Value;
            TextBodyProperties? body = (shape as VectorShape)?.TextBody?.Properties;
            ShapeFormat? format = (shape as VectorShape)?.Format;
            return new ShapeState(
                (shape as VectorShape)?.Geometry, frame.Width, frame.Height, frame.FlipHorizontal, frame.FlipVertical, format?.Scene3D, format?.Shape3D, body?.Warp, body?.FromWordArt, body?.Rotation);
        }
    }

    private sealed class Entry
    {
        internal bool HasName { get; set; }

        internal bool IsUnnamed { get; set; }

        internal string? Name { get; set; }

        internal string? Layer { get; set; }

        internal bool HasPageNumber { get; set; }

        internal bool IsTransformed { get; set; }

        internal bool IsEmpty { get; set; }

        internal bool IsDeclared { get; set; }

        internal OdfSourceConnector? Connector { get; set; }

        internal string? PresentationClass { get; set; }

        internal bool IsHiddenByClass { get; set; }

        internal OdfStyleElement? Element { get; set; }

        internal OdfSourceContent? Content { get; set; }

        internal OdfSourceTable? Table { get; set; }

        internal ShapeState State { get; set; }
    }
}

/// <summary>What a <c>draw:connector</c> says about the way of its line: the model has one kind of elbow, no glue points of a program and no way of writing a path.</summary>
/// <param name="Skew">The value of <c>draw:line-skew</c>.</param>
/// <param name="StartGlue">The value of <c>draw:start-glue-point</c>.</param>
/// <param name="EndGlue">The value of <c>draw:end-glue-point</c>.</param>
/// <param name="ViewBox">The value of <c>svg:viewBox</c>.</param>
/// <param name="Path">The value of <c>svg:d</c>.</param>
internal sealed record OdfSourceConnector(string? Skew, string? StartGlue, string? EndGlue, string? ViewBox, string? Path);
