// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL1406: an image that the materializer cannot decode (spec 14 section 12.4).</summary>
internal sealed class UndecodableImageRule : ILintRule
{
    private static readonly IImageProcessingService s_images = new ImageProcessingService();

    // The bytes of an image never change, and decoding takes longer than all other rules together. An answer holds for the decoders that it was found with.
    private static readonly ConditionalWeakTable<PresentationImage, Answer> s_known = [];

    public LintRuleDescriptor Descriptor { get; } = new("PSL1406", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            // Missing data is PSL1401.
            if ((fill.Blip.Image ?? fill.Blip.SvgPicture) is not { } reference
                || context.Presentation.Images.FindForUse(reference) is not { ByteLength: > 0 } image)
            {
                continue;
            }

            if (!s_known.TryGetValue(image, out Answer? answer) || !ReferenceEquals(answer.Decoders, context.Presentation.ImageDecoders))
            {
                answer = new Answer(context.Presentation.ImageDecoders, Decodes(image, context));
                s_known.AddOrUpdate(image, answer);
            }

            if (!answer.Decodes)
            {
                context.Report(target);
            }
        }
    }

    private static bool Decodes(PresentationImage image, LintContext context)
    {
        try
        {
            _ = s_images.For(context.Presentation).ValidateDecodable(image.ReadAllBytes(), context.CancellationToken);
            return true;
        }
        catch (PowerSharpException)
        {
            return false;
        }
    }

    private sealed record Answer(IImageDecoders? Decoders, bool Decodes);
}
