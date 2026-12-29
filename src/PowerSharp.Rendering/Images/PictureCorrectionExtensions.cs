// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Images;

/// <summary>Editing the corrections of a picture (spec 10 FR-FMT-170).</summary>
public static class PictureCorrectionExtensions
{
    /// <summary>
    /// Applies corrections to the original image of a picture and shows the result, as one change. The original stays in the file, so that the corrections can be changed again without loss. See
    /// <see cref="PictureCorrectionEditor"/>, which does the same for the picture of a fill.
    /// </summary>
    /// <param name="frame">The picture.</param>
    /// <param name="corrections">The corrections, which take the place of all that the picture has. Neutral ones bring the original back.</param>
    /// <param name="services">The services, or <see langword="null"/> for those of this package.</param>
    /// <param name="cancellationToken">Cancels the work; the picture is then unchanged.</param>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> or <paramref name="corrections"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A correction is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The picture is not part of a presentation, or its corrections cannot be edited: it shows an SVG image, has a visible artistic effect or removed
    /// background, or has corrections but not the original.</exception>
    /// <exception cref="FeatureNotSupportedException">The services have no image processing service.</exception>
    /// <exception cref="PowerSharpException">The original image cannot be decoded.</exception>
    public static void SetPictureCorrections(this PictureShape frame, PictureCorrectionValues corrections, LayoutServices? services = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(corrections);
        Presentation presentation = frame.Presentation ?? throw new InvalidOperationException("The picture is not part of a presentation, so it has no image collection.");
        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip.WithPictureCorrections(corrections, presentation, CroppedAreaRemover.Require(services), cancellationToken) };
    }
}
