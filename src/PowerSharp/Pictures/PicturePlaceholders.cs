// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Pictures;

/// <summary>An empty picture placeholder, a target for inserting a picture (FR-IMG-119).</summary>
/// <param name="shape">The placeholder shape.</param>
/// <param name="promptText">Its prompt, from the shape or else the nearest placeholder it inherits from; <see langword="null"/> when none has one.</param>
/// <param name="bounds">Its effective frame, declared or inherited; <see langword="null"/> when no level declares one.</param>
internal sealed class PicturePlaceholder(Shape shape, string? promptText, ShapePlacement? bounds)
{
    public Shape Shape { get; } = shape;

    public string? PromptText { get; } = promptText;

    public ShapePlacement? Bounds { get; } = bounds;
}

/// <summary>Finds the empty picture placeholders of a page (FR-IMG-154, T14.08.03): shapes (<c>p:sp</c>) with <c>ph type="pic"</c>.</summary>
internal static class PicturePlaceholders
{
    /// <summary>
    /// Gets the empty picture placeholders of a slide, a layout or a master in paint order. The text of a layout or master placeholder is its prompt, so it does not fill
    /// it; a placeholder of a slide is empty while it has neither text nor a picture fill.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The placeholders.</returns>
    internal static IReadOnlyList<PicturePlaceholder> Find(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var found = new List<PicturePlaceholder>();
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (shape is not VectorShape { Placeholder.Type: PlaceholderRole.Picture } box || (page is Slide && IsFilled(box)))
            {
                continue;
            }

            string? prompt = box.PromptText ?? box.GetPlaceholderChain().Select(static p => p.PromptText).FirstOrDefault(static p => p is not null);
            EffectiveValue<ShapePlacement> frame = box.GetEffectiveFrame();
            found.Add(new PicturePlaceholder(box, prompt, frame.Source == SourceLevel.BuiltInDefault ? null : frame.Value));
        }

        return found;
    }

    /// <summary>Gets whether a shape is an empty picture, content or body placeholder, which a picture can replace (FR-IMG-119).</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool CanHoldPicture(Shape shape)
    {
        return shape is VectorShape { Placeholder.Type: PlaceholderRole.Picture or PlaceholderRole.Object or PlaceholderRole.Body } box
            && (!IsFilled(box) || box.IsPromptTextPlaceholder);
    }

    private static bool IsFilled(VectorShape shape)
    {
        return shape.FormatOrNull?.Fill is PictureFill
            || (shape.TextBody is { } body && body.Paragraphs.Any(static p => p.Items.Any(static i => i.AgentLength > 0)));
    }
}
