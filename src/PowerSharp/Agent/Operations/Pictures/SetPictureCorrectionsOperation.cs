// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary><c>setPictureCorrections</c> (spec 10 FR-FMT-170): applies brightness, contrast, saturation, color temperature and sharpness to the original image of a picture.</summary>
internal static class SetPictureCorrectionsOperations
{
    private const string NotEditable = "PSA1009";

    public static void Validate(SetPictureCorrectionsOperation operation, ValidationContext context)
    {
        Check(context, operation.Brightness, -100, 100, "/brightness");
        Check(context, operation.Contrast, -100, 100, "/contrast");
        Check(context, operation.Saturation, 0, 400, "/saturation");
        Check(context, operation.Temperature, PictureCorrectionValues.MinTemperature, PictureCorrectionValues.MaxTemperature, "/temperature");
        Check(context, operation.Sharpness, -100, 100, "/sharpness");
        if (!context.TryResolveTarget(operation.Target, "/target", out PictureShape? frame))
        {
            return;
        }

        if (context.Layout.Images is not { } service)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "");
            return;
        }

        string target = ElementRef.Of(frame).ToString();
        Blip blip = frame.Fill.Blip;
        if (PictureCorrectionEditor.FindObstacle(blip) is { } obstacle)
        {
            context.Report(NotEditable, "/target", PsaCodes.Format(NotEditable, obstacle), target, hint: "Replace the image with replaceImage, or use setImageEffects.");
        }
        else if (!IsDecodable(context, blip, service))
        {
            PictureErrors.Report(context, PictureErrors.Undecodable, "/target", "The original image of the picture cannot be decoded.", target);
        }
    }

    public static void Apply(SetPictureCorrectionsOperation operation, ApplyContext context)
    {
        PictureShape frame = context.ResolveTarget<PictureShape>(operation.Target);
        Blip blip = frame.Fill.Blip;
        PictureCorrectionValues now = blip.GetPictureCorrections();
        var corrections = new PictureCorrectionValues(
            Percent(operation.Brightness) ?? now.Brightness,
            Percent(operation.Contrast) ?? now.Contrast,
            Percent(operation.Saturation) ?? now.Saturation,
            operation.Temperature ?? now.Temperature,
            Percent(operation.Sharpness) ?? now.Sharpness);
        frame.Fill = frame.Fill with { Blip = blip.WithPictureCorrections(corrections, context.Presentation, context.Layout.Images!, context.Scope.Cancellation) };
        context.ReportChanged(ElementRef.Of(frame));
    }

    private static bool IsDecodable(ValidationContext context, Blip blip, IImageProcessingService service)
    {
        PresentationImage? original = (blip.ImageLayer?.Original ?? blip.Image) is { } reference ? context.Presentation.Images.FindForUse(reference) : null;
        if (original is null || original.Format is ImageFormat.Svg or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict)
        {
            return false;
        }

        try
        {
            _ = service.For(context.Presentation).ValidateDecodable(original.ReadAllBytes(), context.Scope.Cancellation);
            return true;
        }
        catch (PowerSharpException)
        {
            return false;
        }
    }

    private static Ratio? Percent(double? value)
    {
        return value is { } percent ? new Ratio((int)Math.Round(percent * 1_000, MidpointRounding.AwayFromZero)) : null;
    }

    private static void Check(ValidationContext context, double? value, int least, int most, string pointer)
    {
        if (value is { } given && !(given >= least && given <= most))
        {
            string range = string.Create(CultureInfo.InvariantCulture, $"{least} to {most}");
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The value is out of range.", null, [range], given.ToString(CultureInfo.InvariantCulture), "Give a value from " + range + ".");
        }
    }
}
