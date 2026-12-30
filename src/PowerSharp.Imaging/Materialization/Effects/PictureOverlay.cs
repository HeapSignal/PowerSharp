// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>
/// The blend mode <c>over</c> of a <c>fillOverlay</c> of a picture as PowerPoint for Windows computes it (P5 of spec 10 section 6.14). It works on premultiplied
/// values, as the overlay of two opaque pictures would: an opaque paint gives the overlay of W3C Compositing and Blending, and a translucent paint makes the
/// picture lighter where it is dark and harder where it is light.
/// </summary>
internal static class PictureOverlay
{
    /// <summary>Blends one channel. The alpha of the result is <c>a_s + a_b (1 - a_s)</c>.</summary>
    /// <param name="source">The premultiplied channel of the paint, from 0 to 1.</param>
    /// <param name="alphaS">The alpha of the paint, from 0 to 1.</param>
    /// <param name="backdrop">The premultiplied channel of the picture, from 0 to 1.</param>
    /// <param name="alphaB">The alpha of the picture, from 0 to 1.</param>
    /// <returns>The premultiplied channel of the result, from 0 to the alpha of the result.</returns>
    internal static double Blend(double source, double alphaS, double backdrop, double alphaB)
    {
        double blended = backdrop <= 0.5
            ? (2 * backdrop * (1 - alphaS + source)) + (source * (1 - alphaB))
            : 1 - (2 * (1 - backdrop) * (1 - source));
        return Math.Clamp(blended, 0, alphaS + (alphaB * (1 - alphaS)));
    }
}
