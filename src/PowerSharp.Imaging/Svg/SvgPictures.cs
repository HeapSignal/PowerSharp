// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The pictures of the <c>image</c> elements of one interpretation as resources of display lists (spec 14 section 6.9.1, FR-IMG-518, RR-IMG-012). A raster image goes to the blob store as a
/// PNG file, and an SVG is rendered once, whatever the number of elements and nested documents that show it.
/// </summary>
internal sealed class SvgPictures : IDisposable
{
    private readonly BlobStore _store;
    private readonly DiagnosticsReporter _reporter;
    private readonly Func<SvgRenderOptions> _createOptions;
    private readonly Dictionary<SvgImageContent, ImageResource> _images = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BlobId, ReadOnlyMemory<byte>> _files = [];
    private readonly Dictionary<SvgImageContent, DisplayList> _drawings = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(SvgImageContent Content, float Width, float Height), SvgImageContent> _sized = [];
    private readonly Dictionary<(DisplayListBuilder Builder, SvgImageContent Content), SubListId> _imported = [];

    /// <summary>Initializes the pictures of an interpretation.</summary>
    /// <param name="source">What loads the content of the elements; it is disposed with this object.</param>
    /// <param name="store">The store that receives the raster images.</param>
    /// <param name="reporter">The diagnostics of the interpretation.</param>
    /// <param name="createOptions">Creates the options of a nested document: its text has a source of its own, because a source belongs to one document at a time.</param>
    internal SvgPictures(SvgImageSource source, BlobStore store, DiagnosticsReporter reporter, Func<SvgRenderOptions> createOptions)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(createOptions);
        Source = source;
        _store = store;
        _reporter = reporter;
        _createOptions = createOptions;
    }

    /// <summary>Gets what loads the content of the elements.</summary>
    internal SvgImageSource Source { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Source.Dispose();
    }

    /// <summary>Adds a raster image to the resources of a builder.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="content">The content with the image.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>The image, which fills the unit square.</returns>
    internal ImageId AddImage(DisplayListBuilder builder, SvgImageContent content, CancellationToken ct)
    {
        if (!_images.TryGetValue(content, out ImageResource? resource))
        {
            RasterImage raster = content.Raster!;
            using var stream = new MemoryStream();
            new PngEncoder().Encode(raster, stream, new PngEncoderOptions(), ct);
            BlobId id = _store.Add(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
            resource = ImageResource.CreateRaster(id, ImageFormat.Png, new Size2I(raster.Width, raster.Height));
            _images.Add(content, resource);
            if (!content.JpegFile.IsEmpty)
            {
                _files[id] = content.JpegFile;
            }
        }

        return builder.AddImage(resource);
    }

    /// <summary>Gets the file of a raster image, for a caller that keeps the picture: the JPEG file of the SVG where there is one, else the PNG file in the store.</summary>
    /// <param name="id">The source of an image resource that <see cref="AddImage"/> made.</param>
    /// <returns>The bytes of the file.</returns>
    internal ReadOnlyMemory<byte> GetFile(BlobId id)
    {
        if (_files.TryGetValue(id, out ReadOnlyMemory<byte> file))
        {
            return file;
        }

        using Stream stream = _store.Get(id).OpenRead();
        byte[] png = new byte[checked((int)stream.Length)];
        stream.ReadExactly(png);
        return png;
    }

    /// <summary>Gives a nested SVG that has neither a size nor a <c>viewBox</c> the size of the box that it is shown in.</summary>
    /// <param name="content">The content of an element.</param>
    /// <param name="width">The width of the box of the element in user units.</param>
    /// <param name="height">The height of the box of the element in user units.</param>
    /// <returns>The content with that size, the same one for the same box; any other content unchanged.</returns>
    internal SvgImageContent FitTo(SvgImageContent content, float width, float height)
    {
        if (content.Document is not { } document || !SvgImageElement.IsWithoutSize(document))
        {
            return content;
        }

        if (!_sized.TryGetValue((content, width, height), out SvgImageContent? sized))
        {
            sized = SvgImageContent.FromSvg(document, width, height, content.NestingLevel);
            _sized.Add((content, width, height), sized);
        }

        return sized;
    }

    /// <summary>Adds the drawing of a nested SVG to a builder.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="content">The content with the document.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>The drawing in the pixels of the document, clipped to its viewport.</returns>
    internal SubListId AddDrawing(DisplayListBuilder builder, SvgImageContent content, CancellationToken ct)
    {
        if (!_imported.TryGetValue((builder, content), out SubListId id))
        {
            if (!_drawings.TryGetValue(content, out DisplayList? drawing))
            {
                var page = new DisplayListBuilder(new SizeF((float)content.Width, (float)content.Height), diagnostics: _reporter);
                var tree = new SvgRenderTree(content.Document!, _createOptions() with { Pictures = this, PictureDepth = content.NestingLevel }, _reporter, ct);
                tree.Render(page, content.Width, content.Height);
                drawing = page.Build();
                _drawings.Add(content, drawing);
            }

            id = builder.ImportSubList(drawing);
            _imported.Add((builder, content), id);
        }

        return id;
    }
}
