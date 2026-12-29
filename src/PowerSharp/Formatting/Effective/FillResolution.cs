// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The fill, as one unit (FR-FMT-201). A group fill takes the fill of a group where it is found (FR-FMT-070), and <c>useBgFill</c> puts the background of the page in
/// place of an inherited fill. A fill of the shape itself wins over it, as in PowerPoint (<c>corpus/formatting/inheritance</c>).
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FillResolution
{
    private static readonly ResolutionChain<FormatQuery, Fill> s_fill = FormatResolver.ReferenceChain<Fill>(
        "Fill",
        Declared,
        static entries => entries.Fill,
        Fill.None);

    internal static EffectiveValue<Fill> Resolve(FormatQuery query)
    {
        if (query.Shape is VectorShape { FillsLikeBackground: true, Format.Fill: null } && query.Page is { } page)
        {
            EffectiveValue<Fill> background = BackgroundResolution.Resolve(page).Fill;
            return new EffectiveValue<Fill>(background.Value, SourceLevel.Background, background.SourceNode);
        }

        EffectiveValue<Fill> fill = s_fill.Resolve(query);
        return fill.Value is GroupFill && query.Shape is { } shape ? GroupFillResolution.Resolve(shape) : fill;
    }

    internal static EffectiveExplanation Explain(FormatQuery query)
    {
        EffectiveExplanation chain = FormatResolver.Explain(s_fill, query);
        EffectiveValue<Fill> fill = Resolve(query);
        return fill.Source is SourceLevel.Background or SourceLevel.Group ? FormatExplanation.Override(chain, fill) : chain;
    }

    internal static Fill? Declared(ModelNode format)
    {
        return format switch
        {
            ShapeFormat shape => shape.Fill,
            GroupFormat group => group.Fill,
            _ => null,
        };
    }
}
