// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Materializes an image and applies its fill overlays, whose paints only the page has. A materializer gets the image without them, so it can share
/// the pixels between pages.
/// </summary>
/// <remarks>
/// The effects apply in the order of the chain: those before the first overlay belong to the materialized image, and the rest follows here. Only a blur,
/// which can make the image larger and needs its scale, is always applied with the first ones.
/// </remarks>
internal static class ImageOverlays
{
    /// <summary>Gets the pixels of an image; a vector image is drawn and does not need a materializer.</summary>
    internal static MaterializedImage Materialize(RenderContext context, IImageMaterializer? materializer, ImageResource image, Size2I target)
    {
        int first = 0;
        while (first < image.Effects.Count && image.Effects[first] is not FillOverlayImageEffect)
        {
            first++;
        }

        if (first == image.Effects.Count)
        {
            return MaterializeSource(context, materializer, image, target);
        }

        ImageResource before = WithEffects(image, [.. image.Effects.Where((effect, index) => index < first || effect is BlurImageEffect)]);
        using MaterializedImage source = MaterializeSource(context, materializer, before, target);
        int stride = source.Size.Width * Surface.BytesPerPixel;
        RentedBuffer<byte> pixels = context.Budget.Buffers.Rent<byte>(checked(stride * source.Size.Height));
        bool isDone = false;
        try
        {
            for (int y = 0; y < source.Size.Height; y++)
            {
                source.Pixels.Slice(y * source.Stride, stride).CopyTo(pixels.Span[(y * stride)..]);
            }

            foreach (ImageEffect effect in image.Effects.Skip(first))
            {
                if (effect is FillOverlayImageEffect overlay)
                {
                    Apply(context, image, overlay, pixels.Span, source.Size);
                }
                else if (effect is not BlurImageEffect)
                {
                    Apply(context, effect, pixels.Span, source.Size);
                }
            }

            var result = new MaterializedImage(pixels, source.Size, stride);
            isDone = true;
            return result;
        }
        finally
        {
            if (!isDone)
            {
                pixels.Dispose();
            }
        }
    }

    private static MaterializedImage MaterializeSource(RenderContext context, IImageMaterializer? materializer, ImageResource image, Size2I target)
    {
        if (image.IsVector)
        {
            return VectorImageRasterizer.Rasterize(context, image, target);
        }

        if (materializer is null)
        {
            throw new InvalidOperationException("There is no image materializer.");
        }

        return materializer.Materialize(image, target, context.Cancellation);
    }

    private static ImageResource WithEffects(ImageResource image, ReadOnlySpan<ImageEffect> effects)
    {
        var chain = ImageEffectChain.Create(effects);
        return image is { VectorContent: { } content, VectorSize: { } size }
            ? ImageResource.CreateVector(image.Source, image.Format, content, size, image.Crop, chain, image.PixelSize)
            : ImageResource.CreateRaster(image.Source, image.Format, image.PixelSize, image.DpiX, image.DpiY, image.ColorSpace, image.IccProfile, image.Crop, chain);
    }

    private static void Apply(RenderContext context, ImageEffect effect, Span<byte> pixels, Size2I size)
    {
        int stride = size.Width * Surface.BytesPerPixel;
        using var drawn = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied, context.Budget);
        for (int y = 0; y < size.Height; y++)
        {
            pixels.Slice(y * stride, stride).CopyTo(drawn.GetRowSpan(y));
        }

        using RasterImage result = ImageEffectKernels.Apply([effect], PixelConverter.Convert(drawn, PixelFormat.Rgba32), EffectContext.None, context.Cancellation);
        using RasterImage premultiplied = PixelConverter.Convert(result, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < size.Height; y++)
        {
            premultiplied.GetRowSpan(y)[..stride].CopyTo(pixels[(y * stride)..]);
        }
    }

    private static void Apply(RenderContext context, ImageResource image, FillOverlayImageEffect overlay, Span<byte> pixels, Size2I size)
    {
        // The paint is laid out over the pixels of the whole picture, before the crop (spec 03 section 4.6).
        SizeF whole = image.VectorSize ?? new SizeF(image.PixelSize.Width, image.PixelSize.Height);
        float width = whole.Width;
        float height = whole.Height;
        Matrix3x2 transform = Matrix3x2.CreateTranslation(-image.Crop.X * width, -image.Crop.Y * height)
            * Matrix3x2.CreateScale(size.Width / (image.Crop.Width * width), size.Height / (image.Crop.Height * height));
        if (context.Page is not { } page
            || !page.Resources.Paints.TryGet(overlay.Paint, out Paint? paint)
            || !ShaderFactory.TryCreate(context, paint, transform, out SpanSource source, new LayerRect(0, 0, size.Width, size.Height))
            || source.IsTransparent)
        {
            return;
        }

        // PowerPoint paints a:fillOverlay over the picture, so the paint shows where the picture is transparent; the mode Normal is the shading of a
        // path (lighten, darken), which stays inside the picture.
        bool overPicture = overlay.Blend != BlendMode.Normal;
        Span<byte> segment = stackalloc byte[SpanCompositor.MaxShaderSegment * Surface.BytesPerPixel];
        Span<ushort> content = stackalloc ushort[4];
        for (int y = 0; y < size.Height; y++)
        {
            context.ThrowIfCancellationRequested();
            Span<byte> row = pixels.Slice(y * size.Width * Surface.BytesPerPixel, size.Width * Surface.BytesPerPixel);
            for (int x = 0; x < size.Width; x += SpanCompositor.MaxShaderSegment)
            {
                Span<byte> part = row[(x * Surface.BytesPerPixel)..];
                part = part[..Math.Min(part.Length, segment.Length)];
                source.Shader?.Shade(x, y, segment[..part.Length]);
                for (int i = 0; i < part.Length; i += Surface.BytesPerPixel)
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        content[channel] = (ushort)(part[i + channel] * 257);
                    }

                    (byte red, byte green, byte blue, byte alpha) = source.IsConstant
                        ? (source.Red, source.Green, source.Blue, source.Alpha)
                        : (segment[i], segment[i + 1], segment[i + 2], segment[i + 3]);
                    if (overPicture)
                    {
                        FillOverlay.BlendOver(overlay.Blend, content, red, green, blue, alpha);
                    }
                    else
                    {
                        FillOverlay.BlendAtop(overlay.Blend, content, red, green, blue, alpha);
                    }

                    for (int channel = 0; channel < 4; channel++)
                    {
                        part[i + channel] = (byte)((content[channel] + 128) / 257);
                    }
                }
            }
        }
    }
}
