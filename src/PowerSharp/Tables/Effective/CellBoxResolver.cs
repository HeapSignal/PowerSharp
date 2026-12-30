// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Tables.Effective;

/// <summary>The effective text box of a cell: the values that <c>a:tcPr</c> declares or the schema defaults (FR-TBL-084).</summary>
internal readonly struct EffectiveCellBox(
    EffectiveValue<Length> marginLeft,
    EffectiveValue<Length> marginRight,
    EffectiveValue<Length> marginTop,
    EffectiveValue<Length> marginBottom,
    EffectiveValue<TextAnchor> anchor,
    EffectiveValue<bool> anchorCenter,
    EffectiveValue<VerticalTextKind> vertical,
    EffectiveValue<TextHorizontalOverflow> horizontalOverflow)
{
    public EffectiveValue<Length> MarginLeft { get; } = marginLeft;

    public EffectiveValue<Length> MarginRight { get; } = marginRight;

    public EffectiveValue<Length> MarginTop { get; } = marginTop;

    public EffectiveValue<Length> MarginBottom { get; } = marginBottom;

    public EffectiveValue<TextAnchor> Anchor { get; } = anchor;

    public EffectiveValue<bool> AnchorCenter { get; } = anchorCenter;

    public EffectiveValue<VerticalTextKind> Vertical { get; } = vertical;

    public EffectiveValue<TextHorizontalOverflow> HorizontalOverflow { get; } = horizontalOverflow;
}

/// <summary>
/// Resolves margins, anchor, anchor centring, text direction and horizontal overflow of a cell from the cell, else the built-in defaults: a table style defines none
/// of them (FR-TBL-084).
/// </summary>
internal static class CellBoxResolver
{
    /// <summary>Resolves the text box of a cell. Nothing is created or recorded.</summary>
    internal static EffectiveCellBox Resolve(TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        CellAppearance? format = cell.FormatOrNull;

        // A token of a file that the schema does not list is not a value to lay out with: the default applies.
        TextAnchor? anchor = format?.Anchor is TextAnchor.Unknown ? null : format?.Anchor;
        VerticalTextKind? vertical = format?.Vertical is VerticalTextKind.Unknown ? null : format?.Vertical;
        TextHorizontalOverflow? overflow = format?.HorizontalOverflow is TextHorizontalOverflow.Unknown ? null : format?.HorizontalOverflow;
        return new EffectiveCellBox(
            Value(format, format?.MarginLeft, CellAppearance.DefaultHorizontalMargin),
            Value(format, format?.MarginRight, CellAppearance.DefaultHorizontalMargin),
            Value(format, format?.MarginTop, CellAppearance.DefaultVerticalMargin),
            Value(format, format?.MarginBottom, CellAppearance.DefaultVerticalMargin),
            Value(format, anchor, CellAppearance.DefaultAnchor),
            Value(format, format?.AnchorCenter, CellAppearance.DefaultAnchorCenter),
            Value(format, vertical, CellAppearance.DefaultVertical),
            Value(format, overflow, CellAppearance.DefaultHorizontalOverflow));
    }

    private static EffectiveValue<T> Value<T>(CellAppearance? format, T? declared, T fallback)
        where T : struct
    {
        return declared is { } value
            ? new EffectiveValue<T>(value, SourceLevel.Declared, format)
            : new EffectiveValue<T>(fallback, SourceLevel.BuiltInDefault, null);
    }
}
