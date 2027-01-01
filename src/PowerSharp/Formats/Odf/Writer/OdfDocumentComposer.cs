// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Loading;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Security.Signatures;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Makes the parts and files of an OpenDocument presentation from a presentation (spec 23 section 6.8, FR-ODP-370 to FR-ODP-394). Everything is made before the first
/// byte of the document is written, so that what is lost is known then (FR-ODP-400).
/// </summary>
/// <remarks>
/// <para>
/// <b>Masters.</b> Each pair of a master and a layout that a slide uses is a master page. A template, and a presentation without slides, keeps the layouts that no slide
/// uses too, because they are what it is for; they are left out and reported otherwise.
/// </para>
/// <para>The presentation is only read. An object belongs to one save and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfDocumentComposer
{
    // The automatic styles of the two parts share one scope in a flat document, so their names must differ.
    private const string MasterStylePrefix = "M";

    private readonly Presentation _presentation;
    private readonly PresentationMetadata _properties;
    private readonly OdpSaveOptions _options;
    private readonly LayoutServices _layout;
    private readonly OdfSaveLosses _losses;
    private readonly OperationScope _scope;
    private readonly IReadOnlyList<Slide> _slides;
    private readonly OdfTargetProfile _profile;
    private readonly List<OutputFile> _files = [];
    // As the writers of the package compare them, with the paths that belong to the parts.
    private readonly HashSet<string> _paths = new(
        [OdfFormatDetection.MimetypeEntryName, OdfFormatDetection.ManifestEntryName, .. Enum.GetValues<OdfRootKind>().Select(OdfXmlPartWriter.PartName)],
        StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _templateNames = new(StringComparer.Ordinal);
    private readonly List<OdfTableWriter> _tables = [];
    private readonly List<OdfThemeResolver> _themes = [];
    private readonly Dictionary<EffectiveTheme, OdfThemeResolver> _byTheme = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Slide, string> _pageNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, (MasterPageEntry Entry, SlideMaster Master)> _masterPages = new(ReferenceEqualityComparer.Instance);
    private readonly OdfKeptStyles _kept;
    private readonly OdfStyleKeeper? _masterKeeper;
    private readonly OdfStyleKeeper? _slideKeeper;
    private readonly HashSet<SlideMaster> _mastersWithPlaceholders = new(ReferenceEqualityComparer.Instance);
    private readonly AutomaticStyleTable _masterStyles = new(MasterStylePrefix);
    private readonly AutomaticStyleTable _contentStyles = new();
    private readonly OdfDateStyleTable _masterDates = new(MasterStylePrefix);
    private ListStyle? _notesLevels;
    private readonly OdfDateStyleTable _contentDates = new();
    private readonly OdfGraphicStyleWriter _graphics;
    private readonly OutlineStyleWriter _outline;
    private readonly OdfShapeWriter _masterShapes;
    private readonly OdfShapeWriter _shapes;
    private readonly SmilTimingWriter _timing;
    private readonly OdfTransitionWriter _transitions;
    private readonly MasterPageWriter _masters;
    private readonly PageWriter _pages;
    private readonly OdfNotesWriter _notes;
    private readonly OdfShapeIds _ids;
    private readonly FontFaceWriter _fonts;

    // Whether the presentation is what an ODF file said and nothing else, so that the file needs no defaults of the model.
    private readonly bool _isUntouched;
    private readonly OdfThemeResolver _defaultTheme;

    // The files of the round trip need a package; a flat document has no place for them.
    private readonly bool _storesData;
    private SectionMarkerWriter? _sections;

    private OdfDocumentComposer(Presentation presentation, SaveOptions save, OdpSaveOptions options, IReadOnlyList<Slide> slides, OdfSaveLosses losses, OperationScope scope)
    {
        _presentation = presentation;
        _properties = PropertyUpdatePolicy.Prepare(presentation, save);
        _options = options;
        _layout = save.Layout;
        _slides = slides;
        _losses = losses;
        _scope = scope;
        _profile = OdfTargetProfile.From(options);
        _storesData = _profile is { WritesRoundTripMarkers: true, IsFlat: false };
        if (presentation.Masters.Count == 0)
        {
            throw new InvalidOperationException("The presentation has no slide master (INV-DOM-3), so it cannot be saved.");
        }

        SlideBase first = slides.Count > 0 ? slides[0] : presentation.Masters[0];
        _defaultTheme = ThemeOf(first);
        var media = new OdfMediaWriter(options, AddFile, null, scope) { Losses = losses, AddDirectory = _profile.IsFlat ? null : AddDirectory, AddObjectDirectory = AddDirectory };
        _graphics = new OdfGraphicStyleWriter(_profile, reference => losses.FindImage(presentation, reference), media.AddPicture) { Losses = losses };
        _outline = new OutlineStyleWriter(_defaultTheme, scope) { Losses = losses };
        _kept = presentation.OdfSource?.Styles ?? OdfKeptStyles.None;
        _isUntouched = IsCurrent && _kept.Index is not null && slides.All(slide => IsUntouched(slide) && (slide.Notes is not { } notes || IsUntouched(notes)));
        _templateNames.UnionWith(_kept.Templates.Select(static template => template.GetAttribute(OdfNamespace.Table, "name")!));
        _graphics.Offer(_kept.Resources, _kept.Pictures);
        foreach ((string kind, string name) in _kept.UsedResources)
        {
            _ = _graphics.Use(kind, name);
        }

        var services = new OdfShapeServices(presentation, options, _profile, _graphics, media, losses, scope)
        {
            SlideName = slide => _pageNames.GetValueOrDefault(slide),
            IsUntouched = _isUntouched,
            Charts = new OdfChartWriter(presentation, _profile, save.Layout.ChartSnapshot, losses, scope),
            SmartArt = save.Layout.SmartArt,
            Ink = save.Layout.InkSnapshot,
        };
        _masterShapes = CreateShapeWriter(services with { DateStyles = _masterDates, Keeper = _masterKeeper = CreateKeeper(OdfStyleSource.Styles, _masterStyles) }, _masterStyles, "table-master");
        _shapes = CreateShapeWriter(services with { DateStyles = _contentDates, Keeper = _slideKeeper = CreateKeeper(OdfStyleSource.Content, _contentStyles) }, _contentStyles, "table-");
        _timing = new SmilTimingWriter(_profile, scope, AddSound) { Losses = losses };
        _transitions = new OdfTransitionWriter(_profile, scope, AddSound) { Losses = losses };
        _ids = new OdfShapeIds(_timing.FindId);
        _masters = new MasterPageWriter(_outline, _masterStyles, _profile, presentation.DeckSize, presentation.NotesSize, scope) { Losses = losses, IsPresentationLayoutTaken = name => IsCurrent && _kept.HasPageLayout(name), FirstSlideNumber = presentation.FirstSlideNumber, OmitsLayers = _isUntouched && presentation.OdfSource!.Layers is null, Layers = _isUntouched ? presentation.OdfSource!.Layers : null };
        _pages = new PageWriter(_contentStyles, _defaultTheme, _profile, scope) { Losses = losses };
        _notes = new OdfNotesWriter(_masters, _masterStyles, _defaultTheme, _profile, scope);
        _fonts = new FontFaceWriter(options, AddFile, scope) { Losses = losses };

        string? AddSound(BlobId id, string name)
        {
            using Stream stream = presentation.Blobs.Get(id).OpenRead();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            if (content.Length == 0)
            {
                // The data is damaged from its start.
                losses.ReportUnreadable("sound");
                return null;
            }

            return media.AddSound(HyperlinkSound.FromWav(name.Length > 0 ? name : "sound", content.ToArray()));
        }
    }

    /// <summary>Gets the profile that the parts are written with; it counts what it leaves out.</summary>
    public OdfTargetProfile Profile => _profile;

    /// <summary>Makes the parts of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="save">The options of the save, for what the document properties say.</param>
    /// <param name="options">The options of the format; <see cref="OdpSaveOptions.Flat"/> and <see cref="OdpSaveOptions.Template"/> name the format.</param>
    /// <param name="slides">The slides to write, in the order of the presentation.</param>
    /// <param name="losses">Receives what cannot be written as it is.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The document.</returns>
    public static OdfDocumentComposer Compose(Presentation presentation, SaveOptions save, OdpSaveOptions options, IReadOnlyList<Slide> slides, OdfSaveLosses losses, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(losses);
        ArgumentNullException.ThrowIfNull(scope);
        var composer = new OdfDocumentComposer(presentation, save, options, slides, losses, scope);
        composer.ReportStructure();
        composer.AddMasters();
        composer.AddSlides();
        composer.AddHandout();
        composer.AddRoundTripFiles();
        composer.AddKeptFiles();
        composer._fonts.AddRange(composer._outline.FindTypefaces());
        composer._fonts.Keep(composer._kept.Faces);
        foreach (OdfThemeResolver theme in composer._themes)
        {
            if (theme.ThemeValueCount > 0)
            {
                losses.Report(DiagnosticDescriptors.ThemeColorsAndFontsResolved, "theme");
                break;
            }
        }

        return composer;
    }

    /// <summary>Writes every part once to nowhere, so that the profile has counted everything that it leaves out.</summary>
    public void Rehearse()
    {
        if (_profile.IsFlat)
        {
            WriteFlat(Stream.Null, null);
            return;
        }

        foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
        {
            OdfXmlPartWriter.Write(Stream.Null, kind, _profile.Version, _profile.Filter(write), _scope, declare);
        }
    }

    /// <summary>Writes the document.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="encryptor">Encrypts the entries, or <see langword="null"/> for a plain document. A flat document has no encrypted form.</param>
    public void Write(Stream output, OdfEntryEncryptor? encryptor)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_profile.IsFlat)
        {
            if (encryptor is not null)
            {
                throw new ArgumentException("A flat document cannot be encrypted.", nameof(encryptor));
            }

            using ProgressScope progress = _scope.Progress.BeginPhase(ProgressPhase.Writing, 1, FlatOdfWriter.CoreParts, ProgressUnit.Parts);
            WriteFlat(output, progress);
            return;
        }

        var package = new OdfPackageWriter(_profile.Version, _profile.IsTemplate, _scope);
        foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
        {
            package.SetPart(kind, _profile.Filter(write), declare);
        }

        foreach (OutputFile file in _files)
        {
            if (file.Source is { } source)
            {
                package.AddFile(file.Path, file.MediaType, source);
            }
            else
            {
                package.AddDirectory(file.Path, file.MediaType);
            }
        }

        package.SetEncryption(encryptor);
        package.Write(output);
    }

    private void WriteFlat(Stream output, ProgressScope? progress)
    {
        var flat = new FlatOdfWriter(_profile, _scope);
        foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
        {
            flat.SetPart(kind, _profile.Filter(write), declare);
        }

        foreach (OutputFile file in _files)
        {
            if (file.Source is { } source)
            {
                flat.AddFile(file.Path, file.MediaType, source);
            }
            else
            {
                flat.AddDirectory(file.Path, file.MediaType);
            }
        }

        flat.Write(output, progress);
    }

    // Bits 1 to 3 of fsType say what the license permits; an outline may be embedded unless it is restricted or only its bitmaps may be.
    private static bool PermitsEmbedding(IBlobSource font)
    {
        using Stream stream = font.OpenRead();
        Span<byte> head = stackalloc byte[12];
        if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length)
        {
            return false;
        }

        int tables = BinaryPrimitives.ReadUInt16BigEndian(head[4..]);
        if (tables > 256 || BinaryPrimitives.ReadUInt32BigEndian(head) is not (0x00010000 or 0x4F54544F or 0x74727565))
        {
            return false;
        }

        byte[] directory = new byte[tables * 16];
        if (stream.ReadAtLeast(directory, directory.Length, throwOnEndOfStream: false) < directory.Length)
        {
            return false;
        }

        for (int i = 0; i < tables; i++)
        {
            ReadOnlySpan<byte> table = directory.AsSpan(i * 16, 16);
            if (BinaryPrimitives.ReadUInt32BigEndian(table) != 0x4F532F32)
            {
                continue;
            }

            long offset = BinaryPrimitives.ReadUInt32BigEndian(table[8..]) + 8L;
            Span<byte> type = stackalloc byte[2];
            using Stream second = font.OpenRead();
            byte[] skipped = new byte[4096];
            while (offset > 0)
            {
                int read = second.Read(skipped, 0, (int)Math.Min(offset, skipped.Length));
                if (read == 0)
                {
                    return false;
                }

                offset -= read;
            }

            if (second.ReadAtLeast(type, 2, throwOnEndOfStream: false) < 2)
            {
                return false;
            }

            int flags = BinaryPrimitives.ReadUInt16BigEndian(type);
            return (flags & 0x000E) != 0x0002 && (flags & 0x0200) == 0;
        }

        return false;
    }

    private static void Start(XmlWriter xml, OdfNamespace ns, string localName)
    {
        MasterPageWriter.Start(xml, ns, localName);
    }

    private static void Section(XmlWriter xml, string localName, params ReadOnlySpan<Action<XmlWriter>> writers)
    {
        Start(xml, OdfNamespace.Office, localName);
        foreach (Action<XmlWriter> write in writers)
        {
            write(xml);
        }

        xml.WriteEndElement();
    }

    private static bool IsPlain(Shape shape)
    {
        return shape.Placeholder is null;
    }

    private OdfStyleKeeper? CreateKeeper(OdfStyleSource part, AutomaticStyleTable styles)
    {
        return _presentation.OdfSource is { } source ? new OdfStyleKeeper(source.Shapes, _kept, part, styles, _graphics, _outline.Has) : null;
    }

    private OdfShapeWriter CreateShapeWriter(OdfShapeServices services, AutomaticStyleTable styles, string templatePrefix)
    {
        var text = new OdfTextWriter(_outline, styles, _scope) { Losses = _losses };
        return new OdfShapeWriter(services, styles, text, _outline, theme =>
        {
            var table = new OdfTableWriter(styles, text, theme, _options, _scope, templatePrefix + (_tables.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "-", _templateNames) { Losses = _losses, Keeper = services.Keeper, FindTemplate = FindTemplate };
            table.Reserve(_kept.CellStyles.Select(static style => style.GetAttribute(OdfNamespace.Style, "name")!));
            _tables.Add(table);
            return table;
        });
    }

    // The template that a table style was made from, while the styles of the file are written.
    private string? FindTemplate(TableStyle style)
    {
        return IsCurrent && _presentation.OdfSource!.TableTemplates.TryGetValue(style, out string? name) && _kept.HasTemplate(name) ? name : null;
    }

    private void AddFile(string path, string mediaType, IBlobSource source)
    {
        if (_paths.Add(path))
        {
            _files.Add(new OutputFile(path, mediaType, source));
        }
    }

    private void AddDirectory(string path, string mediaType)
    {
        if (_paths.Add(path))
        {
            _files.Add(new OutputFile(path, mediaType, null));
        }
    }

    private OdfThemeResolver ThemeOf(SlideBase page)
    {
        EffectiveTheme theme = page.GetEffectiveTheme();
        if (!_byTheme.TryGetValue(theme, out OdfThemeResolver? resolver))
        {
            resolver = new OdfThemeResolver(theme, font => theme.ResolveTypeface(font, null), null);
            _byTheme.Add(theme, resolver);
            _themes.Add(resolver);
        }

        return resolver;
    }

    // ---- What a document of this format has no place for ----

    private void ReportStructure()
    {
        if (_profile.WritesRoundTripMarkers)
        {
            _sections = SectionMarkerWriter.Create(_presentation.SectionsOrNull, _slides);
        }

        for (int i = _sections is null && !_profile.WritesLibreOfficeExtensions ? _presentation.SectionsOrNull?.Count ?? 0 : 0; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.SectionsDropped2);
        }

        for (int i = _storesData ? 0 : _presentation.CustomXmlParts.Count; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.CustomXMLDropped);
        }

        if (_presentation.MacroProject is not null)
        {
            _losses.Report(DiagnosticDescriptors.VBAProjectDropped);
        }

        foreach (EmbeddedFont font in _presentation.FontsForReading.EmbeddedFonts)
        {
            EmbeddedFont files = font;
            bool permitted = false;
            if (_options.EmbedFonts && !PartFailures.IsReadableForSave(_presentation, font))
            {
                _losses.Report(DiagnosticDescriptors.EmbeddedFontDropped2, ConversionLossKind.Dropped, LossSeverity.DataLoss, "font.unreadable", Ppt.Writer.PptFontEmbedding.UnreadableAction);
                _fonts.Add(new OdfFontSource(font.Typeface, font.PitchFamily, font.Panose, font.Charset));
                continue;
            }

            if (_options.EmbedFonts && font.Format == EmbeddedFontFormat.Sfnt)
            {
                permitted = new[] { font.Regular, font.Bold, font.Italic, font.BoldItalic }.OfType<IBlobSource>().All(PermitsEmbedding);
            }
            else if (_options.EmbedFonts && (_layout.FontEmbedding as IFontEmbedder)?.DecodeToFiles(_presentation, font) is { } data)
            {
                // ODF has names for font files only; the parts of the other formats hold Embedded OpenType.
                files = Ppt.Writer.PptFontEmbedding.WithData(font, data);
                permitted = true;
            }

            _fonts.Add(new OdfFontSource(font.Typeface, font.PitchFamily, font.Panose, font.Charset, files.Regular, permitted) { OtherStyles = [files.Bold, files.Italic, files.BoldItalic] });
        }

        if (_presentation.ExistingSecurity is { } security)
        {
            if (security.SensitivityLabels.Count > 0)
            {
                _ = BinaryLabelMapper.PrepareSave(security, _properties.Custom);
                _losses.Report(DiagnosticDescriptors.SensitivityLabelsKeptAsCustomProperties);
            }

            if (security.WriteProtection is not null)
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, "security.writeProtection");
            }
        }

        if (_presentation.SourcePackage is { } package && SignatureSaveStage.IsSigned(package.Package))
        {
            _losses.Report(DiagnosticDescriptors.OOXMLSignaturesDropped, "signature");
        }

        if (_presentation.OdfSource is { SignatureFiles: > 0 } && _presentation.ExistingSecurity?.Signatures.LeavesFileSignatures != false)
        {
            _losses.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, "odf.signature");
        }

        ReportTags(_storesData ? null : _presentation.ExistingCustomData);
    }

    private void ReportTags(AppData? data)
    {
        for (int i = data?.Tags.Count ?? 0; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.TagsDropped);
        }
    }

    private void ReportTags(SlideBase page)
    {
        bool isStored = _storesData && PowerSharpPartsWriter.IsStored(page, _slides);
        ReportTags(isStored ? null : page.ExistingCustomData);
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (!(isStored && page is Slide && PowerSharpPartsWriter.IsStored(shape)) && shape.ExistingCustomData is { Tags.Count: > 0 } data)
            {
                ModelNode? before = _losses.Enter(shape);
                ReportTags(data);
                _losses.Leave(before);
            }
        }
    }

    // ---- Master pages ----

    private void AddMasters()
    {
        var used = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in _slides)
        {
            if (slide.Layout is { } layout)
            {
                _ = used.Add(layout);
            }
        }

        bool keepsAll = _profile.IsTemplate || used.Count == 0;

        // A master page of an ODF file is one that its users can choose, whether a page has it or not.
        bool IsNamed(SlideBase page)
        {
            return _presentation.OdfSource?.MasterPages.ContainsKey(page) == true;
        }

        bool IsWritten(SlideLayout layout)
        {
            return keepsAll || used.Contains(layout) || IsNamed(layout);
        }

        foreach (SlideMaster master in _presentation.Masters)
        {
            if (IsCurrent && IsNamed(master))
            {
                AddSourceMasterPage(master);
                continue;
            }

            bool isWritten = false;
            foreach (SlideLayout layout in master.Layouts)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                if (IsWritten(layout))
                {
                    AddMasterPage(master, layout);
                    isWritten = true;
                }
                else
                {
                    // Nothing that is shown changes, so this alone does not refuse a save.
                    _losses.Report(
                        DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, ConversionLossKind.Dropped, LossSeverity.Info, "layout.unused", "omitted: no slide has the layout");
                }
            }

            if (!isWritten && keepsAll && master.Layouts.Count == 0)
            {
                AddMasterPage(master, null);
            }
            else if (isWritten)
            {
                ModelNode? before = _losses.Enter(master);
                ReportTags(master);
                _losses.Leave(before);
            }
            else
            {
                _losses.Report(
                    DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, ConversionLossKind.Dropped, LossSeverity.Info, "master.unused", "omitted: no slide has a layout of the master");
            }
        }
    }

    private static List<MasterPagePlaceholder> PlaceholdersOf(SlideBase page)
    {
        var placeholders = new List<MasterPagePlaceholder>();
        foreach (Shape shape in page.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder)
            {
                ShapePlacement frame = shape.GetEffectiveFrame().Value;
                placeholders.Add(new MasterPagePlaceholder(placeholder.Type, new Rect2D(frame.X, frame.Y, frame.Width, frame.Height), placeholder.Orientation));
            }
        }

        return placeholders;
    }

    // A master page of an ODF file is a master here. Its layouts were made by the load, for the presentation page layouts that the slides name, and are made again from the same slides.
    private void AddSourceMasterPage(SlideMaster master)
    {
        AddMasterPage(master, null, isWhole: true);
        MasterPageEntry entry = _masterPages[master].Entry;
        var named = new HashSet<SlideLayout>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in _slides)
        {
            if (slide.Layout is { } layout && _presentation.OdfSource!.Shapes.FindPage(slide) is null or { HasLayoutName: true } && FindPageLayout(slide) is null)
            {
                _ = named.Add(layout);
            }
        }

        foreach (SlideLayout layout in master.Layouts)
        {
            _masterPages.Add(layout, (named.Contains(layout) ? entry with { PresentationLayoutName = _masters.AddPresentationLayout(PlaceholdersOf(layout)) } : entry, master));
        }
    }

    // The presentation page layout that a slide of the file named, while the layouts of the file are written.
    private string? FindPageLayout(Slide slide)
    {
        return IsCurrent && _presentation.OdfSource!.Shapes.FindPage(slide)?.LayoutName is { } name && _kept.HasPageLayout(name) ? name : null;
    }

    // A master page keeps its name while its master or layout does.
    private OdfSourceMasterPage? FindSourcePage(SlideBase page)
    {
        return _presentation.OdfSource?.MasterPages.GetValueOrDefault(page) is { } own && own.Name == page.Name ? own : null;
    }

    private void AddMasterPage(SlideMaster master, SlideLayout? layout, bool isWhole = false)
    {
        SlideBase page = (SlideBase?)layout ?? master;
        ModelNode? before = _losses.Enter(page);
        OdfThemeResolver theme = ThemeOf(page);
        _outline.Theme = theme;
        Fill background = page.GetEffectiveBackground().Fill.Value;
        ListStyle? notesStyle = _presentation.NotesMaster?.NotesStyle;
        List<MasterPagePlaceholder> placeholders = PlaceholdersOf(page);
        bool hasMasterPlaceholders = layout is not null && _mastersWithPlaceholders.Add(master);
        OdfShapeIds ids = _ids.ForPage();
        ids.AddTargets(master.Shapes.Descendants(), layout is null || hasMasterPlaceholders ? null : IsPlain);
        if (layout is not null)
        {
            ids.AddTargets(layout.Shapes.Descendants());
            ReportTags(layout);
        }

        if (_presentation.NotesMaster is { } notesMaster)
        {
            ids.AddTargets(notesMaster.Shapes.Descendants());
        }

        OdfSourceMasterPage? own = IsCurrent ? _presentation.OdfSource!.MasterPages.GetValueOrDefault(page) : null;
        PreservedPayload? ownNotes = own?.Notes;
        var source = new MasterPageSource(
            master.Name ?? string.Empty,
            layout is null ? string.Empty : layout.Name,
            master.Id,
            layout?.Id ?? 0,
            master.TextStyles,
            placeholders,
            notesStyle: notesStyle,
            background: background is SolidFill solid ? solid.Color : null,
            showMasterShapes: layout?.DrawsMasterShapes ?? true,
            masterShapes: (xml, context) =>
            {
                if (isWhole)
                {
                    // The theme and the forms come before the shapes.
                    OdfPreservedWriter.WriteElements(xml, page, _profile, _scope, written: ownNotes);
                }

                WriteTemplateShapes(xml, master, context, theme, master, ids, isPlaceholder: isWhole ? null : false);
            },
            layoutShapes: (xml, context) =>
            {
                if (isWhole)
                {
                    return;
                }

                if (layout is not null)
                {
                    WriteTemplateShapes(xml, layout, context, theme, master, ids, isPlaceholder: false);
                }

                WriteTemplateShapes(xml, page, context, theme, master, ids, isPlaceholder: true);
                OdfPreservedWriter.WriteElements(xml, page, _profile, _scope, written: ownNotes);
            },
            notes: _presentation.NotesMaster is { } notes ? NotesOf(notes, own, (xml, context) => WriteNotesMaster(xml, notes, context, master, ids, ownNotes)) : null)
        {
            WritesPlaceholders = false,
            LayoutTypeToken = layout?.LayoutTypeToken,
            IsWhole = isWhole,
            PageName = FindSourcePage(page)?.PageName,
            PageId = FindSourcePage(page)?.Id,
            PageLayout = isWhole ? own?.PageLayout : null,
            NotesLayout = own?.NotesLayout,
            NotesSize = own?.NotesSize,
            HasNoDrawingPageStyle = isWhole && own is { StyleName: null },
            DrawingPageStyle = isWhole ? _masterKeeper?.FindMasterPageStyle(_presentation.OdfSource?.MasterPages.GetValueOrDefault(master)?.StyleName) : null,
            MasterPlaceholders = !hasMasterPlaceholders ? null : (xml, context) =>
            {
                ModelNode? outer = _losses.Enter(master);
                WriteTemplateShapes(xml, master, context, ThemeOf(master), master, ids, isPlaceholder: true);
                _losses.Leave(outer);
            },
            DrawingPageProperties = BackgroundOf(background, theme),
        };
        MasterPageEntry entry = _masters.Add(source);
        _masterPages.Add(page, (entry, master));
        List<string> styles = [.. entry.TextStyles.Styles.Select(static style => style.Name)];
        if (source.PageName is not null && IsCurrent)
        {
            if (_kept.FindPresentationStyles(styles, _graphics.Use) is { Count: > 0 } kept)
            {
                _outline.Keep(entry.TextStyles, [.. kept.Select(style => style.With(_graphics.WithPictures(style.Element), style.ParentName))]);
            }
            else if (!_kept.HasPresentationStyle(styles))
            {
                _outline.OmitUnlessReferenced(entry.TextStyles);
            }
        }

        _losses.Leave(before);
    }

    private NotesPageSource NotesOf(NotesMaster notes, OdfSourceMasterPage? own, MasterPageShapeWriter shapes)
    {
        string? style = own?.NotesStyleName is { } name ? _masterKeeper?.FindMasterPageStyle(name) : null;
        return new NotesPageSource([], shapes)
        {
            DrawingPageStyle = style,
            DrawingPageProperties = style is null && notes.BackgroundOrNull is { HasContent: true } ? BackgroundOf(notes.GetEffectiveBackground().Fill.Value, ThemeOf(notes)) : null,
        };
    }

    private List<AutomaticStyleProperty> BackgroundOf(Fill background, OdfThemeResolver theme)
    {
        var properties = new List<AutomaticStyleProperty>();
        _graphics.AddFill(properties, background, theme, new Size2D(_presentation.DeckSize.Width, _presentation.DeckSize.Height), OdfPropertyGroup.DrawingPage);
        return properties;
    }

    private void WriteTemplateShapes(XmlWriter xml, SlideBase page, MasterPageShapeContext context, OdfThemeResolver theme, SlideMaster master, OdfShapeIds ids, bool? isPlaceholder)
    {
        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = context.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsTemplate = true,
            Ids = ids,
            WriteAttributes = isPlaceholder == false ? context.WriteShapeAttributes : WriteBackgroundLayer,
        };
        int order = 0;
        foreach (Shape shape in page.Shapes.Shapes)
        {
            // The place on the page is noted when the shapes are written in two groups.
            target.Order = isPlaceholder is null ? null : order++;
            if (IsPlain(shape) != isPlaceholder)
            {
                _masterShapes.Write(xml, shape, target);
            }
        }
    }

    private void WriteNotesMaster(XmlWriter xml, NotesMaster notes, MasterPageShapeContext context, SlideMaster master, OdfShapeIds ids, PreservedPayload? own)
    {
        if (own is not null && _masterKeeper is { } keeper && OdfPreservedWriter.TryWriteChildren(xml, own, _scope, keeper.FindStyle))
        {
            return;
        }

        var target = new OdfShapeTarget
        {
            Theme = ThemeOf(notes),
            TextStyles = context.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsTemplate = true,
            IsNotes = true,
            Ids = ids,
            WriteAttributes = WriteBackgroundLayer,
        };
        foreach (Shape shape in notes.Shapes.Shapes)
        {
            _masterShapes.Write(xml, shape, target);
        }
    }

    private static void WriteBackgroundLayer(XmlWriter xml)
    {
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "layer", MasterPageWriter.BackgroundObjectsLayer);
    }

    // What OutlineStyleWriter makes the styles from: ODF has one style for the notes, that of the first level.
    private IReadOnlyList<ListStyle> ProvidedBy(OutlineStyleRole role, SlideMaster master)
    {
        return role switch
        {
            OutlineStyleRole.Title => [master.TextStyles.Title],
            OutlineStyleRole.Notes => _presentation.NotesMaster is { } notes ? [_notesLevels ??= OutlineStyleMapper.SpreadNotes(notes.NotesStyle)] : [],
            OutlineStyleRole.Background or OutlineStyleRole.BackgroundObjects => [],
            _ => [master.TextStyles.Body],
        };
    }

    // The header, the date, the footer and the number, which have a place, a text and a look of their own.
    private static bool IsHandoutItem(Shape shape)
    {
        return shape is VectorShape { Placeholder.Type: PlaceholderRole.Header or PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.SlideNumber };
    }

    private void AddHandout()
    {
        if (_presentation.HandoutMaster is not { } handout)
        {
            return;
        }

        ModelNode? before = _losses.Enter(handout);
        OutlineStyleSet? styles = _outline.Sets.Count > 0 ? _outline.Sets[0] : null;
        var placeholders = new List<MasterPagePlaceholder>();
        foreach (Shape shape in handout.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder && (styles is null || !IsHandoutItem(shape)))
            {
                ShapePlacement frame = shape.GetEffectiveFrame().Value;
                placeholders.Add(new MasterPagePlaceholder(placeholder.Type, new Rect2D(frame.X, frame.Y, frame.Width, frame.Height)));
            }
        }

        OdfThemeResolver theme = ThemeOf(handout);
        _ids.AddTargets(handout.Shapes.Descendants(), shape => IsHandoutItem(shape) || IsPlain(shape));

        // The handout of an ODF file is written as it was; the thumbnails, which the model has no place for, are kept with it.
        bool isWhole = IsCurrent && styles is not null && _kept.Index is not null;
        _notes.AddHandoutMaster(new HandoutMasterSource(
            isWhole && SizeOfHandout(handout) is { } size ? size : _presentation.NotesSize,
            isWhole ? [] : placeholders,
            handout.BackgroundOrNull is not null && handout.GetEffectiveBackground().Fill.Value is SolidFill solid ? solid.Color : null,
            (xml, _) =>
            {
                if (isWhole)
                {
                    OdfPreservedWriter.WriteElements(xml, handout, _profile, _scope);
                }

                foreach (Shape shape in handout.Shapes.Shapes)
                {
                    bool isItem = isWhole || IsHandoutItem(shape);
                    if ((isItem || IsPlain(shape)) && styles is not null)
                    {
                        _masterShapes.Write(xml, shape, new OdfShapeTarget { Theme = theme, TextStyles = styles, IsTemplate = isItem, IsNotes = isItem, Ids = _ids, WriteAttributes = WriteBackgroundLayer });
                    }
                }
            },
            StyleNameMemory.TryGet(handout, OdfNamespace.Draw, "style-name", out string style) ? _masterKeeper?.FindMasterPageStyle(style) : null,
            isWhole && StyleNameMemory.TryGet(handout, OdfNamespace.Presentation, "presentation-page-layout-name", out string pageLayout) && _kept.HasPageLayout(pageLayout) ? pageLayout : null));
        _losses.Leave(before);
    }

    // The model has one size for notes and handouts, and an ODF file can have two.
    private Size2D? SizeOfHandout(HandoutMaster handout)
    {
        return StyleNameMemory.TryGet(handout, OdfNamespace.Style, "page-layout-name", out string name)
            ? OdfPageLayouts.ReadSize(_scope, OdfPageLayouts.Find(_kept.Index!, _scope, name, null), null, OdfPageLayouts.IsNotesExtent)
            : null;
    }

    // ---- Slides ----

    private void AddSlides()
    {
        string?[] wanted = new string?[_slides.Count];
        for (int i = 0; i < wanted.Length; i++)
        {
            wanted[i] = _slides[i].Name;
        }

        IReadOnlyList<string> names = PageWriter.PlanNames(wanted);
        for (int i = 0; i < names.Count; i++)
        {
            _pageNames.Add(_slides[i], names[i]);
        }

        // Shapes that connectors and animations refer to have their identifiers before anything is written.
        for (int i = 0; i < _slides.Count; i++)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            ModelNode? before = _losses.Enter(_slides[i]);
            AddSlide(_slides[i], names[i]);
            _losses.Leave(before);
        }
    }

    private void AddSlide(Slide slide, string name)
    {
        ReportTags(slide);
        (MasterPageEntry entry, SlideMaster master) = MasterPageOf(slide);
        OdfThemeResolver theme = ThemeOf(slide);
        OdfSlideTransition transition = _transitions.Map(slide.Transition);
        PageShapeWriter? animations = _presentation.OdfSource?.Shapes.FindAnimations(slide) is { } kept ? _timing.Keep(kept) : _timing.ForSlide(slide, theme, transition.Page);
        _ids.AddTargets(slide.Shapes.Descendants());
        var properties = new List<AutomaticStyleProperty>(transition.Properties);
        if (slide.BackgroundOrNull is { HasContent: true })
        {
            properties.AddRange(BackgroundOf(slide.GetEffectiveBackground().Fill.Value, theme));
        }

        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = entry.TextStyles,
            Provided = role => ProvidedBy(role, master),
            Ids = _ids,
            ParagraphId = paragraph => _timing.FindId(paragraph),
        };
        var elements = new List<PageElement>
        {
            new PageShapes((xml, _) =>
            {
                foreach (Shape shape in slide.Shapes.Shapes)
                {
                    if (!IsDeclaration(shape))
                    {
                        _shapes.Write(xml, shape, target);
                    }
                    else if (!_profile.WritesRoundTripMarkers)
                    {
                        ReportFooter(shape);
                    }
                }

                foreach (ActiveXControl control in slide.Controls)
                {
                    _shapes.WriteControl(xml, control);
                }

                WriteDeclaredShapes(xml, slide, target);
                OdfPreservedWriter.WriteElements(xml, slide, _profile, _scope);
                _sections?.Write(xml, slide);
            }),
        };
        _ = _pages.Add(new PageSource(
            name,
            FindPageLayout(slide) is { } pageLayout ? entry with { PresentationLayoutName = pageLayout } : entry,
            elements,
            HeaderFooterOf(slide),
            DrawsMasterShapes: slide.DrawsMasterShapes,
            Hidden: slide.Hidden,
            DrawingPageProperties: properties,
            Animations: animations,
            Notes: slide.Notes is { } notes ? NotesOf(notes, entry, master) : null,
            Theme: theme,
            Id: _timing.FindId(slide),
            File: _presentation.OdfSource?.Shapes.FindPage(slide),
            StyleName: _slideKeeper?.FindPageStyle(slide),
            Comments: slide.CommentsOrNull is { Count: > 0 } comments ? new OdfCommentWriter(_profile, _scope) { Losses = _losses, Source = _presentation.OdfSource?.Shapes }.ForSlide([.. comments]).Write : null));
    }

    // LibreOffice and PowerPoint write the date, the footer and the number of a slide as frames of the page where the page has its own; these stay frames.
    private bool IsDeclaration(Shape shape)
    {
        return OdfShapeWriter.IsDeclared(shape) && _presentation.OdfSource?.Shapes.IsFrameOfPage(shape) != true;
    }

    // The date, the footer and the number are declarations of the page. With round-trip markers the shapes that they were are in ps:slide-shapes too, with their name, place and look.
    private void WriteDeclaredShapes(XmlWriter xml, Slide slide, OdfShapeTarget target)
    {
        if (!_profile.WritesRoundTripMarkers)
        {
            return;
        }

        bool isStarted = false;
        int order = 0;
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (IsDeclaration(shape))
            {
                if (!isStarted)
                {
                    Start(xml, OdfNamespace.PowerSharp, PageReader.SlideShapes);
                    isStarted = true;
                }

                target.Order = order;
                _shapes.Write(xml, shape, target);
            }

            order++;
        }

        target.Order = null;
        if (isStarted)
        {
            xml.WriteEndElement();
        }
    }

    private (MasterPageEntry Entry, SlideMaster Master) MasterPageOf(Slide slide)
    {
        if (slide.Layout is { } layout && _masterPages.TryGetValue(layout, out (MasterPageEntry, SlideMaster) found))
        {
            return found;
        }

        // A slide without a layout, which only a damaged file has.
        SlideMaster first = _presentation.Masters[0];
        SlideBase page = first.Layouts.Count > 0 ? first.Layouts[0] : first;
        if (!_masterPages.ContainsKey(page))
        {
            AddMasterPage(first, page as SlideLayout);
        }

        return _masterPages[page];
    }

    private PageShapeWriter NotesOf(NotesPage notes, MasterPageEntry entry, SlideMaster master)
    {
        ReportTags(notes);
        OdfThemeResolver theme = ThemeOf(notes);
        _ids.AddTargets(notes.Shapes.Descendants());
        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = entry.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsNotes = true,
            Ids = _ids,
            PageNumber = _pages.Pages.Count + 1,
        };
        return _notes.ForSlide(new NotesSlideSource(
            [new PageShapes((xml, _) =>
            {
                ModelNode? before = _losses.Enter(notes);
                foreach (Shape shape in notes.Shapes.Shapes)
                {
                    if (!IsDeclaration(shape))
                    {
                        _shapes.Write(xml, shape, target);
                    }
                }

                OdfPreservedWriter.WriteElements(xml, notes, _profile, _scope);
                _losses.Leave(before);
            })],
            notes.DrawsMasterShapes,
            notes.BackgroundOrNull is { HasContent: true } && notes.GetEffectiveBackground().Fill.Value is SolidFill solid ? solid.Color : null,
            theme: theme,
            file: _presentation.OdfSource?.Shapes.FindPage(notes),
            styleName: _slideKeeper?.FindPageStyle(notes)));
    }

    // The date, the footer and the number of a slide are declarations: their place and their look are those of the master page.
    private void ReportFooter(Shape shape)
    {
        if (shape.DeclaredTransform is not null)
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.footerPosition");
        }

        if (shape.Placeholder?.Type == PlaceholderRole.SlideNumber && shape is ITextBodyOwner { TextBody: { } body }
            && !(body.Paragraphs.Count == 1 && body.Paragraphs[0].Items is [TextField] or []))
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.slideNumberText");
        }
    }

    private PageHeaderFooter HeaderFooterOf(Slide slide)
    {
        SlideHeaderFooter items = slide.HeaderFooter;
        bool showsNumber = items.IsSlideNumberVisible && !IsFrame(PlaceholderRole.SlideNumber);
        bool showsFooter = items.IsFooterVisible && !IsFrame(PlaceholderRole.Footer);
        bool showsDate = items.IsDateTimeVisible && !IsFrame(PlaceholderRole.DateTime);
        PageDateTime? date = null;
        if (showsDate && items.DateTime is { } shown && (shown.Field is not null || shown.Text is { Length: > 0 }))
        {
            date = new PageDateTime(shown.Field is null, shown.Text, shown.Field?.DateTimeFormatNumber is { } format ? _contentDates.GetName(format) : null);
        }

        return new PageHeaderFooter(showsNumber, showsFooter, showsDate, FooterText: showsFooter ? items.FooterText : null, DateTime: date);

        // What the page has as a frame is not declared as well: it would be there twice.
        bool IsFrame(PlaceholderRole role)
        {
            return slide.Shapes.Shapes.Any(shape => shape.Placeholder?.Type == role && !IsDeclaration(shape));
        }
    }

    // ---- Files of the source ----

    private void AddRoundTripFiles()
    {
        if (_storesData)
        {
            PowerSharpPartsWriter.Write(_presentation, _slides, AddFile, _scope);
        }
    }

    private void AddKeptFiles()
    {
        if (_presentation.OdfSource is not { } source)
        {
            return;
        }

        foreach (OdfKeptFile file in source.Files)
        {
            if (file.Path.StartsWith(PowerSharpPartsWriter.Folder, StringComparison.Ordinal))
            {
                // Data of an earlier save that the load was told not to use: next to the slides of this save they would be wrong.
                _profile.Omit(OdfTargetProfile.OmissionCode, "kept.powerSharpData");
                continue;
            }

            if (CanKeep(file.Path, isDirectory: false))
            {
                AddFile(file.Path, file.MediaType, _presentation.Blobs.Get(file.Id));
            }
        }

        foreach ((string path, string mediaType) in source.Directories)
        {
            if (CanKeep(path, isDirectory: true))
            {
                AddDirectory(path, mediaType);
            }
        }

        // What an encrypted document signs is not what a plain one has, and the reverse.
        _ = OdfMacroPreserver.Write(
            source.Macros,
            AddFile,
            AddDirectory,
            _ => _losses.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, "odf.macroSignature"),
            _presentation.Blobs,
            _scope,
            keepsSignatures: !_profile.IsFlat && !source.IsEncrypted && _options.Encryption.OpenPgpRecipients.Count == 0 && _presentation.ExistingSecurity is not { HasPassword: true });
    }

    // A damaged document has paths that no package can have, and an archive can have two files whose names differ only in the case of letters.
    private bool CanKeep(string path, bool isDirectory)
    {
        if (OdfPackageWriter.FindPathError(path, isDirectory) is null && !_paths.Contains(path))
        {
            return true;
        }

        if (!_files.Exists(file => file.Path == path))
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "kept.path");
        }

        return false;
    }

    // ---- Parts ----

    private IEnumerable<(OdfRootKind Kind, Action<XmlWriter> Write, IReadOnlyCollection<OdfNamespace>? Declare)> Parts()
    {
        yield return (OdfRootKind.Content, WriteContent, null);
        yield return (OdfRootKind.Styles, WriteStyles, null);
        yield return (OdfRootKind.Meta, xml => OdfMetaWriter.Write(xml, _properties, _profile, _scope, source: _presentation.OdfSource?.Template), null);
        yield return (OdfRootKind.Settings, WriteSettings, OdfSettingsWriter.AlsoDeclare);
    }

    private void WriteContent(XmlWriter xml)
    {
        ReportKept();
        if (_presentation.OdfSource is { } source)
        {
            OdfMacroPreserver.WriteScriptsElement(source.Macros, xml, _presentation.Blobs, _scope);
        }

        WriteFonts(xml);
        Section(xml, "automatic-styles", _contentStyles.Write, _contentDates.Write);
        Start(xml, OdfNamespace.Office, "body");
        Start(xml, OdfNamespace.Office, "presentation");
        _pages.WriteDeclarations(xml);
        _pages.WritePages(xml);
        if (_profile.WritesLibreOfficeExtensions && _presentation.SectionsOrNull is { Count: > 0 } sections)
        {
            SectionMarkerWriter.WriteList(xml, sections, _slides, [.. _pages.Pages.Select(static page => page.Name)]);
        }

        WriteShow(xml);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteFonts(XmlWriter xml)
    {
        if (_fonts.Count > 0)
        {
            Section(xml, "font-face-decls", _fonts.Write);
        }
    }

    private void WriteStyles(XmlWriter xml)
    {
        WriteFonts(xml);
        Section(
            xml,
            "styles",
            _graphics.WriteResources,
            WriteDefaults,
            WriteKeptStyles,
            WriteKeptTables,
            _outline.Write,
            WriteKeptPageLayouts,
            _masters.WritePresentationLayouts,
            writer =>
            {
                foreach (OdfTableWriter table in _tables)
                {
                    table.WriteTemplates(writer);
                }
            });
        Section(xml, "automatic-styles", _masters.WritePageLayouts, _masterStyles.Write, _masterDates.Write);
        _masters.HasHiddenShapes = _masterShapes.HasHidden || _shapes.HasHidden;
        Section(xml, "master-styles", writer => _masters.WriteMasterPages(writer, _notes.WriteHandoutMaster));
    }

    private void WriteKeptStyles(XmlWriter xml)
    {
        foreach (OdfStyleElement element in _kept.Styles)
        {
            OdfResourcePreservation.Write(xml, IsCurrent || element.GetAttribute(OdfNamespace.Style, "parent-style-name") is { Length: > 0 } ? element : _kept.AddDefaults(element));
        }
    }

    private void WriteKeptPageLayouts(XmlWriter xml)
    {
        if (IsCurrent)
        {
            foreach (OdfStyleElement element in _kept.PageLayouts)
            {
                OdfResourcePreservation.Write(xml, element);
            }
        }
    }

    private void WriteKeptTables(XmlWriter xml)
    {
        if (IsCurrent)
        {
            foreach (OdfStyleElement element in _kept.TableDefaults.Concat(_kept.CellStyles).Concat(_kept.Templates))
            {
                OdfResourcePreservation.Write(xml, element);
            }
        }
    }

    private bool IsUntouched(SlideBase page)
    {
        return _presentation.OdfSource!.Shapes.IsUntouched(page);
    }

    // Whether the styles of the file still say what the model does.
    private bool IsCurrent => _presentation.OdfSource?.Shapes.IsCurrent == true;

    // The text defaults of the model, where a program would use its own. Those of the file went into the text styles of the masters, so its own default style is as good while these are the same.
    private void WriteDefaults(XmlWriter xml)
    {
        if (IsCurrent && _kept.Default is { } known)
        {
            OdfResourcePreservation.Write(xml, known);
            return;
        }

        if (_isUntouched)
        {
            // A default style would change the look of what the file has.
            return;
        }

        Start(xml, OdfNamespace.Style, "default-style");
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "family", "graphic");
        Start(xml, OdfNamespace.Style, "graphic-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "stroke", "none");
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "fill", "none");
        xml.WriteEndElement();
        Start(xml, OdfNamespace.Style, "paragraph-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "tab-stop-distance", OdfLength.Format(TextDefaults.TabSize));
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "writing-mode", "lr-tb");
        xml.WriteEndElement();
        Start(xml, OdfNamespace.Style, "text-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Fo, "font-size", "18pt");
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteShow(XmlWriter xml)
    {
        var writer = new OdfSettingsWriter(_profile, _scope) { Losses = _losses };
        var names = new List<string>(_slides.Count);
        foreach (Slide slide in _slides)
        {
            names.Add(_pageNames[slide]);
        }

        var shows = new List<OdfCustomShow>();
        if (_presentation.CustomShowsOrNull is { } customShows)
        {
            foreach (CustomShow show in customShows)
            {
                shows.Add(OdfCustomShow.From(show, _slides, names));
            }
        }

        ShowSettings? settings = _presentation.ExistingSlideShow;
        var kept = new List<KeyValuePair<string, string>>();
        foreach (PreservedPayload payload in settings is { HasPreserved: true } ? settings.Preserved : Enumerable.Empty<PreservedPayload>())
        {
            // The mouse, the pen and the like have no place in the model.
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Attribute, Text: { } value } && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Presentation)
            {
                kept.Add(new KeyValuePair<string, string>(payload.LocalName, value));
            }
        }

        _ = writer.WritePresentationSettings(xml, settings, names, shows, kept);
    }

    private void WriteSettings(XmlWriter xml)
    {
        ViewSettings view = _presentation.ViewPropertiesForReading;
        var guides = new List<OdfGuide>();
        if (view.Slide is { } slideView)
        {
            foreach (LayoutGuide guide in slideView.Guides)
            {
                guides.Add(new OdfGuide(guide.Orientation == DrawingGuideOrientation.Vertical, guide.Position));
            }
        }

        var settings = new OdfViewSettings(
            snapToGrid: view.Slide?.SnapToGrid,
            snapToObjectFrame: view.Slide?.SnapToObjects,
            gridSpacing: view.GridSpacing,
            guides: guides.Count > 0 ? guides : null);
        _ = new OdfSettingsWriter(_profile, _scope) { Losses = _losses }.WriteSettings(
            xml, settings, _presentation.PrintForReading, DocSecurityMapper.GetReadOnlyRecommended(_presentation.Properties) ? true : null, OdfSettingsReader.Preserved(_presentation, _scope));
    }

    // The macros and the settings have their own writers; anything else of the document has no place that is known.
    private void ReportKept()
    {
        if (!_presentation.Settings.HasPreserved)
        {
            return;
        }

        foreach (PreservedPayload payload in _presentation.Settings.Preserved)
        {
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Element } && OdfNamespaces.Identify(payload.NamespaceUri) != OdfNamespace.Config)
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, "kept." + payload.LocalName);
            }
        }
    }

    private sealed class OutputFile(string path, string mediaType, IBlobSource? source)
    {
        public string Path { get; } = path;

        public string MediaType { get; } = mediaType;

        public IBlobSource? Source { get; } = source;
    }
}
