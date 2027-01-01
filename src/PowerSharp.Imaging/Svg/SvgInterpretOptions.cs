// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Svg;

/// <summary>The options of <see cref="SvgDocument.Interpret"/> (spec 14 section 3.5).</summary>
public sealed record SvgInterpretOptions
{
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>Gets the fonts of text, or <see langword="null"/>: text is then not drawn.</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets the languages that <c>systemLanguage</c> is tested against (FR-IMG-519), or <see langword="null"/> for English.</summary>
    public IReadOnlyList<string>? SystemLanguages { get; init; }

    /// <summary>Gets the limits of the interpretation. The default is <see cref="ImageLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>Gets the decoders of the pictures in the document. The default is <see cref="ImageDecoderSet.Default"/>, the decoders of the library.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageDecoderSet Decoders
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Decoders));
    } = ImageDecoderSet.Default;

    /// <summary>
    /// Gets the store that receives the pictures of <c>image</c> elements and the results of filters, or <see langword="null"/>: such elements are then not drawn, and such filters are left out.
    /// Whoever draws the content decodes the pictures from it. Only pictures that are in the file are drawn; external references are reported as PS1412 (FR-IMG-518).
    /// </summary>
    public BlobStore? Blobs { get; init; }

    /// <summary>
    /// Gets what draws the content of a filter that needs pixels (FR-IMG-520), or <see langword="null"/>: only filters that are effects of a display list are then applied, and the others are left out
    /// with PS1410. It needs <see cref="Blobs"/>, and has to decode the pictures of that store.
    /// </summary>
    public IDisplayListRasterizer? Rasterizer { get; init; }

    /// <summary>Gets the sink of the diagnostics (PS1410, PS1411, PS1412 and PS1416), or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets the limits that the documents in the document share with the other documents of an export, or <see langword="null"/>.</summary>
    internal SvgInflation? Inflation { get; init; }
}
