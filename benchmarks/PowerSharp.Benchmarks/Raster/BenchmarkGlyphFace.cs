// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// A face whose glyphs cost about as much as those of a text font: a bowl of two curved contours of twelve segments and a stem, whose widths and heights follow the glyph ID and the
/// variant. The boxes of the test faces have a few straight edges, so that a cache of their masks would save less than it does for real text.
/// </summary>
internal sealed class BenchmarkGlyphFace : IFontFaceRef
{
    /// <summary>The advance of every glyph, in em units.</summary>
    internal const float AdvanceEm = 0.5f;

    private const int Segments = 12;

    // The sines of the multiples of 30 degrees; the cosine is the sine three places further.
    private static readonly float[] s_sines = [0f, 0.5f, 0.8660254f, 1f, 0.8660254f, 0.5f, 0f, -0.5f, -0.8660254f, -1f, -0.8660254f, -0.5f];

    private readonly int _variant;

    internal BenchmarkGlyphFace(int variant)
    {
        _variant = variant;
        string family = "PowerSharp Benchmark " + (char)('A' + variant);
        Program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.UTF8.GetBytes(family));
        Identity = FontFaceIdentity.ForProgram(family, FontFaceIdentity.RegularWeight, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, Program);
    }

    /// <inheritdoc />
    public FontFaceIdentity Identity { get; }

    /// <inheritdoc />
    public int UnitsPerEm => 1000;

    /// <inheritdoc />
    public int GlyphCount => 128;

    /// <inheritdoc />
    public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

    /// <inheritdoc />
    public FontProgram Program { get; }

    /// <inheritdoc />
    public Path GetOutline(uint glyphId)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphId, (uint)GlyphCount);
        float height = 0.42f + (0.04f * (glyphId % 7));
        float weight = 0.05f + (0.012f * _variant);
        float half = 0.17f + (0.01f * (glyphId % 5));
        var builder = new PathBuilder();
        var center = new Vector2(0.05f + half, height / 2f);
        Ring(builder, center, new Vector2(half, height / 2f), 1);
        Ring(builder, center, new Vector2(half - weight, (height / 2f) - weight), -1);

        float left = (glyphId & 1) == 0 ? 0.05f : 0.05f + (2f * half) - weight;
        float top = (glyphId & 2) == 0 ? height : 0.7f;
        builder.MoveTo(new Vector2(left, 0f))
            .LineTo(new Vector2(left + weight, 0f))
            .LineTo(new Vector2(left + weight, top))
            .LineTo(new Vector2(left, top))
            .Close();
        return builder.ToPath();
    }

    /// <inheritdoc />
    public float GetHorizontalAdvance(uint glyphId)
    {
        return AdvanceEm;
    }

    /// <inheritdoc />
    public float GetVerticalAdvance(uint glyphId)
    {
        return 1f;
    }

    // An ellipse of quadratic curves, whose control points are where the tangents of neighbouring points meet.
    private static void Ring(PathBuilder builder, Vector2 center, Vector2 radii, int direction)
    {
        // The tangents of two points of the circle, 30 degrees apart, meet at (p + q) / (1 + cos 30).
        const float Middle = 0.5358984f;
        builder.MoveTo(center + (radii * Unit(0)));
        for (int i = 0; i < Segments; i++)
        {
            Vector2 from = Unit(i * direction);
            Vector2 to = Unit((i + 1) * direction);
            builder.QuadTo(center + (radii * (from + to) * Middle), center + (radii * to));
        }

        builder.Close();
    }

    private static Vector2 Unit(int step)
    {
        int index = ((step % Segments) + Segments) % Segments;
        return new Vector2(s_sines[(index + 3) % Segments], s_sines[index]);
    }
}
