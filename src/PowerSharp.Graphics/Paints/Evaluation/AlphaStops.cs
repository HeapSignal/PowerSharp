// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// Rewrites the stops of a gradient for formats that cannot say how color and alpha are interpolated together (<see cref="AlphaInterpolation"/>):
/// SVG and XPS interpolate the straight color, and players of EMF+ do one or the other.
/// </summary>
/// <remarks>
/// Only a segment whose ends differ in color and in alpha needs work. With premultiplied colors a transparent end takes the color of the other end along the whole
/// segment, so it is written with that color; every other segment is bisected until the interpolation between the stops misses the gradient by less than
/// <see cref="Tolerance"/> of a channel as it is seen, which is the error of the color times the alpha.
/// </remarks>
internal static class AlphaStops
{
    /// <summary>The largest error of a channel times the alpha that is left: half a step of 8 bits.</summary>
    internal const double Tolerance = 0.5 / 255.0;

    private const int MaxStops = 1024;
    private const int MaxDepth = 7;
    private const int Samples = 3;

    /// <summary>Gives stops that show the gradient when a reader interpolates the straight color and the alpha, each on its own.</summary>
    /// <param name="stops">The stops of the paint.</param>
    /// <param name="space">The space of the interpolation, which the reader uses too.</param>
    /// <param name="alphaInterpolation">How the paint interpolates.</param>
    /// <returns><paramref name="stops"/> itself when it does so already.</returns>
    internal static GradientStops ToStraight(GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        return alphaInterpolation == AlphaInterpolation.Straight ? stops : Rewrite(stops, space, premultiplied: true);
    }

    /// <summary>Gives stops that show the gradient when a reader interpolates straight colors and also when it interpolates premultiplied ones.</summary>
    /// <param name="stops">The stops of the paint.</param>
    /// <param name="space">The space of the interpolation, which the reader uses too.</param>
    /// <param name="alphaInterpolation">How the paint interpolates.</param>
    /// <returns><paramref name="stops"/> itself when it does so already.</returns>
    internal static GradientStops ToEither(GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        return Rewrite(stops, space, alphaInterpolation == AlphaInterpolation.Premultiplied);
    }

    private static GradientStops Rewrite(GradientStops stops, GradientSpace space, bool premultiplied)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        var result = new List<GradientStop>(all.Length * 2);
        for (int i = 1; i < all.Length; i++)
        {
            GradientStop from = all[i - 1];
            GradientStop to = all[i];
            bool differs = to.Offset > from.Offset && from.Color.A != to.Color.A && !SameColor(from.Color, to.Color);
            GradientStop start = differs && premultiplied && from.Color.A <= 0f ? new GradientStop(from.Offset, Transparent(to.Color)) : from;
            GradientStop end = differs && premultiplied && to.Color.A <= 0f ? new GradientStop(to.Offset, Transparent(from.Color)) : to;

            // A transparent stop between two segments has the color of each on its side.
            if (result.Count == 0 || !result[^1].Equals(start))
            {
                result.Add(start);
            }

            if (differs)
            {
                Refine(new Segment(start, end, space == GradientSpace.LinearSrgb, premultiplied), 0.0, 1.0, 0, result, MaxStops - (all.Length - i));
            }

            result.Add(end);
        }

        return result.Count <= 1 || (result.Count == all.Length && CollectionsMarshal.AsSpan(result).SequenceEqual(all))
            ? stops
            : GradientStops.Create([.. result]);
    }

    private static ColorF Transparent(ColorF color)
    {
        return new ColorF(color.R, color.G, color.B, 0f);
    }

    private static bool SameColor(ColorF a, ColorF b)
    {
        return a.R == b.R && a.G == b.G && a.B == b.B;
    }

    private static void Refine(in Segment segment, double from, double to, int depth, List<GradientStop> result, int budget)
    {
        if (depth >= MaxDepth || result.Count >= budget || segment.Error(from, to) <= Tolerance)
        {
            return;
        }

        double middle = (from + to) / 2.0;
        Refine(segment, from, middle, depth + 1, result, budget);
        if (result.Count >= budget)
        {
            return;
        }

        result.Add(segment.At(middle));
        Refine(segment, middle, to, depth + 1, result, budget);
    }

    // A color of the working space with its alpha.
    private readonly record struct Rgba(double R, double G, double B, double A)
    {
        public static Rgba Mix(Rgba a, Rgba b, double f, bool premultiplied)
        {
            double wa = 1.0 - f;
            double wb = f;
            double alpha = (wa * a.A) + (wb * b.A);
            if (premultiplied && alpha > 0.0)
            {
                wa *= a.A / alpha;
                wb *= b.A / alpha;
            }

            return new Rgba((wa * a.R) + (wb * b.R), (wa * a.G) + (wb * b.G), (wa * a.B) + (wb * b.B), alpha);
        }
    }

    private readonly struct Segment
    {
        private readonly GradientStop _from;
        private readonly GradientStop _to;
        private readonly Rgba _start;
        private readonly Rgba _end;
        private readonly bool _linear;
        private readonly bool _premultiplied;

        public Segment(GradientStop from, GradientStop to, bool linear, bool premultiplied)
        {
            _from = from;
            _to = to;
            _linear = linear;
            _premultiplied = premultiplied;
            _start = Decode(from.Color);
            _end = Decode(to.Color);
        }

        public GradientStop At(double f)
        {
            Rgba color = Encode(Rgba.Mix(_start, _end, f, _premultiplied));
            return new GradientStop(
                (float)(_from.Offset + ((_to.Offset - (double)_from.Offset) * f)), new ColorF((float)color.R, (float)color.G, (float)color.B, (float)Math.Clamp(color.A, 0.0, 1.0)));
        }

        // The largest error between two stops of the gradient for a reader that interpolates in the other way.
        public double Error(double from, double to)
        {
            var a = Rgba.Mix(_start, _end, from, _premultiplied);
            var b = Rgba.Mix(_start, _end, to, _premultiplied);
            double worst = 0.0;
            for (int i = 1; i <= Samples; i++)
            {
                double t = (double)i / (Samples + 1);
                Rgba exact = Encode(Rgba.Mix(_start, _end, from + ((to - from) * t), _premultiplied));
                Rgba read = Encode(Rgba.Mix(a, b, t, !_premultiplied));
                double color = Math.Max(Math.Abs(exact.R - read.R), Math.Max(Math.Abs(exact.G - read.G), Math.Abs(exact.B - read.B)));
                worst = Math.Max(worst, color * exact.A);
            }

            return worst;
        }

        private Rgba Decode(ColorF color)
        {
            return _linear
                ? new Rgba(SrgbTransfer.Decode(color.R), SrgbTransfer.Decode(color.G), SrgbTransfer.Decode(color.B), color.A)
                : new Rgba(color.R, color.G, color.B, color.A);
        }

        private Rgba Encode(Rgba color)
        {
            return _linear ? new Rgba(SrgbTransfer.Encode(color.R), SrgbTransfer.Encode(color.G), SrgbTransfer.Encode(color.B), color.A) : color;
        }
    }
}
