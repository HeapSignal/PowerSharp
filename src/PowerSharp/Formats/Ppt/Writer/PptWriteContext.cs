// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>What the writers of a save share: the presentation, the options, the plan of the pages, the fonts, the text styles and the shape identifiers.</summary>
internal sealed class PptWriteContext : IDisposable
{
    private readonly Dictionary<PptPageEntry, TextStyleLevels> _styles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PptPageEntry, (uint Title, uint Body)> _masterShapes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PlaceholderRole, uint> _notesShapes = [];
    private readonly Dictionary<uint, Shape> _shapesOfMasters = [];
    private readonly Dictionary<Table, TableGroupWriter> _tables = new(ReferenceEqualityComparer.Instance);
    private readonly TextMasterStyleWriter _styleWriter;
    private Dictionary<Comment, uint>? _commentIndexes;
    private readonly PptSourceRecords? _records;

    /// <summary>Initializes a new instance of the <see cref="PptWriteContext"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="plan">The pages.</param>
    /// <param name="stage">Writes the content that is not document, page or text.</param>
    /// <param name="services">The services of the other packages, or <see langword="null"/> for none.</param>
    /// <param name="losses">Receives what the writers cannot write, or <see langword="null"/> for the diagnostics of the scope.</param>
    /// <param name="forms">What stands for the shapes without records, or <see langword="null"/> to find it here.</param>
    internal PptWriteContext(Presentation presentation, PptSaveOptions options, OperationScope scope, PptWritePlan plan, PptContentStage stage, LayoutServices? services = null, PptWriteLosses? losses = null, FrameForms? forms = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(stage);
        Presentation = presentation;
        Options = options;
        Scope = scope;
        Plan = plan;
        Stage = stage;
        Services = services ?? LayoutServices.None;
        Losses = losses ?? new PptWriteLosses(scope.Diagnostics);
        Forms = forms ?? new FrameForms(presentation, services, options.LossPolicy, scope.Cancellation, plan.WritesRoundTripRecords);
        Keeper = new RoundTripKeeper(scope);
        var converter = new TextValueConverter(Fonts, stage.GetBulletPicture, options.LossPolicy == ConversionLossPolicy.DropAndReport);
        Text = new PptTextWriter(converter, stage, Forms.GetText)
        {
            SlideDateFormat = DocumentSettingsWriter.GetDateFormat(presentation.Masters.Count > 0 ? presentation.Masters[0] : null),
            NotesDateFormat = DocumentSettingsWriter.GetDateFormat(presentation.NotesMaster),
        };
        _styleWriter = new TextMasterStyleWriter(presentation, converter);
        foreach (PptPageEntry page in plan.Of(PptPageRole.MainMaster, PptPageRole.HandoutMaster))
        {
            Fonts.AddHints(page.Page.GetEffectiveTheme().Fonts);
        }

        // The records that are kept name the fonts by the indexes of the file that was read.
        _records = plan.WritesRoundTripRecords && presentation.PptRecords is { IsCurrent: true } records ? records : null;
        if (_records?.Fonts is { } fonts)
        {
            Fonts.AddSource(fonts);
        }

        // The fonts of the default style come first, as in the files of PowerPoint.
        TextStyleLevels defaults = _styleWriter.CreateDefaults();
        Defaults = _records?.Defaults is { Length: > 0 } environment ? TextMasterStyleWriter.CreateDefaults(environment, defaults) : defaults;
        ShapeIds = new ShapeIdAllocator(plan.Pages, presentation.PptRecords);
    }

    /// <summary>Gets the presentation.</summary>
    internal Presentation Presentation { get; }

    /// <summary>Gets the options of the save.</summary>
    internal PptSaveOptions Options { get; }

    /// <summary>Gets the operation.</summary>
    internal OperationScope Scope { get; }

    /// <summary>Gets the pages.</summary>
    internal PptWritePlan Plan { get; }

    /// <summary>Gets the writer of the other content.</summary>
    internal PptContentStage Stage { get; }

    /// <summary>Gets the services of the other packages.</summary>
    internal LayoutServices Services { get; }

    /// <summary>Gets the receiver of the losses that the writers find.</summary>
    internal PptWriteLosses Losses { get; }

    /// <summary>Gets what stands for the shapes that the format has no records for.</summary>
    internal FrameForms Forms { get; }

    /// <summary>Gets the shapes of groups that the file does not get.</summary>
    internal HashSet<Shape> Omitted { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets what keeps the round-trip payloads that were read.</summary>
    internal RoundTripKeeper Keeper { get; }

    /// <summary>Gets the fonts that the records name.</summary>
    internal FontTableBuilder Fonts { get; } = new();

    /// <summary>Gets the writer of texts.</summary>
    internal PptTextWriter Text { get; }

    /// <summary>Gets the shape identifiers of the drawings.</summary>
    internal ShapeIdAllocator ShapeIds { get; }

    /// <summary>Gets the default text style.</summary>
    internal TextStyleLevels Defaults { get; }

    /// <summary>Gives what the text of a page inherits in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The values of its content master when that has the styles of the file that was read, else those of its main master.</returns>
    internal TextStyleLevels GetStyles(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        PptPageEntry content = page.Role == PptPageRole.Slide && GetMaster(page) is { } named ? named : page;
        PptPageEntry owner = content.Role == PptPageRole.ContentMaster && FindStyles(content) is not null ? content : page.Styles;
        if (!_styles.TryGetValue(owner, out TextStyleLevels? styles))
        {
            styles = owner.Styles.Page is SlideMaster master ? _styleWriter.Create(master) : Defaults;
            styles = FindStyles(owner) is { } records ? TextMasterStyleWriter.Create(records, styles) : styles;
            _styles.Add(owner, styles);
        }

        return styles;
    }

    /// <summary>Finds the text styles that a page had in the file that was read, if they still count.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The <c>TextMasterStyleAtom</c> records one behind the other, or <see langword="null"/>.</returns>
    internal byte[]? FindStyles(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _records?.FindStyles(page.Page);
    }

    /// <summary>Gets a value indicating whether the file gets line breaking rules: always, except when a file without them has not changed.</summary>
    internal bool WritesKinsoku => _records is null or { HasKinsoku: true } || Presentation.Kinsoku is not null || !Presentation.Settings.EffectiveStrictFirstAndLastChars;

    /// <summary>Finds a record that a master or a content master had in the file that was read, if it still counts.</summary>
    /// <param name="page">The page.</param>
    /// <param name="type">The type of the record.</param>
    /// <param name="instance">The instance.</param>
    /// <param name="number">Which of several records with the type and the instance, from 0.</param>
    /// <returns>The record with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindRecord(PptPageEntry page, RecordType type, int instance, int number = 0)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _records is { } records ? records.FindRecord(page.Page, type, instance, number) : default;
    }

    /// <summary>Finds the records of a file that is written the way PowerPoint 97 to 2003 did, in which settings say which headers and footers a page shows.</summary>
    /// <param name="page">A slide or a notes page.</param>
    /// <returns>The records, or <see langword="null"/> when the page says it itself.</returns>
    internal PptSourceRecords? FindSettings(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _records is { } records && Plan.HasOldMasters && records.HasSettings(page) ? records : null;
    }

    /// <summary>Finds the settings of the headers and footers of the document for such a file.</summary>
    /// <param name="instance"><see cref="Slides.HeadersFooters.SlidesInstance"/> or <see cref="Slides.HeadersFooters.NotesInstance"/>.</param>
    /// <returns>The container with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindDocumentSettings(int instance)
    {
        return _records is { } records && Plan.HasOldMasters ? records.FindDocumentSettings(instance) : default;
    }

    /// <summary>Finds the settings of the show of a slide on which nothing has changed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The record with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindShowInfo(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _records is { } records ? records.FindShowInfo(page.Page) : default;
    }

    /// <summary>Finds what a shape said in the file that was read, if it still says the same.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptShapeRecords? FindShape(Shape shape)
    {
        return _records?.FindShape(shape);
    }

    /// <summary>Finds what the background shape of a page said in the file that was read, if the page still has that background.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptShapeRecords? FindBackground(SlideBase page)
    {
        return _records?.FindBackground(page);
    }

    /// <summary>Finds the group that stood for a shape or a table in the file that was read, if it is still the same.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The group, or <see langword="null"/>.</returns>
    internal PptGroupRecords? FindGroup(Shape shape)
    {
        return _records?.FindGroup(shape);
    }

    /// <summary>Finds the records that a text had in the file that was read, if they still say what the text is.</summary>
    /// <param name="owner">The shape or the cell.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptTextRecords? FindText(ModelNode owner)
    {
        return _records?.FindText(owner);
    }

    /// <summary>Gets the identifiers that the shapes of the pages have in the file. The drawing of a page fills them in.</summary>
    internal Dictionary<Shape, uint> FileShapeIds { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the identifiers of shapes that have the same one as in the file that was read. A placeholder of LibreOffice names a shape of any master, and not of its own.</summary>
    internal HashSet<uint> KeptShapeIds { get; } = [];

    /// <summary>Gets the identifiers of the shapes that show the controls of the slides.</summary>
    internal Dictionary<ActiveXControl, uint> FileControlIds { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number that a comment has among those of its author: the one of the file, or one after the last.</summary>
    /// <param name="comment">The comment.</param>
    /// <returns>The number.</returns>
    internal uint GetCommentIndex(Comment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        if (_commentIndexes is null)
        {
            _commentIndexes = new Dictionary<Comment, uint>(ReferenceEqualityComparer.Instance);
            foreach (Commenter author in Presentation.Commenters)
            {
                uint last = author.LegacyIndexes.LastIdx;
                foreach (Comment each in author.Comments)
                {
                    _commentIndexes[each] = each.LegacyIdx ?? ++last;
                }
            }
        }

        return _commentIndexes.GetValueOrDefault(comment);
    }

    /// <summary>Gets the shapes that stand for a table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The shapes, planned once for each table.</returns>
    internal TableGroupWriter GetTable(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!_tables.TryGetValue(table, out TableGroupWriter? group))
        {
            // PowerPoint does not make the rows of a PPT file higher: it makes text that is too high for them smaller (measured with PowerPoint 16 for macOS). A table that is still the one
            // of a PPT file has the heights that PowerPoint gave it.
            IReadOnlyList<Length>? rows = Presentation.PptShapePackages?.IsCurrent(table) == true || table.Rows.Count == 0 || table.Columns.Count == 0
                ? null
                : (Services.TableFit as ITableRowMeasurer)?.MeasureRows(table, Scope.Cancellation);
            group = TableGroupWriter.Create(table, rows);
            _tables.Add(table, group);
        }

        return group;
    }

    /// <summary>Writes the text records of the document environment.</summary>
    /// <param name="writer">The writer, in the environment.</param>
    internal void WriteEnvironmentText(RecordWriter writer)
    {
        if (_records?.Defaults is { Length: > 0 } records)
        {
            writer.WriteRecords(records);
            return;
        }

        _styleWriter.WriteEnvironment(writer, Defaults);
    }

    /// <summary>Gives the page that a slide or layout names as its master in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>For a slide its content or title master, else the main master; <see langword="null"/> for none.</returns>
    internal PptPageEntry? GetMaster(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Role switch
        {
            PptPageRole.Slide => Plan.Find((page.Page as Slide)?.Layout) ?? page.Master,
            PptPageRole.Notes => Plan.FindSingle(PptPageRole.NotesMaster),
            PptPageRole.TitleMaster => page.Master,
            _ => null,
        };
    }

    /// <summary>Gets the shape that an identifier of <see cref="FindMasterShape"/> belongs to.</summary>
    /// <param name="shapeId">The identifier.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    internal Shape? GetMasterShape(uint shapeId)
    {
        return _shapesOfMasters.GetValueOrDefault(shapeId);
    }

    /// <summary>Notes the title and the body of a master, which the placeholders of its slides name.</summary>
    /// <param name="page">The master.</param>
    /// <param name="type">What the text of the shape is.</param>
    /// <param name="shapeId">The identifier of the shape.</param>
    /// <param name="shape">The shape.</param>
    internal void AddMasterShape(PptPageEntry page, PptTextType type, uint shapeId, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(page);
        _shapesOfMasters[shapeId] = shape;
        (uint title, uint body) = _masterShapes.GetValueOrDefault(page);
        bool isTitle = type is PptTextType.Title or PptTextType.CenterTitle;
        _masterShapes[page] = isTitle ? (title == 0 ? shapeId : title, body) : type == PptTextType.Other ? (title, body) : (title, body == 0 ? shapeId : body);
    }

    /// <summary>Notes a placeholder of the notes master, which the placeholders of the notes pages name.</summary>
    /// <param name="type">The type of the placeholder.</param>
    /// <param name="shapeId">The identifier of the shape.</param>
    /// <param name="shape">The shape.</param>
    internal void AddNotesShape(PlaceholderRole type, uint shapeId, Shape shape)
    {
        _shapesOfMasters[shapeId] = shape;
        _ = _notesShapes.TryAdd(type, shapeId);
    }

    /// <summary>Finds the placeholder of the notes master that one of a notes page follows.</summary>
    /// <param name="type">The type of the placeholder.</param>
    /// <returns>The identifier, or 0 for none.</returns>
    internal uint FindNotesShape(PlaceholderRole type)
    {
        return _notesShapes.GetValueOrDefault(type);
    }

    /// <summary>Finds the shape of the master that a placeholder follows.</summary>
    /// <param name="page">The page of the placeholder.</param>
    /// <param name="type">What the text of the placeholder is.</param>
    /// <returns>The identifier, or 0 for none.</returns>
    internal uint FindMasterShape(PptPageEntry page, PptTextType type)
    {
        if (GetMaster(page) is not { } master)
        {
            return 0;
        }

        (uint title, uint body) = _masterShapes.GetValueOrDefault(master);
        return type is PptTextType.Title or PptTextType.CenterTitle ? title : body;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Keeper.Dispose();
    }
}
