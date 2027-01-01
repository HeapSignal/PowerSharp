// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// Measures equations as inline objects of the text layout (chapter 12 FR-LYT-207; chapter 19 FR-MTH-188, FR-MTH-189, RR-MTH-007, RR-MTH-008). Inline math
/// stands on the text baseline with the ascent and descent of its box; display math is as wide as its paragraph and holds its zones by their justification.
/// </summary>
/// <remarks>
/// A zone is a row of atoms (<see cref="MathRow"/>) in which each structure is laid out by its own algorithm (<see cref="MathStructureLayout"/>). The boxes
/// that measure an equation also draw it (<see cref="MathSceneBuilder"/>).
/// </remarks>
internal sealed class MathInlineObjectProvider : IInlineObjectMeasurer
{
    private readonly Func<FontRequest, MathFontSelection> _select;
    private readonly IFontProvider? _fonts;
    private readonly MathLayoutCache _cache = new();
    private readonly MathLayoutCalibration _calibration;
    private readonly DegradedMathNotice? _notice;

    /// <summary>Initializes a provider over fonts.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="reporter">Receives the diagnostics of the choice of the math font, or <see langword="null"/>.</param>
    /// <param name="calibration">The layout to follow, or <see langword="null"/> for PowerPoint's.</param>
    public MathInlineObjectProvider(IFontProvider fonts, DiagnosticsReporter? reporter = null, MathLayoutCalibration? calibration = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        var selector = new MathFontSelector(fonts, reporter: reporter);
        _select = request =>
        {
            // Without the typeface of the run and without a math font, the letters come from the font that any text would fall back to.
            MathFontSelection selection = selector.Select(request);
            return selection with
            {
                TextFace = selection.TextFace ?? (selection.IsDegraded ? fonts.FindFallback(new FallbackRequest("x")) : null),
                Fallback = codePoint => Rune.IsValid(codePoint) ? fonts.FindFallback(new FallbackRequest(new Rune(codePoint).ToString())) : null,
            };
        };
        _fonts = fonts;
        _notice = new DegradedMathNotice(reporter);
        _calibration = calibration ?? MathLayoutCalibration.PowerPoint;
    }

    /// <summary>Initializes a provider over a choice of math fonts, without a cache.</summary>
    /// <param name="select">Chooses the fonts for the typeface of a math run.</param>
    /// <param name="calibration">The layout to follow, or <see langword="null"/> for PowerPoint's.</param>
    public MathInlineObjectProvider(Func<FontRequest, MathFontSelection> select, MathLayoutCalibration? calibration = null)
    {
        ArgumentNullException.ThrowIfNull(select);
        _select = select;
        _calibration = calibration ?? MathLayoutCalibration.PowerPoint;
    }

    /// <inheritdoc/>
    public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding)
    {
        return Measure(item, surrounding, 0);
    }

    /// <inheritdoc/>
    public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding, float availableWidthPt)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(surrounding);
        if (item is not EquationItem math)
        {
            return default;
        }

        float size = (float)surrounding.Size.ToPoints();
        MathLayoutBox box = Layout(math, size, availableWidthPt);
        if (!_calibration.AddsLeadingToEquations || box.Height <= 0)
        {
            return new InlineObjectMetrics(box.Width, box.Ascent, box.Descent);
        }

        // The line is that of the equation: its letters often have a size that the paragraph around it does not know (measured in PowerPoint for macOS, T19.21.01).
        size = SizeOf(NodesOf(math)) ?? size;
        MathLayoutContext context = NewContext(math, size, MathZoneForms.Of(math) != MathZoneForm.Inline);
        (float ascent, float descent) = MathTableRows.GetLineExtent(context, size);
        float leading = context.Get(MathConstant.MathLeading, size);
        return new InlineObjectMetrics(box.Width, Math.Max(ascent, box.Ascent + leading), Math.Max(descent, box.Descent));
    }

    /// <summary>Lays out an equation.</summary>
    /// <param name="item">The equation.</param>
    /// <param name="fontSizePt">The size of the text around it, which a math run without a size of its own takes.</param>
    /// <param name="availableWidthPt">The width of the lines of the paragraph, which display math fills.</param>
    /// <returns>The box. The origin is the left end of the baseline of the first line.</returns>
    public MathLayoutBox Layout(EquationItem item, float fontSizePt, float availableWidthPt)
    {
        ArgumentNullException.ThrowIfNull(item);
        MathZoneForm form = MathZoneForms.Of(item);
        int variant = form switch
        {
            MathZoneForm.Display => BitConverter.SingleToInt32Bits(availableWidthPt),
            MathZoneForm.Alone => -1,
            _ => item.IsDisplay ? -2 : 0,
        };
        return _fonts is not null && MathLayoutCacheKey.TryCreate(item, fontSizePt, _fonts, variant, out MathLayoutCacheKey key)
            ? _cache.GetOrCreate(key, () => Build(item, form, fontSizePt, availableWidthPt))
            : Build(item, form, fontSizePt, availableWidthPt);
    }

    /// <summary>Chooses the font that an equation is laid out with.</summary>
    /// <param name="item">The equation.</param>
    /// <returns>The typeface that the equation asks for, and the choice.</returns>
    internal (string Family, MathFontSelection Selection) SelectFont(EquationItem item)
    {
        string family = FamilyOf(NodesOf(item)) ?? EquationRun.DefaultMathFont;
        return (family, _select(new FontRequest(family)));
    }

    private MathLayoutBox Build(EquationItem item, MathZoneForm form, float fontSizePt, float availableWidthPt)
    {
        MathLayoutContext context = NewContext(item, fontSizePt, form != MathZoneForm.Inline);
        MathStyleLevel style = MathLayoutEngine.GetZoneStyle(form != MathZoneForm.Inline);
        if (item.Content is not EquationParagraph paragraph)
        {
            return MathRow.Create(context, ((EquationZone)item.Content).Nodes, style).ToBox();
        }

        if (form == MathZoneForm.Inline)
        {
            availableWidthPt = 0;
        }

        var zones = new MathLayoutBox[paragraph.Zones.Count];
        for (int i = 0; i < zones.Length; i++)
        {
            zones[i] = form == MathZoneForm.Inline
                ? MathRow.Create(context, paragraph.Zones[i].Nodes, style).ToBox()
                : MathLineBreaker.Layout(context, MathRow.Create(context, paragraph.Zones[i].Nodes, style), availableWidthPt, style);
        }

        return DisplayMathLayout.Layout(zones, paragraph.EffectiveJustification, availableWidthPt);
    }

    private MathLayoutContext NewContext(EquationItem item, float fontSizePt, bool isDisplay)
    {
        return new MathLayoutContext(SelectFont(item).Selection, fontSizePt, isDisplay, _calibration, _notice)
        {
            MaxAssemblyRepetitions = item.Presentation?.Slides.Limits.MathMaxAssemblyRepetitions ?? StretchyGlyphs.MaxAssemblyRepetitions,
        };
    }

    // The nodes of the first zone.
    private static IReadOnlyList<EquationNode> NodesOf(EquationItem item)
    {
        EquationZone? first = item.Content as EquationZone ?? (item.Content is EquationParagraph { Zones.Count: > 0 } display ? display.Zones[0] : null);
        return first is null ? [] : first.Nodes;
    }

    // The typeface of the first math run that names one; a theme reference counts as none.
    private static string? FamilyOf(IReadOnlyList<EquationNode> nodes)
    {
        return FirstOf(nodes, static run => run.DeclaredDrawingProperties?.Latin?.Typeface is { Length: > 0 } typeface && typeface[0] != '+' ? typeface : null);
    }

    // The size of the first math run that has one.
    private static float? SizeOf(IReadOnlyList<EquationNode> nodes)
    {
        return (float?)FirstOf(nodes, static run => run.DeclaredDrawingProperties?.Size)?.ToPoints();
    }

    private static T? FirstOf<T>(IReadOnlyList<EquationNode> nodes, Func<EquationRun, T?> select)
    {
        var arguments = new List<EquationArgument>();
        foreach (EquationNode node in nodes)
        {
            if (node is EquationRun run)
            {
                if (select(run) is { } found)
                {
                    return found;
                }

                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (EquationArgument argument in arguments)
            {
                if (FirstOf(argument.Nodes, select) is { } inner)
                {
                    return inner;
                }
            }
        }

        return default;
    }
}
