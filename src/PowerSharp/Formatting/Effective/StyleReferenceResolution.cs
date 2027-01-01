// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Formatting
{
    /// <summary>
    /// The entries of the style matrix that the style references of a shape name, with <c>phClr</c> replaced by the color of the reference (FR-FMT-205, FR-FMT-206,
    /// FR-FMT-210). An index past the end of a list gives its last entry and <c>PS1006</c>, and a reference without a color makes <c>phClr</c> black, both as PowerPoint does.
    /// </summary>
    /// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
    internal static class StyleReferenceResolution
    {
        private static readonly ColorSpec s_noColor = ColorSpec.FromSrgb(0, 0, 0);

        internal static Fill? Fill(EffectiveTheme theme, StyleMatrixReference reference)
        {
            return theme.GetBound(StyleList.Fill, reference, static (theme, index, color) => theme.GetFillStyle(index, color) is { } fill
                ? PlaceholderColorBinding.Bind(fill, color ?? s_noColor)
                : null);
        }

        internal static LineProperties? Line(EffectiveTheme theme, StyleMatrixReference reference)
        {
            return theme.GetBound(StyleList.Line, reference, static (theme, index, color) => theme.GetLineStyle(index, color) is { } line
                ? PlaceholderColorBinding.Bind(line, color ?? s_noColor)
                : null);
        }

        internal static ThemeEffectStyle? Effect(EffectiveTheme theme, StyleMatrixReference reference)
        {
            return theme.GetBound(StyleList.Effect, reference, static (theme, index, color) => theme.GetEffectStyle(index, color) is { } effect
                ? PlaceholderColorBinding.Bind(effect, color ?? s_noColor)
                : null);
        }
    }
}
namespace PowerSharp.Themes
{
    /// <content>The bounds of the style lists for the formatting chain.</content>
    public sealed partial class EffectiveTheme
    {
        private const int BoundCount = 16;

        // The last styles with their color, each at the place of its hash. Neither changes, and the shapes of a presentation have few of them.
        private readonly BoundStyle?[] _bound = new BoundStyle?[BoundCount];

        internal int BackgroundFillStyleCount => _formats.BackgroundFillStyles.Count;

        // Gets a style of the matrix with the color of the reference in it. Only a reference that names an entry is kept: the others are reported each time.
        internal T? GetBound<T>(StyleList list, StyleMatrixReference reference, Func<EffectiveTheme, int, ColorSpec?, T?> bind)
            where T : class
        {
            int index = IndexInLists(list, reference.Index);
            if (index != reference.Index || index == 0)
            {
                return bind(this, index, reference.Color);
            }

            int place = HashCode.Combine(list, index, reference.Color is { } color ? RuntimeHelpers.GetHashCode(color) : 0);
            ref BoundStyle? slot = ref _bound[(uint)place % BoundCount];
            if (Volatile.Read(ref slot) is { } known && known.List == list && known.Index == index && ReferenceEquals(known.Color, reference.Color))
            {
                return (T?)known.Style;
            }

            T? style = bind(this, index, reference.Color);
            Volatile.Write(ref slot, new BoundStyle(list, index, reference.Color, style));
            return style;
        }

        // The index that a reference of a shape means: itself inside its list, the last entry of the list past its end, which is reported.
        // 0 and, for fills, 1000 mean no style, as does any index of an empty list.
        internal int IndexInLists(StyleList list, int index)
        {
            if (index <= 0 || (list == StyleList.Fill && index == NoFillIndex))
            {
                return Math.Max(index, 0);
            }

            int first = list == StyleList.Fill && index > NoFillIndex ? NoFillIndex : 0;
            int count = list switch
            {
                StyleList.Fill => first == 0 ? _formats.FillStyles.Count : _formats.BackgroundFillStyles.Count,
                StyleList.Line => _formats.LineStyles.Count,
                _ => _formats.EffectStyles.Count,
            };
            if (index - first <= count)
            {
                return index;
            }

            Reporter?.Report(
                DiagnosticDescriptors.StyleReferenceIndexOutsideThemeS,
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS1006 {list} {index}"));
            return count == 0 ? 0 : first + count;
        }

        private sealed class BoundStyle(StyleList list, int index, ColorSpec? color, object? style)
        {
            internal StyleList List { get; } = list;

            internal int Index { get; } = index;

            internal ColorSpec? Color { get; } = color;

            internal object? Style { get; } = style;
        }
    }
    internal enum StyleList
    {
        Fill,
        Line,
        Effect,
    }
}
