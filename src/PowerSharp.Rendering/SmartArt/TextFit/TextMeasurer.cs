// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// Measures the text of shapes: the part of text fitting that the sizes of a layout need (spec 18 section 6.7, FR-SMA-191).
/// </summary>
internal sealed class TextMeasurer(Func<IFontProvider> fonts, ConstraintSolver solver, CancellationToken cancellationToken, MeasuredTexts? earlier = null)
{
    // What PowerPoint lays out on slides has lines of 1.2 times the font size (spec 12 section 6.11.2); in its diagrams lines are as high as the font says.
    private const double SlideLineHeight = 1.2;

    // Rounding to whole EMU must not decide whether a line fits.
    private const float TolerancePt = 0.05f;

    // Heights of the same lines in two sizes, as parts of the size, differ only by the rounding of single precision.
    private const double SameHeight = 1e-5;

    private const double EmuPerPoint = 12700;

    private const float Unlimited = 1_000_000;

    // Many items show the same text or one that differs only in its words.
    private const int MaxLayouts = 256;

    private readonly TextLayoutCache _layouts = new(MaxLayouts);
    private readonly Dictionary<LayoutItem, PresetGeometry?> _geometries = [];
    private readonly Dictionary<LayoutItem, IReadOnlyList<ShownParagraph>> _paragraphs = [];
    private readonly MeasuredTexts _known = earlier ?? new MeasuredTexts();

    /// <summary>Gets the paragraphs that an item shows.</summary>
    internal IReadOnlyList<ShownParagraph> GetParagraphs(LayoutItem item)
    {
        if (!_paragraphs.TryGetValue(item, out IReadOnlyList<ShownParagraph>? paragraphs))
        {
            _paragraphs.Add(item, paragraphs = ChildTextComposer.Compose(item));
        }

        return paragraphs;
    }

    /// <summary>Whether the item shows any text.</summary>
    internal bool HasText(LayoutItem item)
    {
        IReadOnlyList<ShownParagraph> paragraphs = GetParagraphs(item);
        for (int i = 0; i < paragraphs.Count; i++)
        {
            if (paragraphs[i].Source.Inlines.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets how much too high the text is, in points: 0 or the negative rest of the height when it fits, and infinity when a word is broken or there is no width.</summary>
    /// <param name="item">The item.</param>
    /// <param name="width">The width of its box in millimeters.</param>
    /// <param name="height">The height of its box.</param>
    /// <param name="adjustments">The adjustments of the geometry that the layout decided.</param>
    internal double GetOverflow(LayoutItem item, double width, double height, IReadOnlyList<double>? adjustments = null)
    {
        if (GetParagraphs(item).Count == 0)
        {
            return 0;
        }

        double rotation = item.Instance.Shape?.Rotation.Degrees ?? 0;
        (width, height) = ShapeTurn.Fit(width, height, rotation);
        RectangleF rectangle = GetRectangle(item, adjustments is not null ? OutputGeometry.Get(item, adjustments) : item.Sloped is { } sloped ? sloped.Geometry : GetGeometry(item), LayoutUnits.ToLength(width), LayoutUnits.ToLength(height));
        TextMargins margins = GetMargins(item);
        (float across, float down) = Math.Abs(TextAlgorithm.GetTurn(item, rotation + GetPathTurn(item))) == 90 ? (rectangle.Height, rectangle.Width) : (rectangle.Width, rectangle.Height);
        across -= margins.Left + margins.Right;
        down -= margins.Top + margins.Bottom;
        (float available, float room) = TextAlgorithm.IsVertical(item) ? (down, across) : (across, down);
        if (available <= 0)
        {
            return double.PositiveInfinity;
        }

        (float needed, bool broken) = Measure(
            item, available, (float)solver.Get(item, ConstraintType.PrimaryFontSize), (float)solver.Get(item, ConstraintType.SecondaryFontSize));
        float excess = needed - room;
        return broken ? double.PositiveInfinity : excess > TolerancePt ? excess : Math.Min(excess, 0);
    }

    private PresetGeometry? GetGeometry(LayoutItem item)
    {
        if (!_geometries.TryGetValue(item, out PresetGeometry? geometry))
        {
            _geometries.Add(item, geometry = OutputGeometry.Get(item));
        }

        return geometry;
    }

    // The box of the text turns with the shape, and a circle may turn the shape or a container of it.
    private static double GetPathTurn(LayoutItem item)
    {
        double turn = 0;
        for (LayoutItem? part = item; part is not null; part = part.Parent)
        {
            turn += part.PathTurn;
        }

        return turn;
    }

    /// <summary>Gets the text rectangle of an item in points: that of its geometry, unless a pyramid gives it another one.</summary>
    internal RectangleF GetRectangle(LayoutItem item, ShapeGeometry? geometry, Length width, Length height)
    {
        if (item.TextInset is { } inset)
        {
            double points = width.Emu / EmuPerPoint;
            return new RectangleF((float)(points * inset), 0, (float)(points * (1 - (2 * inset))), (float)(height.Emu / EmuPerPoint));
        }

        return TextRectangleProvider.Get(geometry, width, height, cancellationToken: cancellationToken);
    }

    /// <summary>Gets the font sizes that the constraints give an item, for paragraphs without and with a bullet.</summary>
    internal (double Primary, double Secondary) GetSizes(LayoutItem item)
    {
        return (solver.Get(item, ConstraintType.PrimaryFontSize), solver.Get(item, ConstraintType.SecondaryFontSize));
    }

    /// <summary>Gets the margins of an item.</summary>
    internal TextMargins GetMargins(LayoutItem item)
    {
        return new TextMargins(Margin(item, ConstraintType.LeftMargin), Margin(item, ConstraintType.TopMargin), Margin(item, ConstraintType.RightMargin), Margin(item, ConstraintType.BottomMargin));
    }

    private float Margin(LayoutItem item, ConstraintType type)
    {
        return (float)Math.Max(0, solver.Get(item, type));
    }

    /// <summary>Gets the height of the text of an item in lines of a width, and whether a word had to be broken; the height says nothing then.</summary>
    /// <remarks>
    /// The search for a scale asks for the same text in many widths. In wider lines a text never needs more of them, and no word is broken that is whole in narrower ones. So a width between two that give the same height
    /// gives it too, and so does one above a width in which every paragraph has one line; and below a width that breaks a word, one is broken. A text without bullets and tabs of twice the size breaks in twice the width
    /// at the same places, so what is known about one size is known about all.
    /// </remarks>
    internal (float Height, bool Broken) Measure(LayoutItem item, float width, float primary, float secondary)
    {
        width = MathF.Round(width, 2);
        if (_known.Exact.TryGetValue((item.Index, width, primary, secondary), out (float Height, bool Broken) known))
        {
            return known;
        }

        bool keepsSizes = item.KeepsTextSize;
        IReadOnlyList<ShownParagraph> shown = GetParagraphs(item);
        TextForm form = keepsSizes ? default : GetForm(item, shown);
        SortedList<double, KnownWidth>? widths = null;
        double unit = form.Scales ? primary : 1;
        if (form.IsPlain)
        {
            (int, float, float) key = form.Scales ? (item.Index, primary >= form.KerningMinSizePt ? 1 : 0, 0) : (item.Index, primary, secondary);
            if (!_known.ByWidth.TryGetValue(key, out widths))
            {
                _known.ByWidth.Add(key, widths = []);
            }

            if (FindBetween(widths, width / unit) is { } same)
            {
                return ((float)(same.Height * unit), same.Broken);
            }
        }

        KnownWidth measured = MeasureLines(item, shown, width, primary, secondary, keepsSizes);
        known = ((float)measured.Height, measured.Broken);
        _known.Exact.Add((item.Index, width, primary, secondary), known);
        widths?.Add(width / unit, measured with { Height = measured.Height / unit });
        return known;
    }

    private TextForm GetForm(LayoutItem item, IReadOnlyList<ShownParagraph> shown)
    {
        if (_known.Forms.TryGetValue(item.Index, out TextForm form))
        {
            return form;
        }

        form = new TextForm(IsPlain: true, Scales: true, KerningMinSizePt: -1);
        foreach (ShownParagraph paragraph in shown)
        {
            IReadOnlyList<LayoutInline> inlines = paragraph.Source.Inlines;
            if (inlines.Count > 1)
            {
                form = default;
                break;
            }

            // Kerning begins at a size, and a bullet has an indent in whole steps.
            float kerning = inlines.Count > 0 ? inlines[0].Style.KerningMinSizePt : form.KerningMinSizePt;
            bool scales = form.Scales && !paragraph.HasBullet && (inlines.Count == 0 || (inlines[0] is LayoutInline.Text run && !run.Value.Contains('\t', StringComparison.Ordinal) && run.Style.SpacingPt == 0))
                && (form.KerningMinSizePt < 0 || kerning == form.KerningMinSizePt);
            form = form with { Scales = scales, KerningMinSizePt = kerning };
        }

        _known.Forms.Add(item.Index, form);
        return form;
    }

    private KnownWidth MeasureLines(LayoutItem item, IReadOnlyList<ShownParagraph> shown, float width, float primary, float secondary, bool keepsSizes)
    {
        bool hasBullets = shown.Any(static paragraph => paragraph.HasBullet);
        LayoutParagraph[] paragraphs = [.. shown.Select(paragraph => Format(item, paragraph, hasBullets, paragraph.HasBullet ? secondary : primary, keepsSizes))];
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(width, Unlimited),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = paragraphs,
        };
        TextLayout layout = _layouts.GetOrLayout(input, fonts(), cancellationToken: cancellationToken);
        // A letter that is wider than the line cannot be divided and counts as broken too (Windows 16.0.20729). Punctuation that hangs over the end of a longer line does not.
        bool isBroken = layout.Lines.Any(line => line.EndReason == LineEndReason.Emergency || (line.Length == 1 && line.Bounds.Width > width + TolerancePt));
        return new KnownWidth(layout.ContentBounds.Height, isBroken, layout.Lines.Count <= shown.Count);
    }

    private static (double Height, bool Broken)? FindBetween(SortedList<double, KnownWidth> widths, double width)
    {
        int next = 0;
        while (next < widths.Count && widths.GetKeyAtIndex(next) < width)
        {
            next++;
        }

        if (next < widths.Count && (widths.GetKeyAtIndex(next) == width || widths.GetValueAtIndex(next).Broken))
        {
            KnownWidth wider = widths.GetValueAtIndex(next);
            return (wider.Height, wider.Broken);
        }

        if (next > 0 && widths.GetValueAtIndex(next - 1) is { Broken: false } narrower
            && (narrower.IsShortest || (next < widths.Count && Math.Abs(widths.GetValueAtIndex(next).Height - narrower.Height) <= SameHeight * narrower.Height)))
        {
            return (narrower.Height, false);
        }

        return null;
    }

    private LayoutParagraph Format(LayoutItem item, ShownParagraph paragraph, bool hasBullets, float size, bool keepsSizes)
    {
        LayoutParagraph source = paragraph.Source;
        LayoutRunStyle end = Resize(source.EndStyle);
        double lineHeight = GetLineHeight(source.Inlines.Count > 0 ? source.Inlines[0].Style : end) / SlideLineHeight;
        LayoutParagraphStyle style = TextAlgorithm.GetStyle(item, paragraph, hasBullets, size);
        return source with
        {
            Style = style with
            {
                LineSpacing = new LayoutSpacing(IsPoints: false, (float)(style.LineSpacing.Value * lineHeight)),
                SpaceAfter = new LayoutSpacing(IsPoints: false, (float)(style.SpaceAfter.Value * lineHeight)),
            },
            Inlines = [.. source.Inlines.Select(inline => inline with { Style = Resize(inline.Style) })],
            EndStyle = end,
            Bullet = paragraph.HasBullet ? new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "\u2022", LogicalText = "\u2022", Style = end } : null,
        };

        LayoutRunStyle Resize(LayoutRunStyle style)
        {
            return keepsSizes ? style : style with { SizePt = size };
        }
    }

    // The height of a line as a part of the font size.
    private double GetLineHeight(LayoutRunStyle style)
    {
        FontMetrics? metrics = fonts().Resolve(new FontRequest(style.Fonts.Latin.Typeface, style.Bold, style.Italic)).Face?.Metrics;
        double height = metrics is { UnitsPerEm: > 0 } ? (metrics.Ascender + Math.Abs((double)metrics.Descender) + metrics.LineGap) / metrics.UnitsPerEm : 0;
        return height is > 0.5 and < 5 ? height : SlideLineHeight;
    }
}

/// <summary>What was measured of the texts of a diagram. A later layout of the same diagram can begin with it.</summary>
internal sealed class MeasuredTexts
{
    internal Dictionary<(int Item, float Width, float Primary, float Secondary), (float Height, bool Broken)> Exact { get; } = [];

    // What is known about a text of one size, by width, for texts whose lines are all alike. A text that only grows with its size has one list for all sizes, with lengths as parts of the size.
    internal Dictionary<(int Item, float Primary, float Secondary), SortedList<double, KnownWidth>> ByWidth { get; } = [];

    internal Dictionary<int, TextForm> Forms { get; } = [];
}

/// <summary>What a text needs in lines of one width.</summary>
/// <param name="Height">The height.</param>
/// <param name="Broken">Whether a word had to be broken.</param>
/// <param name="IsShortest">Whether every paragraph has one line only.</param>
internal readonly record struct KnownWidth(double Height, bool Broken, bool IsShortest);

/// <summary>How the lines of a text depend on its size.</summary>
/// <param name="IsPlain">Whether no paragraph has more than one run.</param>
/// <param name="Scales">Whether the lines only grow with the size.</param>
/// <param name="KerningMinSizePt">The size from which on pairs of letters move together.</param>
internal readonly record struct TextForm(bool IsPlain, bool Scales, float KerningMinSizePt);
