// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Formatting;

/// <summary>The corrections of a picture that can be edited (FR-FMT-170). The defaults change nothing.</summary>
/// <param name="Brightness">The change of the brightness, from -100 % (black) to 100 % (white).</param>
/// <param name="Contrast">The change of the contrast, from -100 % to 100 %.</param>
/// <param name="Saturation">The saturation from 0 % (grays) to 400 %, or <see langword="null"/> for 100 %, which changes nothing.</param>
/// <param name="Temperature">The color temperature of the light in the picture in kelvin, from 1,500 to 11,500, or <see langword="null"/> for 6,500, which changes nothing.</param>
/// <param name="Sharpness">The sharpness, from -100 % (softened) to 100 % (sharpened).</param>
/// <remarks>Maps to the picture corrections of <c>a14:imgLayer</c> ([MS-ODRAWXML]).</remarks>
public sealed record PictureCorrectionValues(Ratio Brightness = default, Ratio Contrast = default, Ratio? Saturation = null, int? Temperature = null, Ratio Sharpness = default)
{
    internal const int NeutralTemperature = 6500;

    internal const int MinTemperature = 1500;

    internal const int MaxTemperature = 11500;

    internal static readonly Ratio Whole = new(Ratio.UnitsPerWhole);

    /// <summary>Gets a value indicating whether the corrections leave a picture as it is.</summary>
    /// <remarks>Part of the mapping of <c>a14:imgLayer</c> ([MS-ODRAWXML]).</remarks>
    public bool IsNeutral => Brightness == default && Contrast == default && (Saturation ?? Whole) == Whole && (Temperature ?? NeutralTemperature) == NeutralTemperature && Sharpness == default;

    /// <summary>Gets the effects of the file format in the order in which they are applied; a correction that changes nothing is left out.</summary>
    internal List<ImageLayerEffect> ToEffects()
    {
        var effects = new List<ImageLayerEffect>(4);
        if (Sharpness != default)
        {
            effects.Add(new SharpenSoftenCorrection(Sharpness));
        }

        if ((Temperature ?? NeutralTemperature) is not NeutralTemperature and var kelvin)
        {
            effects.Add(new ColorTemperatureCorrection(kelvin));
        }

        if ((Saturation ?? Whole) is var saturation && saturation != Whole)
        {
            effects.Add(new SaturationCorrection(saturation));
        }

        if (Brightness != default || Contrast != default)
        {
            effects.Add(new BrightnessContrastCorrection(Brightness, Contrast));
        }

        return effects;
    }

    internal void Validate(string name)
    {
        if (!IsIn(Brightness, -1, 1) || !IsIn(Contrast, -1, 1) || !IsIn(Saturation ?? Whole, 0, 4) || !IsIn(Sharpness, -1, 1) || Temperature is < MinTemperature or > MaxTemperature)
        {
            throw new ArgumentOutOfRangeException(name, this, "Brightness, contrast and sharpness are from -100 % to 100 %, the saturation is from 0 % to 400 % and the temperature from 1,500 to 11,500 K.");
        }
    }

    private static bool IsIn(Ratio value, int least, int most)
    {
        return value.Units >= least * Ratio.UnitsPerWhole && value.Units <= most * Ratio.UnitsPerWhole;
    }
}

/// <summary>
/// Edits the picture corrections of a blip (FR-FMT-170): the corrections are applied to the original image of the Office image layer, or to the image itself while it has no corrections; the result
/// becomes the main image, and the layer keeps the original and names the corrections. So every viewer shows the same picture, and the corrections can be changed again without loss.
/// </summary>
/// <remarks>
/// <para>
/// Artistic effects and removed backgrounds are only preserved. While one of them is visible its result is in the main image, which cannot be made again from the original, so that the corrections of such a
/// picture cannot be edited; hidden ones stay in the layer.
/// </para>
/// <para>Maps to <c>a14:imgProps</c> of <c>a:blip</c> ([MS-ODRAWXML]).</para>
/// </remarks>
public static class PictureCorrectionEditor
{
    /// <summary>Gets the corrections that a picture has, which were already applied to its main image.</summary>
    /// <param name="blip">The picture.</param>
    /// <returns>The visible corrections of the image layer; neutral ones when there is none. Of two of a kind the last one counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blip"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a14:imgProps</c> ([MS-ODRAWXML]).</remarks>
    public static PictureCorrectionValues GetPictureCorrections(this Blip blip)
    {
        ArgumentNullException.ThrowIfNull(blip);
        var values = new PictureCorrectionValues();
        foreach (ImageLayerEffect effect in blip.ImageLayer?.Effects ?? [])
        {
            values = effect switch
            {
                { Visible: false } => values,
                BrightnessContrastCorrection light => values with { Brightness = light.Brightness, Contrast = light.Contrast },
                SaturationCorrection saturation => values with { Saturation = saturation.Saturation },
                ColorTemperatureCorrection temperature => values with { Temperature = temperature.Kelvin },
                SharpenSoftenCorrection sharpness => values with { Sharpness = sharpness.Amount },
                _ => values,
            };
        }

        return values;
    }

    /// <summary>Makes a picture with other corrections. The crop, the image effects and everything else of the picture stay; a link to a file goes, because it leads to the uncorrected image.</summary>
    /// <param name="blip">The picture.</param>
    /// <param name="corrections">The corrections, which take the place of all that the picture has. Neutral ones bring the original back.</param>
    /// <param name="presentation">The presentation that the images belong to; it gets the corrected image.</param>
    /// <param name="service">Applies the corrections, for example that of <c>RenderingLayoutServices.Default</c> of <c>PowerSharp.Rendering</c>.</param>
    /// <param name="cancellationToken">Cancels the work; nothing is then added to the presentation.</param>
    /// <returns>The new picture, which the caller assigns to a fill or a picture frame.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A correction is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The picture has no image of the presentation, shows an SVG image, has a visible artistic effect or removed background, or has corrections but not the original.</exception>
    /// <exception cref="FeatureNotSupportedException">The service cannot correct pictures.</exception>
    /// <remarks>Part of the mapping of <c>a14:imgProps</c> ([MS-ODRAWXML]).</remarks>
    public static Blip WithPictureCorrections(this Blip blip, PictureCorrectionValues corrections, Presentation presentation, IImageProcessingService service, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blip);
        ArgumentNullException.ThrowIfNull(corrections);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(service);
        corrections.Validate(nameof(corrections));
        if (FindObstacle(blip) is { } obstacle)
        {
            throw new InvalidOperationException(obstacle);
        }

        ImageReference reference = GetOriginal(blip)!.Value;
        PresentationImage original = presentation.Images.FindForUse(reference) ?? throw new InvalidOperationException("The image of the picture is not an image of the presentation.");
        List<ImageLayerEffect> applied = corrections.ToEffects();
        List<ImageLayerEffect> effects = Replace(blip.ImageLayer?.Effects ?? [], applied);

        // Office keeps the original of a layer as JPEG XR, which few viewers show as the main image. Then the result without a correction is made like any other.
        PresentationImage? shown = blip.Image is { } main && main != reference ? presentation.Images.FindForUse(main) : null;
        bool isLayerFormat = original.Format == ImageFormat.JpegXr && blip.Image != reference;
        Blip result = blip with { Image = reference, Link = null, ImageLayer = null };
        if (applied.Count > 0 || isLayerFormat)
        {
            // The image that is shown tells whether the picture is a photograph.
            ImageFormat format = original.Format == ImageFormat.JpegXr ? shown?.Format ?? ImageFormat.Png : original.Format;
            result = result with { Image = Add(presentation, service.ApplyCorrections(original, applied, format, cancellationToken)) };
        }

        if (effects.Count == 0)
        {
            return result;
        }

        // PowerPoint removes a layer whose original is not HD Photo.
        ImageReference layer = original.Format == ImageFormat.JpegXr ? reference : Add(presentation, service.CreateLayerImage(original, cancellationToken));
        return result with { ImageLayer = new ImageLayerInfo(layer, effects) };
    }

    private static ImageReference Add(Presentation presentation, ReadOnlyMemory<byte>? image)
    {
        if (image is null)
        {
            ThrowNoService();
        }

        return presentation.Images.CreateBlip(presentation.Images.Add(image.Value)).Image!.Value;
    }

    /// <summary>Gets why the corrections of a picture cannot be edited, or <see langword="null"/> when they can.</summary>
    internal static string? FindObstacle(Blip blip)
    {
        if (blip.SvgPicture is not null)
        {
            return "The picture shows an SVG image, which has no pixels to correct.";
        }

        bool isCorrected = false;
        foreach (ImageLayerEffect effect in blip.ImageLayer?.Effects ?? [])
        {
            if (effect.Visible && !IsCorrection(effect))
            {
                return "The picture has an artistic effect or a removed background, which is only preserved.";
            }

            isCorrected |= effect.Visible;
        }

        return isCorrected && blip.ImageLayer!.Original is null ? "The picture has corrections, but its original image is missing."
            : GetOriginal(blip) is null ? "The picture has no embedded image."
            : null;
    }

    private static ImageReference? GetOriginal(Blip blip)
    {
        return blip.ImageLayer?.Original is { IsDefault: false } original ? original : blip.Image is { IsDefault: false } image ? image : null;
    }

    // The new corrections take the place of the first old one; what is only preserved stays where it is.
    private static List<ImageLayerEffect> Replace(IReadOnlyList<ImageLayerEffect> old, List<ImageLayerEffect> corrections)
    {
        var effects = new List<ImageLayerEffect>(old.Count + corrections.Count);
        int place = -1;
        foreach (ImageLayerEffect effect in old)
        {
            if (!IsCorrection(effect))
            {
                effects.Add(effect);
            }
            else if (place < 0)
            {
                place = effects.Count;
            }
        }

        effects.InsertRange(place < 0 ? effects.Count : place, corrections);
        return effects;
    }

    [DoesNotReturn]
    private static void ThrowNoService()
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        DiagnosticsOptions.Default.CreateReporter().ReportAndThrow(
            descriptor,
            new FeatureNotSupportedException(descriptor.Code, "Correcting pictures needs the image processing service of PowerSharp.Rendering, for example RenderingLayoutServices.Default."));
    }

    private static bool IsCorrection(ImageLayerEffect effect)
    {
        return effect is BrightnessContrastCorrection or SaturationCorrection or ColorTemperatureCorrection or SharpenSoftenCorrection;
    }
}
