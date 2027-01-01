// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Threading;
using PowerSharp.Imaging.Internal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

public sealed partial class RasterImage
{
    /// <summary>
    /// Gets the whole pixel buffer: <see cref="Height"/> rows of <see cref="Stride"/> bytes, the padding at the end of each row
    /// included. Code of this assembly that moves pixels between rows (geometry, resampling) uses it instead of one
    /// <see cref="GetRowSpan"/> call per pixel.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    internal Span<byte> GetBufferSpan()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return _pixels.Span;
    }

    /// <summary>
    /// Makes an image of pixels that exist already. They are charged as those of <see cref="Create(int, int, PixelFormat, double, double, ResourceBudget?)"/> are.
    /// </summary>
    /// <param name="pixels">The rows, each with the stride of the format. The image disposes it; when this method throws, it stays with the caller.</param>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <param name="format">The pixel format.</param>
    /// <param name="dpiX">The horizontal resolution in dots per inch.</param>
    /// <param name="dpiY">The vertical resolution in dots per inch.</param>
    /// <param name="budget">The budget of the operation, or <see langword="null"/> for a budget of its own.</param>
    /// <returns>The image; dispose it to dispose the pixels.</returns>
    /// <exception cref="ResourceLimitExceededException">The pixels exceed <c>MemoryBudgetBytes</c> (PS0511 is reported first).</exception>
    internal static RasterImage Adopt(IMemoryOwner<byte> pixels, int width, int height, PixelFormat format, double dpiX, double dpiY, ResourceBudget? budget)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        int stride = checked((int)format.GetStride(width));
        ResourceBudget? owned = budget is null
            ? new ResourceBudget(ResourceLimits.Server with { MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None)
            : null;
        try
        {
            PixelBufferPool.PixelBuffer buffer = PixelBufferPool.For(budget ?? owned!).Adopt(pixels, checked(stride * height));
            var image = new RasterImage(buffer, owned, width, height, format, stride, checked((int)format.GetRowBytes(width)));
            image.SetDpi(dpiX, dpiY);
            return image;
        }
        catch
        {
            owned?.Dispose();
            throw;
        }
    }
}
