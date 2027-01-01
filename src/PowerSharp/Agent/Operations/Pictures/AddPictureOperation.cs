// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary>The checks that the picture operations share.</summary>
internal static class PictureChecks
{
    private const int MaxName = 255;
    private const int MaxAltText = 4_000;

    /// <summary>Checks a focal point: reports <c>PSA1406</c>, and for <c>auto</c> <c>PSA1413</c> without a service and <c>PSA1401</c> for a source that cannot be decoded.</summary>
    public static void CheckFocalPoint(ValidationContext context, FocalPointJson? json, ImageSource? source)
    {
        if (NeedsService(context, json) && source is { Svg: null })
        {
            CheckDecodable(context, source.Existing, source.Bytes, "/source");
        }
    }

    /// <summary>Checks a focal point in the image of a picture.</summary>
    public static void CheckFocalPoint(ValidationContext context, FocalPointJson? json, PictureShape? frame)
    {
        if (NeedsService(context, json) && frame is not null && ImageOf(context.Presentation, frame) is { } image)
        {
            CheckDecodable(context, image, null, "/target");
        }
    }

    /// <summary>Gets the focal point of an operation in an image: <see langword="null"/>, which stands for the centre, when none is given and when <c>auto</c> finds none.</summary>
    public static FocalPoint? Focus(ApplyContext context, FocalPointJson? json, PresentationImage? image)
    {
        if (json is null)
        {
            return null;
        }

        if (!IsAuto(json))
        {
            return new FocalPoint(json.Value.GetProperty("x").GetDouble(), json.Value.GetProperty("y").GetDouble());
        }

        try
        {
            return image is null ? null : FocalPoint.Choose(image, FocalPointMode.Auto, context.Layout.Images, context.Scope.Cancellation);
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            // A drawing that cannot be rendered; the validator refused the raster images that cannot be decoded.
            return null;
        }
    }

    /// <summary>Gets the image that a picture shows.</summary>
    public static PresentationImage? ImageOf(Presentation presentation, PictureShape frame)
    {
        return frame.Image is { } reference ? presentation.Images.FindForUse(reference) : null;
    }

    public static bool IsAuto(FocalPointJson? json)
    {
        return json is { Value.ValueKind: JsonValueKind.String } && json.Value.GetString() == "auto";
    }

    private static bool NeedsService(ValidationContext context, FocalPointJson? json)
    {
        if (json is null)
        {
            return false;
        }

        if (IsAuto(json))
        {
            if (context.Layout.Images is not null)
            {
                return true;
            }

            PictureErrors.Report(context, PictureErrors.NoService, "/focalPoint", "Finding the part that stands out needs the image processing service of the host; give x and y.");
            return false;
        }

        JsonElement value = json.Value;
        if (!(value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty("x", out JsonElement x) && x.ValueKind == JsonValueKind.Number
            && value.TryGetProperty("y", out JsonElement y) && y.ValueKind == JsonValueKind.Number
            && x.GetDouble() is >= 0 and <= 1 && y.GetDouble() is >= 0 and <= 1))
        {
            PictureErrors.Report(context, PictureErrors.FocalPointRange, "/focalPoint", "Give x and y from 0 to 1.");
        }

        return false;
    }

    private static void CheckDecodable(ValidationContext context, PresentationImage? image, byte[]? bytes, string pointer)
    {
        try
        {
            ReadOnlyMemory<byte> data = image is null ? bytes : image.ReadAllBytes();
            if (ImageSniffer.DetectFormat(data.Span) is not (ImageFormat.Svg or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict))
            {
                _ = context.Layout.Images!.For(context.Presentation).ValidateDecodable(data, context.Scope.Cancellation);
            }
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            PictureErrors.Report(context, PictureErrors.Undecodable, pointer, "The pixels cannot be decoded, so focalPoint auto finds nothing.");
        }
    }

    public static void Length(ValidationContext context, string? value, int max, string pointer)
    {
        if (value is not null && (value.Length > max || value.Contains('\0', StringComparison.Ordinal)))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The text is too long or holds U+0000.", null, ["at most " + max.ToString(CultureInfo.InvariantCulture) + " characters"], value.Length.ToString(CultureInfo.InvariantCulture), "Shorten the text.");
        }
    }

    public static void Texts(ValidationContext context, AddPictureOperation operation)
    {
        Length(context, operation.Name, MaxName, "/name");
        Length(context, operation.AltText, MaxAltText, "/altText");
        Length(context, operation.Title, MaxAltText, "/title");
    }
}

internal static class AddPictureOperations
{
    public static void Validate(AddPictureOperation operation, ValidationContext context)
    {
        PictureChecks.Texts(context, operation);
        if ((operation.Target is null) == (operation.Placeholder is null))
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/target", "Give exactly one of target and placeholder.", expected: ["target", "placeholder"]);
        }
        else if (operation.Placeholder is { } holder)
        {
            if (operation.Bounds is not null || operation.Fit is not null || operation.ZIndex is not null)
            {
                PictureErrors.Report(context, PictureErrors.Conflicting, "/placeholder", "A placeholder fixes the place, the fit and the z-order; leave out bounds, fit and zIndex.");
            }

            if (context.TryResolveTarget(holder, "/placeholder", out Shape? shape) && !PicturePlaceholders.CanHoldPicture(shape))
            {
                PictureErrors.Report(context, PictureErrors.PlaceholderNotCapable, "/placeholder", "Give an empty picture, content or text placeholder.", ElementRef.Of(shape).ToString());
            }
        }
        else
        {
            ShapeList? parent = AddShapeOperations.CheckParent(operation.Target!, "/target", context);
            if (parent is not null && operation.ZIndex is { } index && (index < 0 || index > parent.Count))
            {
                context.Report(PsaCodes.ValueOutOfRange, "/zIndex", "zIndex is outside the shapes of the target.", null, ["0 to " + parent.Count.ToString(CultureInfo.InvariantCulture)], index.ToString(CultureInfo.InvariantCulture), "Leave zIndex out to put the picture on top.");
            }
        }

        _ = operation.Bounds?.TryResolve(context, "/bounds", context.Presentation.DeckSize, out _);
        ImageSource? source = ImageSourceResolver.Resolve(context, operation.Source, "/source", operation.SvgFallback);
        PictureChecks.CheckFocalPoint(context, operation.FocalPoint, source);
        if (operation.Link == true && operation.Source?.Path is null)
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/link", "Only a path source can be linked.");
        }

        if (operation.Orientation == ImageOrientationMode.ReencodePixels && context.Layout.ImageTranscoder is null && source is not null)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "/orientation", "Re-encoding needs the image processing of PowerSharp.Rendering.");
        }
    }

    public static void Apply(AddPictureOperation operation, ApplyContext context)
    {
        PresentationImage image = ImageSourceResolver.Add(context, ImageSourceResolver.Take(operation.Source));
        var options = new AddPictureOptions
        {
            Orientation = operation.Orientation ?? ImageOrientationMode.BakeIntoFrame,
            Transcoder = context.IsDryRun ? null : context.Layout.ImageTranscoder,
        };
        if (context.IsDryRun && options.Orientation == ImageOrientationMode.ReencodePixels)
        {
            // A dry run calls no service.
            options = options with { Orientation = ImageOrientationMode.BakeIntoFrame };
        }

        PictureShape frame;
        if (operation.Placeholder is { } holder)
        {
            Shape placeholder = context.ResolveTarget<Shape>(holder);
            bool crops = placeholder.Placeholder?.Type == PlaceholderRole.Picture;
            ShapeList parent = ShapeTargets.SiblingsOf(placeholder);
            frame = parent.InsertPicture(placeholder, image.Reference, options);
            if (crops && frame.NaturalSize is not null && PictureChecks.Focus(context, operation.FocalPoint, PictureChecks.ImageOf(context.Presentation, frame)) is { } point)
            {
                frame.CropToFill(point);
            }
        }
        else
        {
            ShapeList parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Target!))!;
            DeckSize slide = context.Presentation.DeckSize;
            Rect2D? bounds = operation.Bounds is { } box ? new Rect2D(box.X.Resolve(slide.Width), box.Y.Resolve(slide.Height), box.Width.Resolve(slide.Width), box.Height.Resolve(slide.Height)) : null;
            bool isAuto = PictureChecks.IsAuto(operation.FocalPoint);
            frame = parent.AddPicture(image.Reference, bounds, operation.Fit, isAuto ? null : PictureChecks.Focus(context, operation.FocalPoint, image), options);

            // The image of the frame is the one to look at: it may have been turned upright.
            if (isAuto && operation.Fit == PictureFit.Cover && frame.NaturalSize is { } natural && natural.Width.Emu > 0 && natural.Height.Emu > 0
                && PictureChecks.Focus(context, operation.FocalPoint, PictureChecks.ImageOf(context.Presentation, frame)) is { } found)
            {
                frame.CropToFill(found);
            }

            if (operation.ZIndex is { } index && index < parent.Count - 1)
            {
                parent.Move(parent.Count - 1, index);
            }
        }

        if (operation.Name is { } name)
        {
            frame.Name = name;
        }

        if (operation.AltText is { } alt)
        {
            frame.AltText = alt;
        }

        if (operation.Title is { } title)
        {
            frame.AltTextTitle = title;
        }

        if (operation.Decorative is { } decorative)
        {
            frame.IsDecorative = decorative;
        }

        if (operation.LockAspect is { } locked)
        {
            frame.Locks = frame.Locks with { NoChangeAspect = locked };
        }

        if (operation.Link == true)
        {
            frame.SetLink(HyperlinkUrl.ToLinkTarget(operation.Source.Path!));
        }

        context.ReportCreated(ElementRef.Of(frame));
    }
}
