// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The decoders that pictures are read with: those of the library, and those that an application registers for other raster formats (FR-IMG-386). A set does not change, and any number of
/// threads may use it.
/// </summary>
/// <remarks>
/// There is no registration for the whole process, so that two parts of a program cannot disturb each other. Create one set at start-up and load presentations with it
/// (<c>LoadOptions.ImageDecoders</c>), or set <c>Presentation.ImageDecoders</c>; for a picture without a presentation there is <see cref="DecodeOptions.Decoders"/>.
/// </remarks>
public sealed class ImageDecoderSet : IImageDecoders
{
    private ImageDecoderSet(ImageCodecTable table)
    {
        Table = table;
    }

    /// <summary>Initializes a set with the decoders of the library and others.</summary>
    /// <param name="decoders">The other decoders, one for each format.</param>
    /// <exception cref="ArgumentNullException"><paramref name="decoders"/> or one of them is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two decoders have the same format, or a decoder has one that the library decodes, that holds no raster image, or that is not defined.</exception>
    public ImageDecoderSet(params IReadOnlyList<ICustomImageDecoder> decoders)
    {
        ArgumentNullException.ThrowIfNull(decoders);
        ImageCodecTable table = ImageCodecTable.Default;
        var identity = new StringBuilder();
        foreach (ICustomImageDecoder decoder in decoders)
        {
            ArgumentNullException.ThrowIfNull(decoder, nameof(decoders));
            var adapter = new CustomDecoderAdapter(decoder);
            if (!IsRaster(adapter.Format))
            {
                throw new ArgumentException("A decoder must name a raster format.", nameof(decoders));
            }

            if (ImageCodecTable.Default.GetDecoder(adapter.Format) is not null)
            {
                throw new ArgumentException("The library decodes the " + adapter.Format + " format itself.", nameof(decoders));
            }

            if (table.GetDecoder(adapter.Format) is not null)
            {
                throw new ArgumentException("Two decoders are for the " + adapter.Format + " format.", nameof(decoders));
            }

            table = table.With(adapter);
            identity.Append(adapter.Format).Append('=').Append(decoder.GetType().AssemblyQualifiedName).Append(';');
        }

        Table = table;
        Identity = identity.ToString();
    }

    /// <summary>Gets the set with the decoders of the library alone.</summary>
    public static ImageDecoderSet Default => LazyInitializer.EnsureInitialized(ref field, static () => new ImageDecoderSet(ImageCodecTable.Default));

    internal ImageCodecTable Table { get; }

    /// <summary>Gets a text that names the registered decoders, for the keys of caches; empty without one.</summary>
    internal string Identity { get; } = string.Empty;

    /// <summary>Gets the set that options carry.</summary>
    /// <exception cref="ArgumentException">The options carry something else.</exception>
    internal static ImageDecoderSet Of(IImageDecoders? decoders)
    {
        return decoders switch
        {
            null => Default,
            ImageDecoderSet set => set,
            _ => throw new ArgumentException("The decoders of pictures have to be an ImageDecoderSet.", nameof(decoders)),
        };
    }

    /// <summary>Tells whether the set decodes a format into a <see cref="RasterImage"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> when the library or a registered decoder reads the format.</returns>
    public bool CanDecode(ImageFormat format)
    {
        return Table.GetDecoder(format) is not null;
    }

    /// <summary>Tells whether pictures of a format consist of pixels.</summary>
    internal static bool IsRaster(ImageFormat format)
    {
        return Enum.IsDefined(format) && format is not (ImageFormat.Unknown or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg or ImageFormat.Pict);
    }
}
