// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <summary>A picture service that gets bytes without their presentation, and can be told which decoders to read them with (FR-IMG-386).</summary>
/// <typeparam name="T">The service.</typeparam>
internal interface IDecoderBinding<T>
    where T : class
{
    /// <summary>Gets the service with other decoders.</summary>
    T With(IImageDecoders decoders);
}

/// <summary>Gives the picture services the decoders of a presentation.</summary>
internal static class DecoderBinding
{
    /// <summary>Gets the service that reads bytes with the decoders of a presentation. A service of another author stays as it is.</summary>
    internal static T For<T>(this T service, Presentation presentation)
        where T : class
    {
        return presentation.ImageDecoders is { } decoders && service is IDecoderBinding<T> binding ? binding.With(decoders) : service;
    }
}
