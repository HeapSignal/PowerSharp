// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// The pictures of <see cref="TypicalSlideScene"/> for a renderer: there they are names without content, and here they become a pattern with an alpha channel. Every other image goes to
/// <paramref name="inner"/>.
/// </summary>
/// <param name="inner">The materializer of the other images.</param>
public sealed class TypicalSlidePictures(IImageMaterializer inner) : IImageMaterializer, IDisposable
{
    private static readonly BlobId[] s_pictures = [BlobId.Compute("typical slide picture 1"u8), BlobId.Compute("typical slide picture 2"u8)];

    // The memory of the pictures is not what the tests look at.
    private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

    /// <inheritdoc/>
    public void Dispose()
    {
        _budget.Dispose();
    }

    /// <inheritdoc/>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        int picture = Array.FindIndex(s_pictures, id => image.Source.Equals(id));
        if (picture < 0)
        {
            return inner.Materialize(image, targetPixelSize, cancellationToken);
        }

        const int Width = 61;
        const int Height = 47;
        RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(Width * Height * 4);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int alpha = 255 - ((x + (y * picture)) % 200);
                Span<byte> pixel = buffer.Span.Slice(((y * Width) + x) * 4, 4);
                pixel[0] = (byte)(x * 4 * alpha / 255);
                pixel[1] = (byte)(y * 5 * alpha / 255);
                pixel[2] = (byte)(((x ^ y) & 63) * 4 * alpha / 255);
                pixel[3] = (byte)alpha;
            }
        }

        return new MaterializedImage(buffer, new Size2I(Width, Height), Width * 4);
    }
}
