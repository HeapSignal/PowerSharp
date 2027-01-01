// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Pictures;

/// <summary>A picture service that gets bytes without their presentation, and can be told with which decoders (FR-IMG-386) and limits to read them.</summary>
/// <typeparam name="T">The service.</typeparam>
internal interface IDecoderBinding<T>
    where T : class
{
    /// <summary>Gets the service for a presentation.</summary>
    /// <param name="decoders">The decoders, or <see langword="null"/> to keep those of the service.</param>
    /// <param name="limits">The limits of the presentation.</param>
    /// <returns>The service.</returns>
    T With(IImageDecoders? decoders, ResourceLimits limits);
}

/// <summary>Gives the picture services the decoders and the limits of a presentation.</summary>
internal static class DecoderBinding
{
    /// <summary>Gets the service that reads bytes with the decoders and within the limits of a presentation. A service of another author stays as it is.</summary>
    internal static T For<T>(this T service, Presentation presentation)
        where T : class
    {
        return service is IDecoderBinding<T> binding ? binding.With(presentation.ImageDecoders, presentation.Slides.Limits) : service;
    }
}
