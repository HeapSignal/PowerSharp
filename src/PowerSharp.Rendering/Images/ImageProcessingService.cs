// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Codecs.JpegXr;
using PowerSharp.Imaging.Effects;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Rendering.SvgConversion;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Images;

/// <summary>The image processing service of this package, over the codecs of <c>PowerSharp.Imaging</c> (spec 14 section 3.3, IR-IMG-007). Decoding stays within the default image limits.</summary>
/// <param name="fonts">The fonts of the text of SVG images, or <see langword="null"/> for those of the system.</param>
/// <param name="decoders">The decoders of bytes that come without a presentation, or <see langword="null"/> for those of the library. An image is read with those of its presentation.</param>
/// <param name="limits">The limits for compressed SVG images that come without a presentation, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
internal sealed class ImageProcessingService(IFontProvider? fonts = null, ImageDecoderSet? decoders = null, ResourceLimits? limits = null) : IImageProcessingService, ICroppingDownsampler, IDecoderBinding<IImageProcessingService>
{
    public IImageProcessingService With(IImageDecoders? other, ResourceLimits limits)
    {
        return new ImageProcessingService(fonts, other is null ? decoders : ImageDecoderSet.Of(other), limits);
    }

    public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(svg);
        return SvgFallbackRenderer.Render(svg.ReadAllBytes(), pixelWidth, pixelHeight, fonts, ImagePixels.DecodersOf(svg), ImagePixels.LimitsOf(svg), cancellationToken);
    }

    public ShapeGroup? ConvertSvgToShapes(PresentationImage svg, ShapeList shapes, Rect2D bounds, RelativeRect crop, bool textAsShapes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(svg);
        try
        {
            ShapeGroup group = SvgToShapes.Convert(SvgPicture.FromBytes(svg.ReadAllBytes(), new SvgSourceOptions(Limits: ImagePixels.LimitsOf(svg))), shapes, bounds, new SvgToShapesOptions { TextAsShapes = textAsShapes, Fonts = fonts }, cancellationToken, crop);
            if (group.Shapes.Count > 0)
            {
                return group;
            }

            _ = shapes.Remove(group);
            return null;
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            return null;
        }
    }

    // A vector image is read; a raster image is decoded to the pixels of its first frame.
    public IReadOnlyList<(Rgba32 Color, double Fraction)> GetDominantColors(PresentationImage image, int count, CancellationToken cancellationToken)
    {
        return [.. image.GetDominantColors(count, cancellationToken).Select(static color => (color.Color, color.Fraction))];
    }

    // A vector image is read; a raster image is decoded to the pixels of its first frame.
    public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (ImageSniffer.DetectFormat(data.Span) == ImageFormat.Svg)
        {
            _ = SvgFallbackRenderer.Load(data, limits ?? ResourceLimits.Server, cancellationToken);
        }
        else if (ImageSniffer.DetectFormat(data.Span) is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict)
        {
            _ = Imaging.Metafiles.MetafileInterpreter.Interpret(data.Span, new Imaging.Metafiles.MetafileOptions { Decoders = decoders ?? ImageDecoderSet.Default }, cancellationToken);
        }
        else
        {
            using var image = RasterImage.Decode(data.Span, new DecodeOptions { Decoders = decoders ?? ImageDecoderSet.Default }, cancellationToken);
        }

        // Data of no format has thrown above.
        _ = ImageSniffer.TryIdentify(data.Span, out ImageInfo? info);
        return info!;
    }

    public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(image, data, cancellationToken);
        using RasterImage region = ImageGeometry.Crop(source, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height));
        return PictureCompressor.Encode(region, data.Span, options, cancellationToken);
    }

    public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(image, data, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelWidth, source.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelHeight, source.Height);
        if (pixelWidth == source.Width && pixelHeight == source.Height)
        {
            // Only the format is to change (FR-IMG-137).
            return PictureCompressor.Encode(source, data.Span, options, cancellationToken);
        }

        using RasterImage smaller = Resampler.Resample(source, pixelWidth, pixelHeight, ResampleFilter.Lanczos3);
        return PictureCompressor.Encode(smaller, data.Span, options, cancellationToken);
    }

    public ReadOnlyMemory<byte> CropAndDownsample(PresentationImage image, ImagePixelRect visible, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(image, data, cancellationToken);
        using RasterImage region = ImageGeometry.Crop(source, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height));
        using RasterImage smaller = Resampler.Resample(region, pixelWidth, pixelHeight, ResampleFilter.Lanczos3);
        return PictureCompressor.Encode(smaller, data.Span, options, cancellationToken);
    }

    // A file that cannot be cut keeps to the way over the pixels, which says what is wrong with it.
    public (ReadOnlyMemory<byte> Data, ImagePixelRect Kept)? CropLossless(PresentationImage image, ImagePixelRect visible, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        if (ImageSniffer.DetectFormat(data.Span) != ImageFormat.Jpeg)
        {
            return null;
        }

        using var request = DecodeRequest.Create(new DecodeOptions(), cancellationToken);
        try
        {
            byte[]? cropped = JpegLosslessCrop.TryCrop(data.Span, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height), request, out PixelRect kept);
            return kept.Width == 0 ? null : (cropped ?? data, new ImagePixelRect(kept.X, kept.Y, kept.Width, kept.Height));
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }

    public ulong? ComputeDifferenceHash(PresentationImage image, CancellationToken cancellationToken)
    {
        return image.GetPerceptualHash(cancellationToken);
    }

    public FocalPoint? EstimateSaliency(PresentationImage image, CancellationToken cancellationToken)
    {
        return AutoFocalPoint.Estimate(image, cancellationToken);
    }

    public ReadOnlyMemory<byte>? CreateLayerImage(PresentationImage original, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(original);
        using var image = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions { Decoders = ImagePixels.DecodersOf(original) }, cancellationToken);
        using var output = new MemoryStream();
        JpegXrEncoder.Encode(image, output, cancellationToken);
        return output.ToArray();
    }

    // The corrections are defined on sRGB. A JPEG image stays one, with little loss; everything else becomes PNG.
    public ReadOnlyMemory<byte>? ApplyCorrections(PresentationImage original, IReadOnlyList<ImageLayerEffect> corrections, ImageFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(corrections);
        const int Quality = 95;
        ReadOnlyMemory<byte> data = original.ReadAllBytes();
        var image = RasterImage.Decode(data.Span, new DecodeOptions { Decoders = ImagePixels.DecodersOf(original) }, cancellationToken);
        try
        {
            foreach (ImageLayerEffect correction in corrections)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RasterImage corrected = Correct(image, correction);
                image.Dispose();
                image = corrected;
            }

            using var output = new MemoryStream();
            image.Encode(output, format == ImageFormat.Jpeg ? new JpegEncoderOptions(Quality) : new PngEncoderOptions(), cancellationToken);
            return output.ToArray();
        }
        finally
        {
            image.Dispose();
        }
    }

    private static RasterImage Correct(RasterImage image, ImageLayerEffect correction)
    {
        return correction switch
        {
            BrightnessContrastCorrection light => PictureCorrections.AdjustBrightnessContrast(image, light.Brightness.Percent / 100, light.Contrast.Percent / 100),
            SaturationCorrection saturation => PictureCorrections.AdjustSaturation(image, saturation.Saturation.Percent / 100),
            ColorTemperatureCorrection temperature => PictureCorrections.AdjustTemperature(image, temperature.Kelvin),
            SharpenSoftenCorrection sharpness => PictureCorrections.SharpenSoften(image, sharpness.Amount.Percent / 100),
            _ => throw new ArgumentException("Only picture corrections can be applied.", nameof(correction)),
        };
    }

    // The stored pixels, without applying the orientation of the file: the pictures of a presentation show them as they are stored.
    private static RasterImage Decode(PresentationImage image, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        return RasterImage.Decode(data.Span, new DecodeOptions { Color = ColorConversion.KeepProfile, Decoders = ImagePixels.DecodersOf(image) }, cancellationToken);
    }
}
