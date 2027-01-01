// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>Renders a PNG for an SVG picture at save time; it gives <see langword="null"/> when it cannot (spec 23 FR-ODP-384).</summary>
/// <param name="svg">The SVG content.</param>
/// <returns>The PNG, or <see langword="null"/>.</returns>
internal delegate IBlobSource? OdfSvgRasterizer(IBlobSource svg);

/// <summary>Renders the replacement image of an OLE object at save time; it gives <see langword="null"/> when it cannot (spec 23 FR-ODP-385).</summary>
/// <param name="source">The object.</param>
/// <returns>The PNG, or <see langword="null"/>.</returns>
internal delegate IBlobSource? OdfOleReplacementRenderer(OdfOleSource source);

/// <summary>Renders the thumbnail of the presentation at save time (spec 23 FR-ODP-391).</summary>
/// <param name="maxLongEdge">The most pixels that the long edge of the PNG may have.</param>
/// <returns>The PNG, or <see langword="null"/> when no thumbnail can be rendered.</returns>
internal delegate IBlobSource? OdfThumbnailRenderer(int maxLongEdge);

/// <summary>
/// The rendering services that a save may use (spec 23 FR-ODP-384, FR-ODP-385, FR-ODP-391). The layout services of the library are not defined yet, so the
/// writer asks for what it needs through these members; a member that is <see langword="null"/> is a service that does not exist.
/// </summary>
internal sealed class OdfRenderingServices
{
    /// <summary>Gets the services of a save that has none.</summary>
    public static OdfRenderingServices None { get; } = new();

    /// <summary>Gets the renderer of the PNG fallback of an SVG picture, or <see langword="null"/>.</summary>
    public OdfSvgRasterizer? RasterizeSvg { get; init; }

    /// <summary>Gets the renderer of the replacement image of an OLE object, or <see langword="null"/>.</summary>
    public OdfOleReplacementRenderer? RenderOleReplacement { get; init; }

    /// <summary>Gets the renderer of the thumbnail of the presentation, or <see langword="null"/> (the thumbnail service).</summary>
    public OdfThumbnailRenderer? RenderThumbnail { get; init; }
}

/// <summary>A picture to write (spec 23 FR-ODP-384).</summary>
/// <param name="image">The image file: PNG, JPEG, GIF, BMP, TIFF, WebP, EMF, WMF or SVG.</param>
/// <param name="rasterFallback">For an SVG picture, the raster image that the model keeps as its fallback, or <see langword="null"/> to render one at save time.</param>
internal sealed class OdfPictureSource(IBlobSource image, IBlobSource? rasterFallback = null)
{
    public IBlobSource Image { get; } = image;

    public IBlobSource? RasterFallback { get; } = rasterFallback;
}

/// <summary>An audio or video file to write (spec 23 FR-ODP-384, FR-ODP-408).</summary>
/// <param name="content">The media file, or <see langword="null"/> for one that the document only links to.</param>
/// <param name="extension">The extension of the file without a dot, for example <c>mp4</c>; it names the file in the package and tells its media type.</param>
/// <param name="poster">The image that the media shows before it plays, or <see langword="null"/>.</param>
/// <param name="loop">Whether the media plays in a loop.</param>
/// <param name="mute">Whether the sound is off.</param>
/// <param name="volumeDecibel">The volume change in decibels, or <see langword="null"/> for none.</param>
/// <param name="hasBookmarks">Whether the model has bookmarks in the media, which ODF cannot hold (PS2350).</param>
/// <param name="hasTrim">Whether the model trims the media, which ODF cannot hold (PS2350).</param>
/// <param name="hasFade">Whether the model fades the media in or out, which ODF cannot hold (PS2350).</param>
internal sealed class OdfMediaSource(
    IBlobSource? content,
    string extension,
    IBlobSource? poster = null,
    bool loop = false,
    bool mute = false,
    double? volumeDecibel = null,
    bool hasBookmarks = false,
    bool hasTrim = false,
    bool hasFade = false)
{
    public IBlobSource? Content { get; } = content;

    public string Extension { get; } = extension;

    public IBlobSource? Poster { get; } = poster;

    public bool Loop { get; } = loop;

    public bool Mute { get; } = mute;

    public double? VolumeDecibel { get; } = volumeDecibel;

    public bool HasBookmarks { get; } = hasBookmarks;

    public bool HasTrim { get; } = hasTrim;

    public bool HasFade { get; } = hasFade;
}

/// <summary>What the content of an OLE object is.</summary>
internal enum OdfOleContent
{
    /// <summary>A compound file (MS-CFB), written as it is.</summary>
    CompoundFile = 0,

    /// <summary>An OOXML package (a document, workbook or presentation in a ZIP file), wrapped in a compound file as FR-PPT-330 describes before it is written.</summary>
    OoxmlPackage,
}

/// <summary>An OLE object to write (spec 23 FR-ODP-385).</summary>
/// <param name="content">The compound file, or the OOXML package.</param>
/// <param name="kind">What <paramref name="content"/> is.</param>
/// <param name="replacement">The image that stands in for the object (PNG, SVG, EMF or WMF), or <see langword="null"/> to render one at save time.</param>
/// <param name="progId">The programmatic identifier, for example <c>Excel.Sheet.12</c>; the wrapper of an OOXML package names it.</param>
/// <param name="userType">The name that the user sees for the kind of object, for the wrapper of an OOXML package; the ProgID is used when it is <see langword="null"/>.</param>
/// <param name="classId">The class identifier of the object, for the wrapper of an OOXML package.</param>
internal sealed class OdfOleSource(
    IBlobSource content,
    OdfOleContent kind = OdfOleContent.CompoundFile,
    IBlobSource? replacement = null,
    string? progId = null,
    string? userType = null,
    Guid classId = default)
{
    public IBlobSource Content { get; } = content;

    public OdfOleContent Kind { get; } = kind;

    public IBlobSource? Replacement { get; } = replacement;

    public string? ProgId { get; } = progId;

    public string? UserType { get; } = userType;

    public Guid ClassId { get; } = classId;
}

/// <summary>A file of a document that is written into another.</summary>
/// <param name="path">The path in the inner document.</param>
/// <param name="mediaType">The media type.</param>
/// <param name="content">The content, or <see langword="null"/> for a folder.</param>
internal sealed class OdfObjectFile(string path, string mediaType, IBlobSource? content)
{
    public string Path { get; } = path;

    public string MediaType { get; } = mediaType;

    public IBlobSource? Content { get; } = content;
}

/// <summary>
/// Writes the binary content of a presentation and the elements that refer to it (spec 23 FR-ODP-384, FR-ODP-385, FR-ODP-391, FR-ODP-408): pictures,
/// audio and video, OLE objects with their replacement images, the sounds of click actions and the thumbnail.
/// </summary>
/// <remarks>
/// <para>
/// <b>Files.</b> A picture is written to <c>Pictures/&lt;hash&gt;.&lt;extension&gt;</c>, a medium to <c>Media/&lt;hash&gt;.&lt;extension&gt;</c>, an OLE object to
/// <c>Object &lt;n&gt;</c> with its replacement image in <c>ObjectReplacements/Object &lt;n&gt;</c> (numbered from 1 in the order of the calls), and the thumbnail
/// to <c>Thumbnails/thumbnail.png</c> (<see cref="OdfPackageNames"/>). A file is added to the package when it is first used, through the callback that the
/// caller gives (the package writer and the flat writer both take a path, a media type and a content), so equal content is one file and the files are
/// there before the parts are written. A clash of two contents on the first 16 digits of their hash gives the later one a longer name.
/// </para>
/// <para>
/// <b>Pictures.</b> <see cref="WritePicture"/> writes <c>draw:image</c> children of the <c>draw:frame</c> that the caller has started. An SVG picture is
/// followed by a PNG fallback image in the same frame (an ODF consumer uses the first image that it can show) when
/// <see cref="OdpSaveOptions.WriteSvgRasterFallback"/> is set: the fallback that the model keeps, or the one that the rasterizer of the rendering
/// services renders; without either the SVG is written alone and PS2325 reported.
/// </para>
/// <para>
/// <b>Media.</b> <see cref="WriteMedia"/> writes <c>draw:plugin</c> with the parameters Loop, Mute and VolumeDB, and the poster as <c>draw:image</c>.
/// Bookmarks, trimming and fades have no form in ODF and are dropped with PS2350.
/// </para>
/// <para>
/// <b>OLE.</b> <see cref="WriteOle"/> writes <c>draw:object-ole</c> and, when <see cref="OdpSaveOptions.WriteObjectReplacements"/> is set, the replacement
/// image as <c>draw:image</c>: the one that the model keeps or the one that the replacement renderer makes (PS2325 when there is neither). An OOXML package
/// is wrapped first: a compound file whose root has the class identifier of the object, the <c>\u0001CompObj</c> stream (MS-OLEDS 2.3.7: the header with
/// the class identifier, the user type, no clipboard format, the ProgID, and the same strings in Unicode) and the <c>Package</c> stream that holds the
/// package.
/// </para>
/// <para>
/// <b>Thumbnail.</b> <see cref="AddThumbnail"/> asks the thumbnail renderer for a PNG of at most 256 pixels on the long edge and checks the PNG header: an
/// image that is not a PNG, or is larger, is not written (PS2325) because the writer cannot scale it.
/// </para>
/// <para>The writer is for one save and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfMediaWriter
{
    /// <summary>The most pixels on the long edge of the thumbnail (FR-ODP-391).</summary>
    public const int MaxThumbnailEdge = 256;

    private const string OleMediaType = "application/vnd.sun.star.oleobject";
    internal const string ChartMediaType = "application/vnd.oasis.opendocument.chart";
    private const string FormulaMediaType = "application/vnd.oasis.opendocument.formula";
    private const string MediaMimeType = "application/vnd.sun.star.media";
    private const int PrefixLength = 512;
    private const uint UnicodeMarker = 0x71B239F4;
    private const int PngHeaderLength = 24;

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly OdpSaveOptions _options;
    private readonly Action<string, string, IBlobSource> _addFile;
    private readonly OdfRenderingServices _services;
    private readonly OperationScope _scope;
    private readonly Dictionary<string, BlobId> _paths = new(StringComparer.Ordinal);
    private int _objects;
    private bool _thumbnailAsked;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="options">The options of the save: <see cref="OdpSaveOptions.WriteSvgRasterFallback"/>, <see cref="OdpSaveOptions.WriteObjectReplacements"/> and <see cref="OdpSaveOptions.WriteThumbnail"/>.</param>
    /// <param name="addFile">Adds a file to the package or the flat document: the path, the media type (empty when it is not known) and the content.</param>
    /// <param name="services">The rendering services, or <see langword="null"/> for none.</param>
    /// <param name="scope">The operation scope: the limits, the diagnostics and the cancellation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/>, <paramref name="addFile"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfMediaWriter(OdpSaveOptions options, Action<string, string, IBlobSource> addFile, OdfRenderingServices? services, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(addFile);
        ArgumentNullException.ThrowIfNull(scope);
        _options = options;
        _addFile = addFile;
        _services = services ?? OdfRenderingServices.None;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Gets what adds a directory with a media type to the package, or <see langword="null"/> for a flat document, which holds a formula in the element itself.</summary>
    internal Action<string, string>? AddDirectory { get; init; }

    /// <summary>Gets what adds the folder of a chart, in a package and in a flat document, which writes the folder in place.</summary>
    internal Action<string, string>? AddObjectDirectory { get; init; }

    /// <summary>Gets the number of OLE objects that were written.</summary>
    public int ObjectCount => _objects;

    /// <summary>Adds a picture file to the package.</summary>
    /// <param name="image">The image file.</param>
    /// <returns>Its path in the package, for example <c>Pictures/0123456789abcdef.png</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public string AddPicture(IBlobSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] prefix = ReadPrefix(image, PrefixLength);
        BlobId id = Hash(image);
        string path = Place(id, digits => OdfPackageNames.PicturePath(id, prefix, digits));
        string extension = FlatOdfResourceNames.PictureExtension(prefix);
        Register(path, id, PictureMediaType(extension), image);
        return path;
    }

    /// <summary>Writes the images of a picture as children of the frame that the caller has started (FR-ODP-384).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="picture">The picture.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void WritePicture(XmlWriter writer, OdfPictureSource picture)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(picture.Image);
        _scope.Cancellation.ThrowIfCancellationRequested();
        string path = AddPicture(picture.Image);
        string? fallback = null;
        if (path.EndsWith(".svg", StringComparison.Ordinal) && _options.WriteSvgRasterFallback)
        {
            IBlobSource? raster = picture.RasterFallback ?? _services.RasterizeSvg?.Invoke(picture.Image);
            if (raster is null)
            {
                Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.picture.svgFallback");
            }
            else
            {
                fallback = AddPicture(raster);
            }
        }

        WriteImage(writer, path);
        if (fallback is not null)
        {
            WriteImage(writer, fallback);
        }
    }

    /// <summary>Writes an audio or video file as <c>draw:plugin</c> and its poster, as children of the frame that the caller has started (FR-ODP-384, FR-ODP-408).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="media">The medium.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The extension is empty or has a character other than a letter or digit.</exception>
    public void WriteMedia(XmlWriter writer, OdfMediaSource media)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(media.Content);
        ArgumentNullException.ThrowIfNull(media.Extension);
        _scope.Cancellation.ThrowIfCancellationRequested();
        string extension = media.Extension.TrimStart('.').ToLowerInvariant();
        BlobId id = Hash(media.Content);
        string path = Place(id, digits => OdfPackageNames.MediaPath(id, extension, digits));
        Register(path, id, MediaType(extension), media.Content);
        WritePlugin(writer, path, media, isSound: false);
    }

    /// <summary>Writes audio or video that is outside the document as <c>draw:plugin</c> and its poster, as children of the frame that the caller has started (FR-ODP-384).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="address">The address of the file, as the document names it.</param>
    /// <param name="media">How it plays, without content.</param>
    /// <param name="isSound">Whether the marker <c>ps:media-kind</c> says that it is a sound.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void WriteLinkedMedia(XmlWriter writer, string address, OdfMediaSource media, bool isSound)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(media);
        _scope.Cancellation.ThrowIfCancellationRequested();
        WritePlugin(writer, address, media, isSound);
    }

    private void WritePlugin(XmlWriter writer, string address, OdfMediaSource media, bool isSound)
    {
        if (media.HasBookmarks || media.HasTrim || media.HasFade)
        {
            Losses.Report(DiagnosticDescriptors.MediaOptionsDropped, "odf.media.options");
        }

        MasterPageWriter.Start(writer, OdfNamespace.Draw, "plugin");
        WriteLink(writer, address);
        MasterPageWriter.Attribute(writer, OdfNamespace.Draw, "mime-type", MediaMimeType);
        if (isSound)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.PowerSharp, "media-kind", "audio");
        }

        WriteParameter(writer, "Loop", media.Loop ? "true" : "false");
        WriteParameter(writer, "Mute", media.Mute ? "true" : "false");
        if (media.VolumeDecibel is { } volume && double.IsFinite(volume))
        {
            WriteParameter(writer, "VolumeDB", Decimal(volume));
        }

        writer.WriteEndElement();
        if (media.Poster is { } poster)
        {
            WriteImage(writer, AddPicture(poster));
        }
    }

    /// <summary>Adds the sound of a click action to the package.</summary>
    /// <param name="sound">The sound.</param>
    /// <returns>Its path in the package, <c>Media/&lt;hash&gt;.wav</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sound"/> is <see langword="null"/>.</exception>
    public string AddSound(HyperlinkSound sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        var content = new BytesSource(sound.Data.ToArray());
        BlobId id = Hash(content);
        string path = Place(id, digits => OdfPackageNames.MediaPath(id, "wav", digits));
        Register(path, id, "audio/wav", content);
        return path;
    }

    /// <summary>Writes an OLE object and its replacement image as children of the frame that the caller has started (FR-ODP-385).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="ole">The object.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The object is larger than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    public void WriteOle(XmlWriter writer, OdfOleSource ole)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(ole);
        ArgumentNullException.ThrowIfNull(ole.Content);
        _scope.Cancellation.ThrowIfCancellationRequested();
        int number = ++_objects;
        IBlobSource content = ole.Kind == OdfOleContent.OoxmlPackage ? Wrap(ole) : ole.Content;
        string objectPath = FlatOdfResourceNames.ObjectPath(number);
        _addFile(objectPath, OleMediaType, content);
        MasterPageWriter.Start(writer, OdfNamespace.Draw, "object-ole");
        WriteLink(writer, FlatOdfResourceNames.ObjectLink(objectPath));
        writer.WriteEndElement();
        if (_options.WriteObjectReplacements)
        {
            WriteReplacement(writer, number, ole.Replacement ?? _services.RenderOleReplacement?.Invoke(ole));
        }
    }

    /// <summary>Writes an OLE object whose data is a file outside of the document, with its replacement image, as children of the frame that the caller has started (ODF 1.4 <c>draw:object</c>, <c>draw:object-ole</c>).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <param name="isOpenDocument">Whether the file is an OpenDocument file, which <c>draw:object</c> names; <c>draw:object-ole</c> names the others.</param>
    /// <param name="replacement">The picture of the object, or <see langword="null"/>.</param>
    public void WriteLinkedObject(XmlWriter writer, string href, bool isOpenDocument, IBlobSource? replacement)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(href);
        _scope.Cancellation.ThrowIfCancellationRequested();
        MasterPageWriter.Start(writer, OdfNamespace.Draw, isOpenDocument ? "object" : "object-ole");
        WriteLink(writer, href);
        writer.WriteEndElement();
        if (_options.WriteObjectReplacements)
        {
            WriteReplacement(writer, ++_objects, replacement);
        }
    }

    private void WriteReplacement(XmlWriter writer, int number, IBlobSource? replacement)
    {
        if (replacement is null)
        {
            Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.ole.replacement");
            return;
        }

        string replacementPath = OdfPackageNames.ObjectReplacementPath(number);
        string extension = FlatOdfResourceNames.PictureExtension(ReadPrefix(replacement, PrefixLength));
        _addFile(replacementPath, PictureMediaType(extension), replacement);
        WriteImage(writer, FlatOdfResourceNames.ObjectLink(replacementPath));
    }

    /// <summary>Writes a formula as a MathML document, as a child of the frame that the caller has started (FR-ODP-407).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="content">The formula.</param>
    /// <returns><see langword="true"/> when MathML says all of it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool WriteFormula(XmlWriter writer, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(content);
        _scope.Cancellation.ThrowIfCancellationRequested();
        var warnings = new List<MathMLWarning>();
        MasterPageWriter.Start(writer, OdfNamespace.Draw, "object");
        if (AddDirectory is { } addDirectory)
        {
            string path = FlatOdfResourceNames.ObjectPath(++_objects);
            string mathml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + MathMLWriter.Write(content, warnings);
            addDirectory(path + "/", FormulaMediaType);
            _addFile(path + "/content.xml", "text/xml", new BytesSource(Encoding.UTF8.GetBytes(mathml)));
            WriteLink(writer, FlatOdfResourceNames.ObjectLink(path));
        }
        else
        {
            MathMLWriter.Write(content, writer, warnings);
        }

        writer.WriteEndElement();
        return warnings.Count == 0;
    }

    /// <summary>Writes a chart document and its replacement image, as children of the frame that the caller has started (FR-ODP-383).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="files">The files of the document, with paths in it. A path that ends with a slash is the folder of a document inside.</param>
    /// <param name="replacement">The picture of the chart, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="replacement"/> is <see langword="null"/>.</exception>
    public void WriteChart(XmlWriter writer, IReadOnlyList<OdfObjectFile> files, IBlobSource? replacement)
    {
        WriteDocument(writer, ChartMediaType, files, replacement, "chart.replacement", "omitted: there is no picture of the chart");
    }

    /// <summary>Writes an embedded OpenDocument file and its replacement image, as children of the frame that the caller has started (FR-ODP-255).</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="document">The document.</param>
    /// <param name="replacement">The picture of the document, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="replacement"/> is <see langword="null"/>.</exception>
    public void WriteEmbedded(XmlWriter writer, OdfEmbeddedDocument document, IBlobSource? replacement)
    {
        ArgumentNullException.ThrowIfNull(document);
        WriteDocument(writer, document.MediaType, document.Files, replacement, "object.replacement", "omitted: there is no picture of the object");
    }

    /// <summary>Writes the pictures, the medium or the object of a frame that has not changed, as children of the frame that the caller has started.</summary>
    /// <param name="writer">The writer, inside the <c>draw:frame</c>.</param>
    /// <param name="content">What the frame had in the file that was read.</param>
    /// <param name="find">Finds a file of the presentation.</param>
    /// <param name="isFlat">Whether the document is one XML file, whose links have another base.</param>
    /// <param name="mediaType">The media type of the document inside of the package that the frame shows, if any.</param>
    /// <param name="files">The files of that document.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void WriteContent(XmlWriter writer, OdfSourceContent content, Func<BlobId, IBlobSource> find, bool isFlat, string mediaType = "", IReadOnlyList<OdfObjectFile>? files = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(find);
        _scope.Cancellation.ThrowIfCancellationRequested();
        int number = 0;
        foreach (OdfStyleElement element in content.Elements)
        {
            string path = OdfSourceContent.ReferenceOf(element)!;
            if (content.Links.TryGetValue(path, out Uri? link))
            {
                path = OdfDocumentContent.GetReference(link, isFlat);
            }
            else if (!content.Files.TryGetValue(path, out OdfSourceFile? file))
            {
                path = FlatOdfResourceNames.ObjectLink(AddDocument(mediaType, files ?? [], out number));
            }
            else if (element.LocalName is "object" or "object-ole")
            {
                number = ++_objects;
                path = FlatOdfResourceNames.ObjectPath(number);
                _addFile(path, file.MediaType.Length > 0 ? file.MediaType : OleMediaType, find(file.Id));
                path = FlatOdfResourceNames.ObjectLink(path);
            }
            else if (element.LocalName == "image" && number > 0)
            {
                path = OdfPackageNames.ObjectReplacementPath(number);
                _addFile(path, file.MediaType, find(file.Id));
                path = FlatOdfResourceNames.ObjectLink(path);
            }
            else
            {
                path = AddFile(file, find(file.Id), isPicture: element.LocalName == "image");
            }

            OdfResourcePreservation.Write(writer, OdfSourceContent.Refer(element, path));
        }
    }

    // A file keeps its extension where its first bytes do not say what it is: the metafiles that LibreOffice puts beside tables.
    private string AddFile(OdfSourceFile file, IBlobSource source, bool isPicture)
    {
        string extension = Path.GetExtension(file.Path).TrimStart('.').ToLowerInvariant();
        if (isPicture && (PictureMediaType(FlatOdfResourceNames.PictureExtension(ReadPrefix(source, PrefixLength))).Length > 0 || extension.Length is 0 or > 5 || !extension.All(char.IsAsciiLetterOrDigit)))
        {
            return AddPicture(source);
        }

        string path = Place(file.Id, digits => isPicture ? Path.ChangeExtension(OdfPackageNames.PicturePath(file.Id, [], digits), extension) : OdfPackageNames.MediaPath(file.Id, extension, digits));
        Register(path, file.Id, file.MediaType.Length > 0 ? file.MediaType : isPicture ? string.Empty : MediaType(extension), source);
        return path;
    }

    private string AddDocument(string mediaType, IReadOnlyList<OdfObjectFile> files, out int number)
    {
        number = ++_objects;
        string path = FlatOdfResourceNames.ObjectPath(number);
        AddObjectDirectory?.Invoke(path + "/", mediaType);
        foreach (OdfObjectFile file in files)
        {
            if (file.Content is { } content)
            {
                _addFile(path + "/" + file.Path, file.MediaType, content);
            }
            else
            {
                AddObjectDirectory?.Invoke(path + "/" + file.Path, file.MediaType);
            }
        }

        return path;
    }

    private void WriteDocument(XmlWriter writer, string mediaType, IReadOnlyList<OdfObjectFile> files, IBlobSource? replacement, string feature, string loss)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(files);
        _scope.Cancellation.ThrowIfCancellationRequested();
        string path = AddDocument(mediaType, files, out int number);
        MasterPageWriter.Start(writer, OdfNamespace.Draw, "object");
        WriteLink(writer, FlatOdfResourceNames.ObjectLink(path));
        writer.WriteEndElement();
        if (!_options.WriteObjectReplacements)
        {
            return;
        }

        if (replacement is null)
        {
            Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, ConversionLossKind.Dropped, LossSeverity.Minor, feature, loss);
            return;
        }

        string replacementPath = OdfPackageNames.ObjectReplacementPath(number);
        string extension = FlatOdfResourceNames.PictureExtension(ReadPrefix(replacement, PrefixLength));
        _addFile(replacementPath, PictureMediaType(extension), replacement);
        WriteImage(writer, FlatOdfResourceNames.ObjectLink(replacementPath));
    }

    /// <summary>Asks for the thumbnail and adds it to the package as <c>Thumbnails/thumbnail.png</c> (FR-ODP-391).</summary>
    /// <returns><see langword="true"/> when the thumbnail was added; <see langword="false"/> when the options do not ask for it, there is no thumbnail service, or the image is not a PNG of at most 256 pixels on the long edge (PS2325).</returns>
    public bool AddThumbnail()
    {
        if (!_options.WriteThumbnail || _services.RenderThumbnail is null || _thumbnailAsked)
        {
            return false;
        }

        _thumbnailAsked = true;
        _scope.Cancellation.ThrowIfCancellationRequested();
        IBlobSource? png = _services.RenderThumbnail(MaxThumbnailEdge);
        if (png is null)
        {
            return false;
        }

        if (!TryReadPngSize(ReadPrefix(png, PngHeaderLength), out int width, out int height) || Math.Max(width, height) > MaxThumbnailEdge)
        {
            Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.thumbnail");
            return false;
        }

        _addFile(OdfResourceRegistry.ThumbnailPath, "image/png", png);
        return true;
    }

    /// <summary>Reads the size of a PNG from its signature and its header chunk.</summary>
    /// <param name="header">The first bytes of the file.</param>
    /// <param name="width">The width in pixels, when the method returns <see langword="true"/>.</param>
    /// <param name="height">The height in pixels, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a PNG whose header chunk is in the first 24 bytes and has a positive width and height.</returns>
    internal static bool TryReadPngSize(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (header.Length < PngHeaderLength || !header.StartsWith(s_pngSignature) || !header[12..16].SequenceEqual("IHDR"u8))
        {
            return false;
        }

        uint w = BinaryPrimitives.ReadUInt32BigEndian(header[16..20]);
        uint h = BinaryPrimitives.ReadUInt32BigEndian(header[20..24]);
        if (w is 0 or > int.MaxValue || h is 0 or > int.MaxValue)
        {
            return false;
        }

        width = (int)w;
        height = (int)h;
        return true;
    }

    /// <summary>
    /// Makes the <c>\u0001CompObj</c> stream of a compound file that wraps an OOXML package (MS-OLEDS 2.3.7): the header with the class identifier, the
    /// user type, no clipboard format, the ProgID as the reserved string, then the Unicode marker and the user type, no clipboard format and ProgID
    /// in UTF-16.
    /// </summary>
    /// <param name="classId">The class identifier of the object.</param>
    /// <param name="userType">The user type.</param>
    /// <param name="progId">The ProgID.</param>
    /// <returns>The bytes of the stream.</returns>
    internal static byte[] BuildCompObj(Guid classId, string userType, string progId)
    {
        using var stream = new MemoryStream();
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, 0xFFFE0001);
        stream.Write(number);
        BinaryPrimitives.WriteUInt32LittleEndian(number, 0x00000A03);
        stream.Write(number);
        BinaryPrimitives.WriteUInt32LittleEndian(number, 0xFFFFFFFF);
        stream.Write(number);
        stream.Write(classId.ToByteArray());
        WriteAnsi(stream, userType);
        BinaryPrimitives.WriteUInt32LittleEndian(number, 0);
        stream.Write(number);
        WriteAnsi(stream, progId);
        BinaryPrimitives.WriteUInt32LittleEndian(number, UnicodeMarker);
        stream.Write(number);
        WriteUnicode(stream, userType);
        BinaryPrimitives.WriteUInt32LittleEndian(number, 0);
        stream.Write(number);
        WriteUnicode(stream, progId);
        return stream.ToArray();
    }

    private static void WriteAnsi(MemoryStream stream, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)(bytes.Length + 1));
        stream.Write(length);
        stream.Write(bytes);
        stream.WriteByte(0);
    }

    private static void WriteUnicode(MemoryStream stream, string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)((bytes.Length / 2) + 1));
        stream.Write(length);
        stream.Write(bytes);
        stream.WriteByte(0);
        stream.WriteByte(0);
    }

    private BytesSource Wrap(OdfOleSource ole)
    {
        OdpLimits.Require(_scope.Diagnostics, LimitIds.MaxCfbStreamBytes, _scope.Limits.MaxCfbStreamBytes, ole.Content.Length);
        string progId = ole.ProgId ?? string.Empty;
        using var file = CompoundFile.Create();
        file.Root.ClassId = ole.ClassId;
        file.Root.AddStream("\u0001CompObj").SetContent(BuildCompObj(ole.ClassId, ole.UserType ?? progId, progId));
        file.Root.AddStream("Package").SetContent(ole.Content);
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), _scope);
        return new BytesSource(output.ToArray());
    }

    private static void WriteImage(XmlWriter writer, string path)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Draw, "image");
        WriteLink(writer, path);
        writer.WriteEndElement();
    }

    private static void WriteLink(XmlWriter writer, string href)
    {
        MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "href", href);
        MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "type", "simple");
        MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "show", "embed");
        MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "actuate", "onLoad");
    }

    private static void WriteParameter(XmlWriter writer, string name, string value)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Draw, "param");
        MasterPageWriter.Attribute(writer, OdfNamespace.Draw, "name", name);
        MasterPageWriter.Attribute(writer, OdfNamespace.Draw, "value", value);
        writer.WriteEndElement();
    }

    private static string Decimal(double value)
    {
        return value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static BlobId Hash(IBlobSource source)
    {
        if (source.TryGetId(out BlobId id))
        {
            return id;
        }

        using Stream stream = source.OpenRead();
        return BlobId.Compute(stream);
    }

    // The path of a content: the first 16 digits of its hash, and more of them while another content has the path.
    private string Place(BlobId id, Func<int, string> name)
    {
        string path = string.Empty;
        for (int digits = OdfPackageNames.HashDigits; digits <= BlobId.HexLength; digits += 4)
        {
            path = name(digits);
            if (!_paths.TryGetValue(path, out BlobId known) || known == id)
            {
                break;
            }
        }

        return path;
    }

    private void Register(string path, BlobId id, string mediaType, IBlobSource source)
    {
        if (_paths.TryAdd(path, id))
        {
            _addFile(path, mediaType, source);
        }
    }

    private static byte[] ReadPrefix(IBlobSource source, int length)
    {
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return memory.Span[..Math.Min(length, memory.Length)].ToArray();
        }

        using Stream stream = source.OpenRead();
        byte[] buffer = new byte[length];
        int total = 0;
        while (total < length)
        {
            int read = stream.Read(buffer, total, length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total == length ? buffer : buffer[..total];
    }

    /// <summary>Gives the media type of a picture.</summary>
    /// <param name="extension">The extension of the format, without a dot.</param>
    /// <returns>The media type; empty for a format that is not known.</returns>
    internal static string PictureMediaType(string extension)
    {
        return extension switch
        {
            "png" => "image/png",
            "jpg" => "image/jpeg",
            "gif" => "image/gif",
            "bmp" => "image/bmp",
            "tif" => "image/tiff",
            "webp" => "image/webp",
            "emf" => "image/x-emf",
            "wmf" => "image/x-wmf",
            "svg" => "image/svg+xml",
            _ => string.Empty,
        };
    }

    private static string MediaType(string extension)
    {
        return extension switch
        {
            "mp3" => "audio/mpeg",
            "wav" => "audio/wav",
            "ogg" or "oga" => "audio/ogg",
            "flac" => "audio/flac",
            "m4a" => "audio/mp4",
            "mp4" or "m4v" => "video/mp4",
            "mpg" or "mpeg" => "video/mpeg",
            "ogv" => "video/ogg",
            "webm" => "video/webm",
            "mov" => "video/quicktime",
            "avi" => "video/x-msvideo",
            _ => string.Empty,
        };
    }

    internal sealed class BytesSource : IBlobSource
    {
        private readonly byte[] _bytes;

        public BytesSource(byte[] bytes)
        {
            _bytes = bytes;
        }

        public long Length => _bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(_bytes, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = _bytes;
            return true;
        }
    }
}
