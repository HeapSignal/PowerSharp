// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary><c>convertSvgToShapes</c> (spec 14 section 12.3, FR-IMG-667): a picture with an SVG image becomes a group of editable shapes.</summary>
internal static class ConvertSvgToShapesOperations
{
    public static void Validate(ConvertSvgToShapesOperation operation, ValidationContext context)
    {
        if (context.Layout.Images is null)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "");
        }

        if (context.TryResolveTarget(operation.Target, "/target", out PictureShape? frame) && !frame.TryGetSvg(out _))
        {
            PictureErrors.Report(context, PictureErrors.NoSvg, "/target", target: operation.Target);
        }
    }

    public static void Apply(ConvertSvgToShapesOperation operation, ApplyContext context)
    {
        PictureShape frame = context.ResolveTarget<PictureShape>(operation.Target);
        ShapeGroup group = frame.ConvertSvgToShapes(context.Layout.Images!, operation.KeepPicture ?? false, operation.TextAsShapes ?? false, context.Scope.Cancellation)
            ?? throw new NestedOperationException([
                new OpError(
                    PictureErrors.NoSvg,
                    null,
                    null,
                    "/target",
                    PsaCodes.Format(PictureErrors.NoSvg, "The SVG image is damaged or draws nothing, so there are no shapes to make of it."),
                    operation.Target,
                    [],
                    null,
                    PsaCodes.DefaultHint(PictureErrors.NoSvg) ?? PictureErrors.Hint(PictureErrors.NoSvg)),
            ]);

        // The group has the ref of the picture that it replaces.
        context.ReportCreated(ElementRef.Of(group));
    }
}
