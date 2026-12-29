// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Lengths are float points and angles float radians, the units of layout and of the display list.

/// <summary>What a run whose family lacks the requested style has to do (spec 12 section 4.11, FR-LYT-295, FR-LYT-296).</summary>
/// <param name="Coordinates">The variation instance that carries the style through the axes of a variable face; the default for a static face.</param>
/// <param name="Style">The synthetic style of the glyph run (RR-LYT-008): the stroke width of the bold in em units and the oblique angle in radians.</param>
internal readonly record struct SyntheticSelection(VariationCoordinates Coordinates, SyntheticStyle Style)
{
    /// <summary>
    /// Widens an advance by the stroke strength of the synthetic bold at a size (FR-LYT-295). A zero advance (a combining mark) stays
    /// zero, and a negative one (vertical text) grows downwards.
    /// </summary>
    /// <param name="advancePt">The advance in points.</param>
    /// <param name="sizePt">The em size of the run in points.</param>
    /// <returns>The widened advance in points.</returns>
    internal float Widen(float advancePt, float sizePt)
    {
        return SyntheticStyles.Widen(Style, advancePt, sizePt);
    }
}

/// <summary>
/// Synthetic bold and oblique of layout (spec 12 sections 4.11 and 6.21, T12.12.04). The text of SVG pictures, metafiles and imported PDF pages uses the same ones, so that text looks the
/// same before and after a conversion.
/// </summary>
internal static class SyntheticStyles
{
    /// <summary>
    /// The calibration constant <c>SyntheticBoldStrength</c> in em units (spec 12 section 6.21). PowerPoint 16.118 for macOS strokes 0.02 em + 0.12 pt (T12.25.03): this is
    /// its value at 24 pt, and within 0.1 pt of it from 12 to 40 pt. Not measured on Windows.
    /// </summary>
    internal const float BoldStrength = 0.025f;

    /// <summary>
    /// The calibration constant <c>SyntheticObliqueAngle</c> in degrees (spec 12 section 6.21): a slope of 0.34, measured in PowerPoint 16.118 for macOS (T12.25.03).
    /// Not measured on Windows.
    /// </summary>
    internal const float ObliqueAngleDegrees = 18.77f;

    /// <summary>Gets the style that draws an upright face of normal weight as bold or italic.</summary>
    /// <param name="bold">Whether the bold is imitated.</param>
    /// <param name="italic">Whether the italic is imitated.</param>
    /// <returns>The style.</returns>
    internal static SyntheticStyle Create(bool bold, bool italic)
    {
        return new SyntheticStyle(bold ? BoldStrength : 0f, italic ? ObliqueAngleDegrees * (MathF.PI / 180f) : 0f);
    }

    /// <summary>Widens an advance by the stroke strength of a style at a size, away from zero (FR-LYT-295). A zero advance stays zero.</summary>
    /// <param name="style">The style.</param>
    /// <param name="advance">The advance, in the unit of the size.</param>
    /// <param name="size">The em size of the run.</param>
    /// <returns>The widened advance.</returns>
    internal static float Widen(SyntheticStyle style, float advance, float size)
    {
        return advance == 0f ? advance : advance + MathF.CopySign(style.BoldWidth * size, advance);
    }

    /// <summary>
    /// Decides how a face that lacks a style is given it: a variable face uses its <c>wght</c>, <c>ital</c> or <c>slnt</c> axis, anything
    /// that is left is synthesized and reported with PS1207.
    /// </summary>
    /// <param name="face">The resolved face.</param>
    /// <param name="bold">Whether the run is bold and the face is not (<see cref="FontResolution.SyntheticBold"/>).</param>
    /// <param name="italic">Whether the run is italic and the face is upright (<see cref="FontResolution.SyntheticItalic"/>).</param>
    /// <param name="requested">The typeface the run asked for, for the diagnostic.</param>
    /// <param name="slot">The font slot, for the diagnostic.</param>
    /// <param name="reporter">The reporter, or <see langword="null"/>.</param>
    /// <returns>The selection.</returns>
    internal static SyntheticSelection Select(FontFace face, bool bold, bool italic, string requested, FontSlot slot, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(requested);
        if (!bold && !italic)
        {
            return default;
        }

        VariationCoordinates coordinates = default;
        if (face.Variations is { } space)
        {
            StyleRequestResult applied = space.ForStyle(bold, italic);
            coordinates = applied.Coordinates;
            bold &= !applied.BoldApplied;
            italic &= !applied.ItalicApplied;
        }

        SyntheticStyle style = Create(bold, italic);
        if (!style.IsNone && reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.SyntheticBoldOrItalicUsed))
        {
            // The key is that of FontResolver, so that the resolver and layout report one synthesis once.
            string name = MessageText.Sanitize(requested);
            reporter.Report(
                DiagnosticDescriptors.SyntheticBoldOrItalicUsed,
                arguments:
                [
                    new("requested", name),
                    new("used", MessageText.Sanitize(face.FamilyName)),
                    new("slot", slot.ToString()),
                ],
                deduplicationKey: string.Concat("Font.Substitution@", nameof(SubstitutionReason.SyntheticStyle), "@", slot.ToString(), "@", name));
        }

        return new SyntheticSelection(coordinates, style);
    }
}
