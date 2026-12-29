// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>
/// What a formatting chain is resolved for: the declared formatting of a shape and of its placeholders, the style entries of the theme and the page. It is a detached
/// node, so nothing is cached under it. Building it reads the model and creates nothing in it.
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed class FormatQuery : ModelNode
{
    private FormatQuery()
    {
    }

    /// <summary>Gets the shape, or <see langword="null"/> for formatting that no shape owns.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal Shape? Shape { get; private init; }

    /// <summary>Gets the page whose theme and background count: the page that is drawn.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal SlideBase? Page { get; private init; }

    internal ModelNode? Own { get; private init; }

    internal ModelNode? Layout { get; private init; }

    internal ModelNode? Master { get; private init; }

    // A style of a level comes after what the level itself declares and before the next level (corpus/formatting/inheritance).
    internal StyleEntries? OwnStyle { get; private init; }

    internal StyleEntries? LayoutStyle { get; private init; }

    internal StyleEntries? LastStyle { get; private init; }

    /// <summary>Makes the query of a shape as it is drawn on <paramref name="page"/>, or on its own page.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static FormatQuery Of(Shape shape, SlideBase? page)
    {
        page ??= shape.FindAncestor<SlideBase>();
        PlaceholderChainLinks links = shape.Placeholder is null ? PlaceholderChainLinks.Empty : PlaceholderChain.GetLinks(shape);
        return new FormatQuery
        {
            Shape = shape,
            Page = page,
            Own = FormatOf(shape),
            Layout = links.Layout is { } layout ? FormatOf(layout) : null,
            Master = links.Master is { } master ? FormatOf(master) : null,
            OwnStyle = StyleEntries.Of(shape, page, links.Layout is not null || links.Master is not null),
            LayoutStyle = StyleEntries.Of(links.Layout, page, links.Master is not null),
            LastStyle = StyleEntries.Of(links.Master, page, false),
        };
    }

    /// <summary>Makes the query of declared formatting that no shape owns: it has no placeholders and no style.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    // For a format whose inherited values and style are resolved by another area, such as the shapes of a diagram (spec 18 section 6.5).
    internal static FormatQuery OfStyle(
        ModelNode? own, ModelNode? inherited, ShapeStyleReference? style, Fill? fill, LineProperties? line, ThemeEffectStyle? effect, ModelNode? inheritedNext = null)
    {
        return new FormatQuery { Own = own, Layout = inherited, Master = inheritedNext, LastStyle = new StyleEntries(style, fill, line, effect) };
    }

    internal static FormatQuery Of(ModelNode format)
    {
        return new FormatQuery { Own = format };
    }

    /// <summary>Gets the declared formatting of a shape without creating it.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ModelNode? FormatOf(Shape shape)
    {
        return shape switch
        {
            VectorShape auto => auto.FormatOrNull,
            Connector connector => connector.FormatOrNull,
            PictureShape picture => picture.FormatOrNull,
            ShapeGroup group => group.FormatOrNull,
            ZoomShape zoom => zoom.FormatOrNull,
            _ => null,
        };
    }
}

/// <summary>The entries of the format scheme that a style reference names.</summary>
internal sealed record StyleEntries(ShapeStyleReference? Reference, Fill? Fill, LineProperties? Line, ThemeEffectStyle? Effect)
{
    private static readonly LineProperties s_noLine = new(fill: PowerSharp.Formatting.Fill.None);

    private static readonly ThemeEffectStyle s_noEffect = new(EffectList.Empty, null, null);

    /// <summary>Gets the entries of the style of a shape as it is drawn on <paramref name="page"/>.</summary>
    /// <param name="shape">The shape or placeholder.</param>
    /// <param name="page">The page that is drawn.</param>
    /// <param name="hasNext">Whether a level follows. Index 0 then says that there is no fill, no line and no effect, which the next levels do not change.</param>
    internal static StyleEntries? Of(Shape? shape, SlideBase? page, bool hasNext)
    {
        if (shape is null || ShapeStyleReference.Of(shape) is not { } style || page?.GetEffectiveTheme() is not { } theme)
        {
            return null;
        }

        return new StyleEntries(
            style,
            StyleReferenceResolution.Fill(theme, style.Fill) ?? (hasNext ? PowerSharp.Formatting.Fill.None : null),
            StyleReferenceResolution.Line(theme, style.Line) ?? (hasNext ? s_noLine : null),
            StyleReferenceResolution.Effect(theme, style.Effect) ?? (hasNext ? s_noEffect : null));
    }
}

/// <summary>
/// The one resolver of effective fill, line, effects and 3D (FR-FMT-200, spec 10 section 6.1): declared, layout placeholder, master placeholder, each followed by its
/// style reference, and built-in default. It needs nothing of rendering (IR-FMT-009).
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FormatResolver
{
    /// <summary>Builds the chain of one property: what a level declares, and what the style reference gives.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ResolutionChain<FormatQuery, T> ReferenceChain<T>(string property, Func<ModelNode, T?> declared, Func<StyleEntries, T?> style, T builtInDefault)
        where T : class?
    {
        return Chain<T>(
            property,
            (ModelNode node, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value) =>
            {
                value = declared(node)!;
                return value is not null;
            },
            entries => style(entries) is { } value ? LevelResult<T>.Declared(value, entries.Reference) : LevelResult<T>.Absent,
            builtInDefault);
    }

    /// <summary>Builds the chain of one property of a value type.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ResolutionChain<FormatQuery, T> ValueChain<T>(string property, Func<ModelNode, T?> declared, Func<StyleEntries, T?> style, T builtInDefault)
        where T : struct
    {
        return Chain(
            property,
            ResolutionChain.Nullable(declared),
            entries => style(entries) is { } value ? LevelResult<T>.Declared(value, entries.Reference) : LevelResult<T>.Absent,
            builtInDefault);
    }

    internal static EffectiveShapeFormat Resolve(FormatQuery query)
    {
        return new EffectiveShapeFormat(
            FillResolution.Resolve(query),
            LineResolution.Resolve(query),
            EffectResolution.Resolve(query),
            ThreeDResolution.ResolveScene(query),
            ThreeDResolution.ResolveShape(query));
    }

    /// <summary>Explains one property: what every level of its chain declares.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static EffectiveExplanation Explain(FormatQuery query, ShapeFormatProperty property)
    {
        return property switch
        {
            ShapeFormatProperty.Fill => FillResolution.Explain(query),
            ShapeFormatProperty.Effects => EffectResolution.Explain(query),
            ShapeFormatProperty.Scene3D => ThreeDResolution.ExplainScene(query),
            ShapeFormatProperty.Shape3D => ThreeDResolution.ExplainShape(query),
            _ => LineResolution.Explain(query, property),
        };
    }

    /// <summary>Explains a chain. The styles of the shape and of its layout placeholder are listed only when they say something.</summary>
    internal static EffectiveExplanation Explain<T>(ResolutionChain<FormatQuery, T> chain, FormatQuery query)
    {
        EffectiveExplanation all = chain.Explain(query);
        EffectiveExplanationStep[] steps = [.. all.Steps.Where((step, index) => index is not (1 or 3) || step.State != EffectiveStepState.Absent)];
        return steps.Length == all.Steps.Count ? all : new EffectiveExplanation(all.Property, steps, Array.FindIndex(steps, static step => step.IsEffective));
    }

    private static ResolutionChain<FormatQuery, T> Chain<T>(string property, DeclaredValueReader<ModelNode, T> declared, LevelLookup<StyleEntries, T> style, T builtInDefault)
    {
        return new ResolutionChain<FormatQuery, T>(
            property,
            builtInDefault,
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Declared, static query => query.Own), declared),
            Style(static query => query.OwnStyle),
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Layout, static query => query.Layout), declared),
            Style(static query => query.LayoutStyle),
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Master, static query => query.Master), declared),
            Style(static query => query.LastStyle));

        ResolutionStep<FormatQuery, T> Style(Func<FormatQuery, StyleEntries?> entries)
        {
            return new ResolutionStep<FormatQuery, T>(SourceLevel.ShapeStyle, query => entries(query) is { } found ? style(found) : LevelResult<T>.Absent);
        }
    }
}
