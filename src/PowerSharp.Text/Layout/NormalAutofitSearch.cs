// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Fractions of font sizes and line spacing.

/// <summary>Finds the font scale and the line spacing reduction at which text fits (chapter 12 section 6.13.1, FR-LYT-261, FR-LYT-262).</summary>
/// <remarks>
/// The steps are those that PowerPoint 16.0 build 20729 for Windows took while lines were added to 28 pt text (docs/research/layout-calibration/autofit.md). It takes 20 % off the line spacing at every
/// scale below 92.5 %, also where 10 % would have been enough. The last step was not reached; it goes on in the distance of the others.
/// </remarks>
internal static class NormalAutofitSearch
{
    /// <summary>Gets the font scales and line spacing reductions in the order in which they are tried (<c>AutofitSteps</c>).</summary>
    internal static ReadOnlySpan<(float FontScale, float LineSpacingReduction)> Steps => s_steps;

    private static readonly (float FontScale, float LineSpacingReduction)[] s_steps =
    [
        (1, 0),
        (1, 0.1f),
        (0.925f, 0.1f),
        (0.925f, 0.2f),
        (0.85f, 0.2f),
        (0.775f, 0.2f),
        (0.7f, 0.2f),
        (0.625f, 0.2f),
        (0.55f, 0.2f),
        (0.475f, 0.2f),
        (0.4f, 0.2f),
        (0.325f, 0.2f),
        (0.25f, 0.2f),
    ];

    /// <summary>Tries the steps in their order.</summary>
    /// <param name="fits">Tells whether the text fits with a font scale and a reduction.</param>
    /// <returns>The first step at which the text fits, else the last one with <c>Fits</c> <see langword="false"/>.</returns>
    internal static (float FontScale, float LineSpacingReduction, bool Fits) Find(Func<float, float, bool> fits)
    {
        ArgumentNullException.ThrowIfNull(fits);
        foreach ((float scale, float reduction) in Steps)
        {
            if (fits(scale, reduction))
            {
                return (scale, reduction, true);
            }
        }

        return (Steps[^1].FontScale, Steps[^1].LineSpacingReduction, false);
    }
}
#pragma warning restore PSR003
