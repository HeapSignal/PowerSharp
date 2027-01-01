// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal sealed class PictureOperationModule : IOperationModule
{
    private PictureOperationModule()
    {
    }

    internal static PictureOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new PictureOperationModule());

    public string Name => "PowerSharp.Pictures";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddPictureOperation>(
            "addPicture", "Pictures", OperationFlags.None, PictureOperationJsonContext.Default.AddPictureOperation,
            static () => Schema("addPicture"), AddPictureOperations.Validate, AddPictureOperations.Apply),
        new OperationDescriptor<ReplaceImageOperation>(
            "replaceImage", "Pictures", OperationFlags.Destructive, PictureOperationJsonContext.Default.ReplaceImageOperation,
            static () => Schema("replaceImage"), ReplaceImageOperations.Validate, ReplaceImageOperations.Apply),
        new OperationDescriptor<CropImageOperation>(
            "cropImage", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.CropImageOperation,
            static () => Schema("cropImage"), CropImageOperations.Validate, CropImageOperations.Apply),
        new OperationDescriptor<ScalePictureOperation>(
            "scalePicture", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.ScalePictureOperation,
            static () => Schema("scalePicture"), ScalePictureOperations.Validate, ScalePictureOperations.Apply),
        new OperationDescriptor<SetPictureLocksOperation>(
            "setPictureLocks", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.SetPictureLocksOperation,
            static () => Schema("setPictureLocks"), SetPictureLocksOperations.Validate, SetPictureLocksOperations.Apply),
        new OperationDescriptor<SetPictureCorrectionsOperation>(
            "setPictureCorrections", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.SetPictureCorrectionsOperation,
            static () => Schema("setPictureCorrections"), SetPictureCorrectionsOperations.Validate, SetPictureCorrectionsOperations.Apply),
        new OperationDescriptor<EmbedLinkedImagesOperation>(
            "embedLinkedImages", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.EmbedLinkedImagesOperation,
            static () => Schema("embedLinkedImages"), LinkOperations.ValidateEmbed, LinkOperations.ApplyEmbed),
        new OperationDescriptor<SetImageLinkOperation>(
            "setImageLink", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.SetImageLinkOperation,
            static () => Schema("setImageLink"), LinkOperations.ValidateSetLink, LinkOperations.ApplySetLink),
        new OperationDescriptor<CompressImagesOperation>(
            "compressImages", "Pictures", OperationFlags.Destructive | OperationFlags.Idempotent, PictureOperationJsonContext.Default.CompressImagesOperation,
            static () => Schema("compressImages"), CompressImagesOperations.Validate, CompressImagesOperations.Apply),
        new OperationDescriptor<RefreshSvgFallbacksOperation>(
            "refreshSvgFallbacks", "Pictures", OperationFlags.Idempotent, PictureOperationJsonContext.Default.RefreshSvgFallbacksOperation,
            static () => Schema("refreshSvgFallbacks"), RefreshSvgFallbacksOperations.Validate, RefreshSvgFallbacksOperations.Apply),
        new OperationDescriptor<ConvertSvgToShapesOperation>(
            "convertSvgToShapes", "Pictures", OperationFlags.Destructive, PictureOperationJsonContext.Default.ConvertSvgToShapesOperation,
            static () => Schema("convertSvgToShapes"), ConvertSvgToShapesOperations.Validate, ConvertSvgToShapesOperations.Apply),
        new OperationDescriptor<RemoveUnusedImagesOperation>(
            "removeUnusedImages", "Pictures", OperationFlags.Destructive | OperationFlags.Idempotent, PictureOperationJsonContext.Default.RemoveUnusedImagesOperation,
            static () => Schema("removeUnusedImages"), LinkOperations.ValidateRemoveUnused, LinkOperations.ApplyRemoveUnused),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonContract(typeof(AddPictureOperation))]
[JsonContract(typeof(ReplaceImageOperation))]
[JsonContract(typeof(CropImageOperation))]
[JsonContract(typeof(ScalePictureOperation))]
[JsonContract(typeof(SetPictureLocksOperation))]
[JsonContract(typeof(SetPictureCorrectionsOperation))]
[JsonContract(typeof(EmbedLinkedImagesOperation))]
[JsonContract(typeof(SetImageLinkOperation))]
[JsonContract(typeof(RemoveUnusedImagesOperation))]
[JsonContract(typeof(CompressImagesOperation))]
[JsonContract(typeof(RefreshSvgFallbacksOperation))]
[JsonContract(typeof(ConvertSvgToShapesOperation))]
internal sealed partial class PictureOperationJsonContext : JsonContractContext;

internal static class PictureSchemaConstraints
{
    private const string Percent = """{ "minimum": 1, "maximum": 10000, "description": "Percent of the size of the visible part of the image." }""";
    private const string Inset = """{ "description": "A fraction of the image, from -1 to under 1." }""";

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new("focalPoint", typeof(FocalPointJson), """{ "description": "The point of the image that a crop keeps in view: x and y from 0 to 1, or auto for the part that stands out.", "anyOf": [ { "type": "object", "properties": { "x": { "type": "number" }, "y": { "type": "number" } }, "required": [ "x", "y" ], "additionalProperties": false }, { "const": "auto" } ] }"""),
            new("targetPpi", typeof(TargetPpiJson), """{ "description": "Pixels per inch from 36 to 1200, or document.", "anyOf": [ { "type": "integer" }, { "const": "document" } ] }"""),
            new("aspectRatio", typeof(AspectRatioJson), """{ "description": "Width over height from 0.05 to 20, as a number or W:H.", "anyOf": [ { "type": "number" }, { "type": "string" } ] }"""),
        ];

        SchemaConstraint[] constraints =
        [
            new(typeof(AddPictureOperation), null, """{ "examples": [ { "op": "addPicture", "target": "slide:256", "source": { "path": "photo.jpg" }, "bounds": { "x": "10%", "y": "10%", "width": "40%", "height": "40%" }, "fit": "cover", "altText": "Team photo" } ] }"""),
            new(typeof(ReplaceImageOperation), null, """{ "examples": [ { "op": "replaceImage", "target": "slide:256/shape:2", "source": { "path": "new.png" } } ] }"""),
            new(typeof(CropImageOperation), null, """{ "examples": [ { "op": "cropImage", "target": "slide:256/shape:2", "aspectRatio": "1:1", "shape": "ellipse" } ] }"""),
            new(typeof(ScalePictureOperation), null, """{ "examples": [ { "op": "scalePicture", "target": "slide:256/shape:2", "scale": { "width": 50, "height": 50 } } ] }"""),
            new(typeof(SetPictureLocksOperation), null, """{ "examples": [ { "op": "setPictureLocks", "target": "slide:256/shape:2", "locks": { "noCrop": true } } ] }"""),
            new(typeof(SetPictureCorrectionsOperation), null, """{ "examples": [ { "op": "setPictureCorrections", "target": "slide:256/shape:2", "brightness": 10, "contrast": 20, "saturation": 120 } ] }"""),
            new(typeof(EmbedLinkedImagesOperation), null, """{ "examples": [ { "op": "embedLinkedImages" } ] }"""),
            new(typeof(SetImageLinkOperation), null, """{ "examples": [ { "op": "setImageLink", "target": "slide:256/shape:2", "link": "images/photo.png" } ] }"""),
            new(typeof(CompressImagesOperation), null, """{ "examples": [ { "op": "compressImages", "targetPpi": 150 } ] }"""),
            new(typeof(RefreshSvgFallbacksOperation), null, """{ "examples": [ { "op": "refreshSvgFallbacks", "scale": 2 } ] }"""),
            new(typeof(ConvertSvgToShapesOperation), null, """{ "examples": [ { "op": "convertSvgToShapes", "target": "slide:256/shape:2" } ] }"""),
            new(typeof(RemoveUnusedImagesOperation), null, """{ "examples": [ { "op": "removeUnusedImages" } ] }"""),
            new(typeof(CompressImagesOperation), "contentAware", """{ "description": "Whether an opaque photograph becomes JPEG and an opaque graphic PNG when that saves a tenth of the bytes; false when left out." }"""),
            new(typeof(PictureScaleJson), "width", Percent),
            new(typeof(PictureScaleJson), "height", Percent),
            new(typeof(CropJson), "left", Inset),
            new(typeof(CropJson), "top", Inset),
            new(typeof(CropJson), "right", Inset),
            new(typeof(CropJson), "bottom", Inset),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }
}
