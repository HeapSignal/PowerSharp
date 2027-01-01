// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;

namespace PowerSharp;

/// <content>The decoders of pictures (spec 14 FR-IMG-386).</content>
public sealed partial class Presentation
{
    /// <summary>
    /// Gets or sets the decoders that the pictures of the presentation are read with, wherever it is drawn, exported, converted or edited, or <see langword="null"/> (the default) for those of the
    /// library. Set an <c>ImageDecoderSet</c> of <c>PowerSharp.Imaging</c> that holds the decoders of your application, for example one for HEIC. It is not saved.
    /// </summary>
    /// <remarks><see cref="LoadOptions.ImageDecoders"/> sets it when a presentation is loaded. Do not change it while the presentation is being drawn.</remarks>
    public IImageDecoders? ImageDecoders { get; set; }
}
