// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// A decoder that an application brings for a raster format that the library does not decode, such as HEIC (FR-IMG-386). Put it into an
/// <see cref="ImageDecoderSet"/> and give the set to the options of what decodes pictures.
/// </summary>
/// <remarks>
/// <para>One instance decodes several pictures at once, on several threads: keep nothing between two calls.</para>
/// <para>
/// Throw any exception for data that you cannot read; the caller of the library gets an <see cref="ImageDecodeException"/> with the code PS1402, whose inner exception is yours. Throw a <see cref="NotSupportedException"/> for a picture that is whole but has a feature that you do not decode: its code is PS1404.
/// </para>
/// </remarks>
public interface ICustomImageDecoder
{
    /// <summary>Gets the format that the decoder reads. It must not change.</summary>
    ImageFormat Format { get; }

    /// <summary>Decodes a picture.</summary>
    /// <param name="data">The whole encoded picture. It is valid during the call only.</param>
    /// <param name="context">The limits and the cancellation of the decode.</param>
    /// <returns>The pixels, and what the file says about them.</returns>
    DecodedImage Decode(ReadOnlySpan<byte> data, ImageDecoderContext context);
}

/// <summary>What a decode of an <see cref="ICustomImageDecoder"/> runs under.</summary>
public sealed class ImageDecoderContext
{
    private readonly DecodeRequest _request;
    private readonly ImageFormat _format;

    internal ImageDecoderContext(DecodeRequest request, ImageFormat format)
    {
        _request = request;
        _format = format;
    }

    /// <summary>Gets the token that cancels the decode. Look at it at least every 64 rows, if you can.</summary>
    public CancellationToken CancellationToken => _request.CancellationToken;

    /// <summary>
    /// Compares the size of a picture with the limits of the caller. Call it with the size that the header states, before you allocate anything of that size: the library
    /// checks what <see cref="ICustomImageDecoder.Decode"/> returns, but only then.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="workingBytes">The bytes of the buffers that you are about to allocate.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="workingBytes"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">The picture is not allowed. Let the exception pass.</exception>
    public void CheckSize(long width, long height, long workingBytes = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(workingBytes);
        _request.CheckSizeWithBuffers(_format, width, height, PixelFormat.Rgba64, workingBytes);
    }
}
