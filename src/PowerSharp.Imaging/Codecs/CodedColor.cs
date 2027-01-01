// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>The way to sRGB for pictures that name their color space with the numbers of ITU-T H.273. The decisions are those for a cICP chunk of PNG (FR-IMG-220).</summary>
internal static class CodedColor
{
    /// <summary>The number of primaries or transfer characteristics that a file does not state.</summary>
    internal const int Unspecified = 2;

    /// <summary>Creates the transform, or returns <see langword="null"/> when the samples stay as they are.</summary>
    /// <param name="primaries">The code of the color primaries.</param>
    /// <param name="transfer">The code of the transfer characteristics.</param>
    /// <param name="peak">The brightest luminance in cd/m², or <see langword="null"/> for that of the transfer characteristics.</param>
    /// <param name="black">The darkest luminance in cd/m².</param>
    /// <param name="gray">Whether the picture has no color.</param>
    /// <param name="request">The request of the decode, which gets PS1404 for numbers that are not known.</param>
    /// <param name="format">The format, for the location of the diagnostic.</param>
    internal static PngColorTransform? CreateTransform(int primaries, int transfer, double? peak, double black, bool gray, DecodeRequest request, ImageFormat format)
    {
        // Unspecified primaries and transfer are those of sRGB.
        int code = primaries == Unspecified ? 1 : primaries;
        if (request.Options.Color == ColorConversion.None)
        {
            return null;
        }

        if (code is < 0 or > byte.MaxValue || !PngTransfer.TryGetPrimaries((byte)code, out PngChromaticities chromaticities))
        {
            Ignore();
            return null;
        }

        double[] matrix = PngTransfer.ToSrgbPrimaries(chromaticities);
        switch (transfer == Unspecified ? 13 : transfer)
        {
            case 1 or 6 or 13 or 14 or 15:
                return PngTransfer.IsIdentity(matrix) ? null : new PngSdrTransform(linearTransfer: false, matrix, gray);
            case 8:
                return new PngSdrTransform(linearTransfer: true, matrix, gray);
            case 16 or 18:
                bool hlg = transfer == 18;
                double brightest = Math.Max(peak ?? (hlg ? 1000.0 : PngTransfer.PqPeak), black + 1.0);
                return new PngHdrTransform(hlg, matrix, black, brightest, request.Options.ToneMapping == HdrToneMapping.Clip, gray);
            default:
                Ignore();
                return null;
        }

        void Ignore()
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, new DiagnosticLocation(PartName: format.ToString()), deduplicationKey: "ignored:nclx");
        }
    }
}
