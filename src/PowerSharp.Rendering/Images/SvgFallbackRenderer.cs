// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Images;

/// <summary>The raster picture of an SVG image for applications without SVG support (spec 14 section 6.2.5, FR-IMG-092), drawn by the managed backend on a transparent background.</summary>
internal static class SvgFallbackRenderer
{
    private const int MaxSide = 4096;

    /// <summary>Reads an SVG image.</summary>
    /// <param name="data">The bytes, plain or compressed.</param>
    /// <param name="limits">The limits of the presentation or the operation, for compressed data.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The document.</returns>
    internal static SvgDocument Load(ReadOnlyMemory<byte> data, ResourceLimits limits, CancellationToken cancellationToken)
    {
        return Load(data, new SvgInflation(limits), cancellationToken);
    }

    /// <summary>Draws an SVG image at a size in pixels.</summary>
    /// <param name="data">The SVG image.</param>
    /// <param name="pixelWidth">The width, 1 to 4096.</param>
    /// <param name="pixelHeight">The height, 1 to 4096.</param>
    /// <param name="fonts">The fonts of text, or <see langword="null"/> for those of the system.</param>
    /// <param name="decoders">The decoders of the pictures in it.</param>
    /// <param name="limits">The limits of the presentation or the operation, which the image and the compressed images in it share.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>A PNG image.</returns>
    internal static byte[] Render(ReadOnlyMemory<byte> data, int pixelWidth, int pixelHeight, IFontProvider? fonts, ImageDecoderSet decoders, ResourceLimits limits, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelWidth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelWidth, MaxSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelHeight, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelHeight, MaxSide);
        using RasterImage drawn = Draw(data, pixelWidth, pixelHeight, fonts, decoders, limits, cancellationToken);
        using RasterImage straight = PixelConverter.Convert(drawn, PixelFormat.Rgba32);
        using var output = new MemoryStream();
        straight.Encode(output, new PngEncoderOptions(), cancellationToken);
        return output.ToArray();
    }

    /// <summary>Draws an SVG image at a size in pixels, as premultiplied pixels.</summary>
    /// <param name="data">The SVG image.</param>
    /// <param name="pixelWidth">The width.</param>
    /// <param name="pixelHeight">The height.</param>
    /// <param name="fonts">The fonts of text, or <see langword="null"/> for those of the system.</param>
    /// <param name="decoders">The decoders of the pictures in it.</param>
    /// <param name="limits">The limits of the presentation or the operation, which the image and the compressed images in it share.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The picture, which the caller disposes.</returns>
    internal static RasterImage Draw(ReadOnlyMemory<byte> data, int pixelWidth, int pixelHeight, IFontProvider? fonts, ImageDecoderSet decoders, ResourceLimits limits, CancellationToken cancellationToken)
    {
        var inflation = new SvgInflation(limits);
        SvgDocument document = Load(data, inflation, cancellationToken);
        using var blobs = new BlobStore();
        var backend = new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs) with { KeepsStrokeWidths = true });
        VectorImage vector = document.Interpret(new SvgInterpretOptions { Fonts = fonts ?? PowerSharpTextDefaults.FontProvider, Blobs = blobs, Decoders = decoders, Rasterizer = backend, Inflation = inflation }, cancellationToken);
        return backend.Rasterize(vector.Content, new PixelSize(pixelWidth, pixelHeight), cancellationToken);
    }

    private static SvgDocument Load(ReadOnlyMemory<byte> data, SvgInflation inflation, CancellationToken cancellationToken)
    {
        return SvgDocument.Load(data.Span, new SvgLoadOptions { Inflation = inflation }, cancellationToken);
    }
}
