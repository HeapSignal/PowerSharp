// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// The decoders that the pictures of a presentation are read with, as options of layers without codecs carry them (spec 14 FR-IMG-386). <c>ImageDecoderSet</c> of <c>PowerSharp.Imaging</c> is the
/// only implementation that the library takes: create one with the decoders of your application.
/// </summary>
public interface IImageDecoders
{
    /// <summary>Tells whether pictures of a format can be decoded into pixels.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> when the library or a registered decoder reads the format.</returns>
    bool CanDecode(ImageFormat format);
}
