// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>What the numbers of a picture mean (ITU-T H.273).</summary>
/// <param name="Primaries">The code of the color primaries.</param>
/// <param name="Transfer">The code of the transfer characteristics.</param>
/// <param name="Matrix">The code of the matrix coefficients.</param>
/// <param name="FullRange">Whether black and white are the least and the greatest number.</param>
internal readonly record struct AvifColor(int Primaries, int Transfer, int Matrix, bool FullRange);

/// <summary>The decoded planes of an item, which can be a grid of coded pictures.</summary>
internal sealed class AvifPicture
{
    internal required int Width { get; init; }

    internal required int Height { get; init; }

    internal required int BitDepth { get; init; }

    internal required int SubsamplingX { get; init; }

    internal required int SubsamplingY { get; init; }

    /// <summary>Gets the planes: Y, or Y, U and V.</summary>
    internal required Av1Plane[] Planes { get; init; }

    internal required AvifColor Color { get; init; }

    /// <summary>Gets or sets what is damaged, or <see langword="null"/>.</summary>
    internal string? Damage { get; set; }

    /// <summary>Gets or sets the rows above the first damage.</summary>
    internal required int IntactRows { get; set; }
}

/// <summary>Turns rows of a picture into RGB or into opacity.</summary>
/// <remarks>Chroma samples lie between the luma samples; they are interpolated with weights of 3 and 1 in each direction.</remarks>
internal sealed class AvifRowConverter
{
    private readonly AvifPicture _picture;
    private readonly int _peak;
    private readonly double _lumaScale;
    private readonly double _lumaZero;
    private readonly double _chromaScale;
    private readonly double _redV;
    private readonly double _greenU;
    private readonly double _greenV;
    private readonly double _blueU;
    private readonly int[] _u;
    private readonly int[] _v;

    /// <summary>Creates a converter.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="color">What its numbers mean.</param>
    /// <param name="peak">The number that stands for white in the result.</param>
    internal AvifRowConverter(AvifPicture picture, AvifColor color, int peak)
    {
        _picture = picture;
        _peak = peak;
        int most = (1 << picture.BitDepth) - 1;
        int unit = 1 << (picture.BitDepth - 8);
        _lumaZero = color.FullRange ? 0 : 16 * unit;
        _lumaScale = (double)peak / (color.FullRange ? most : 219 * unit);
        _chromaScale = (double)peak / (color.FullRange ? most : 224 * unit);
        (double red, double blue) = GetWeights(color);
        double green = 1 - red - blue;
        _redV = 2 * (1 - red);
        _blueU = 2 * (1 - blue);
        _greenU = -2 * blue * (1 - blue) / green;
        _greenV = -2 * red * (1 - red) / green;
        IsIdentity = color.Matrix == 0;
        IsYcgco = color.Matrix == 8;
        int width = picture.Planes.Length > 1 ? picture.Width : 0;
        _u = new int[width];
        _v = new int[width];
    }

    private bool IsIdentity { get; }

    private bool IsYcgco { get; }

    /// <summary>Tells whether the matrix is one that is known.</summary>
    internal static bool IsSupported(AvifPicture picture, AvifColor color)
    {
        return picture.Planes.Length == 1 || color.Matrix switch
        {
            0 => picture.SubsamplingX == 0 && picture.SubsamplingY == 0,
            1 or 2 or 4 or 5 or 6 or 7 or 8 or 9 => true,
            _ => false,
        };
    }

    /// <summary>Converts a row to RGBA with four numbers for each pixel; the fourth is left as it is.</summary>
    internal void ReadRow(int y, Span<ushort> rgba)
    {
        ReadOnlySpan<ushort> luma = _picture.Planes[0].GetRow(y)[.._picture.Width];
        if (_picture.Planes.Length == 1)
        {
            for (int x = 0; x < luma.Length; x++)
            {
                ushort gray = ToSample((luma[x] - _lumaZero) * _lumaScale);
                rgba[x * 4] = gray;
                rgba[(x * 4) + 1] = gray;
                rgba[(x * 4) + 2] = gray;
            }

            return;
        }

        Interpolate(_picture.Planes[1], y, _u);
        Interpolate(_picture.Planes[2], y, _v);
        double middle = 16 << (_picture.BitDepth - 1);
        double chromaScale = _chromaScale / 16;
        for (int x = 0; x < luma.Length; x++)
        {
            double level = (luma[x] - _lumaZero) * _lumaScale;
            double red;
            double green;
            double blue;
            if (IsIdentity)
            {
                // The planes are green, blue and red.
                green = level;
                blue = ((_u[x] / 16.0) - _lumaZero) * _lumaScale;
                red = ((_v[x] / 16.0) - _lumaZero) * _lumaScale;
            }
            else
            {
                double u = (_u[x] - middle) * chromaScale;
                double v = (_v[x] - middle) * chromaScale;
                if (IsYcgco)
                {
                    green = level + u;
                    blue = level - u - v;
                    red = level - u + v;
                }
                else
                {
                    red = level + (_redV * v);
                    green = level + (_greenU * u) + (_greenV * v);
                    blue = level + (_blueU * u);
                }
            }

            rgba[x * 4] = ToSample(red);
            rgba[(x * 4) + 1] = ToSample(green);
            rgba[(x * 4) + 2] = ToSample(blue);
        }
    }

    /// <summary>Reads a row of the first plane as opacity into the fourth number of each pixel.</summary>
    internal void ReadAlpha(int y, Span<ushort> rgba)
    {
        ReadOnlySpan<ushort> luma = _picture.Planes[0].GetRow(y)[.._picture.Width];
        for (int x = 0; x < luma.Length; x++)
        {
            rgba[(x * 4) + 3] = ToSample((luma[x] - _lumaZero) * _lumaScale);
        }
    }

    private static (double Red, double Blue) GetWeights(AvifColor color)
    {
        return color.Matrix switch
        {
            1 => (0.2126, 0.0722),
            4 => (0.30, 0.11),
            7 => (0.212, 0.087),
            9 => (0.2627, 0.0593),
            _ => (0.299, 0.114),
        };
    }

    private ushort ToSample(double value)
    {
        return (ushort)Math.Clamp(value + 0.5, 0, _peak);
    }

    // Gives sixteen times the chroma of each pixel.
    private void Interpolate(Av1Plane plane, int y, Span<int> target)
    {
        int subX = _picture.SubsamplingX;
        int subY = _picture.SubsamplingY;
        int row = y >> subY;
        int other = subY == 0 ? row : Math.Clamp(row + ((y & 1) != 0 ? 1 : -1), 0, plane.Height - 1);
        ReadOnlySpan<ushort> near = plane.GetRow(row);
        ReadOnlySpan<ushort> far = plane.GetRow(other);
        if (subX == 0)
        {
            for (int x = 0; x < target.Length; x++)
            {
                target[x] = ((3 * near[x]) + far[x]) * 4;
            }

            return;
        }

        int last = near.Length - 1;
        for (int x = 0; x < target.Length; x++)
        {
            int column = x >> 1;
            int next = Math.Clamp(column + ((x & 1) != 0 ? 1 : -1), 0, last);
            target[x] = (3 * ((3 * near[column]) + far[column])) + (3 * near[next]) + far[next];
        }
    }
}
