// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>The rectangles and stops of EMF+ gradient brushes (T29.14.02, FR-SVG-121 to FR-SVG-124, section 6.8). What they look like is in <see cref="EmfSceneTests"/>.</summary>
[TestClass]
public sealed class EmfGradientWriterTests
{
    private static readonly GradientStops s_redBlue = EmfScene.Stops((0f, 0xFF0000), (1f, 0x0000FF));

    [TestMethod]
    public void Remap_WidensWithTheLastColors()
    {
        // The gradient is the middle half of the new range.
        List<(float Position, uint Color)> stops = EmfGradientWriter.Remap([s_redBlue[0], s_redBlue[1]], -0.5, 1.5, 1f);
        (float, uint)[] expected = [(0f, 0xFFFF0000), (0.25f, 0xFFFF0000), (0.75f, 0xFF0000FF), (1f, 0xFF0000FF)];
        CollectionAssert.AreEqual(expected, stops);
    }

    [TestMethod]
    public void Remap_AddsNothingToAFullRangeAndMultipliesTheAlpha()
    {
        List<(float Position, uint Color)> stops = EmfGradientWriter.Remap([s_redBlue[0], s_redBlue[1]], 0, 1, 0.5f);
        (float, uint)[] expected = [(0f, 0x80FF0000), (1f, 0x800000FF)];
        CollectionAssert.AreEqual(expected, stops);
    }

    [TestMethod]
    [DataRow(ExtendMode.Pad)]
    [DataRow(ExtendMode.Repeat)]
    [DataRow(ExtendMode.Reflect)]
    public void Linear_HasTheColorOfEveryPoint(ExtendMode extend)
    {
        var paint = new LinearGradientPaint(new PointF(10f, 20f), new PointF(40f, 60f), s_redBlue, extend, transform: new Matrix3x2(1.5f, 0.2f, -0.3f, 0.8f, 7f, -4f));
        var area = new RectangleF(-50f, -30f, 200f, 150f);
        byte[] brush = EmfGradientWriter.Linear(paint, area, 1f)!;
        _ = Matrix3x2.Invert(paint.Transform, out Matrix3x2 inverse);
        for (int i = 0; i < 200; i++)
        {
            var point = new Vector2(-50f + (i * 37 % 200), -30f + (i * 53 % 150));

            // How far along the line from (10, 20) to (40, 60), whose length is 50.
            var p = Vector2.Transform(point, inverse);
            double t = (((p.X - 10.0) * 30) + ((p.Y - 20.0) * 40)) / 2500;
            t = extend switch
            {
                ExtendMode.Pad => Math.Clamp(t, 0, 1),
                ExtendMode.Repeat => t - Math.Floor(t),
                _ => 1 - Math.Abs(1 - (t - (2 * Math.Floor(t / 2)))),
            };

            // At the seams of a repeated gradient rounding decides.
            if (extend != ExtendMode.Repeat || t is > 0.01 and < 0.99)
            {
                Assert.AreEqual(t, Blue(brush, point), 0.006, $"{point}");
            }
        }
    }

    [TestMethod]
    [DataRow(0xFFFF0000u, 0x800000FFu, 0x000000FFu, AlphaInterpolation.Premultiplied, false)]
    [DataRow(0xFFFF0000u, 0x800000FFu, 0x000000FFu, AlphaInterpolation.Premultiplied, true)]
    [DataRow(0xFFFF0000u, 0x800000FFu, 0x000000FFu, AlphaInterpolation.Straight, false)]
    [DataRow(0xFFFF0000u, 0x800000FFu, 0x000000FFu, AlphaInterpolation.Straight, true)]
    [DataRow(0x00FF0000u, 0xFF0000FFu, 0x4000FF00u, AlphaInterpolation.Premultiplied, false)]
    [DataRow(0x00FF0000u, 0xFF0000FFu, 0x4000FF00u, AlphaInterpolation.Premultiplied, true)]
    [DataRow(0x00FF0000u, 0xFF0000FFu, 0x4000FF00u, AlphaInterpolation.Straight, false)]
    [DataRow(0x00FF0000u, 0xFF0000FFu, 0x4000FF00u, AlphaInterpolation.Straight, true)]
    [DataRow(0xFFFF0000u, 0x0000FF00u, 0xFF0000FFu, AlphaInterpolation.Premultiplied, false)]
    [DataRow(0xFFFF0000u, 0x0000FF00u, 0xFF0000FFu, AlphaInterpolation.Premultiplied, true)]
    [DataRow(0xFFFF0000u, 0x0000FF00u, 0xFF0000FFu, AlphaInterpolation.Straight, false)]
    [DataRow(0xFFFF0000u, 0x0000FF00u, 0xFF0000FFu, AlphaInterpolation.Straight, true)]
    [DataRow(0xFF0000FFu, 0x00FF0000u, 0xC0FF0000u, AlphaInterpolation.Premultiplied, false)]
    [DataRow(0xFF0000FFu, 0x00FF0000u, 0xC0FF0000u, AlphaInterpolation.Premultiplied, true)]
    [DataRow(0xFF0000FFu, 0x00FF0000u, 0xC0FF0000u, AlphaInterpolation.Straight, false)]
    [DataRow(0xFF0000FFu, 0x00FF0000u, 0xC0FF0000u, AlphaInterpolation.Straight, true)]
    public void Linear_LooksTheSame_HoweverAPlayerInterpolatesColorsWithAlpha(uint first, uint second, uint third, AlphaInterpolation alpha, bool premultipliedPlayer)
    {
        static ColorF Color(uint argb)
        {
            return new(((argb >> 16) & 255) / 255f, ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, (argb >> 24) / 255f);
        }

        var stops = GradientStops.Create([new GradientStop(0f, Color(first)), new GradientStop(0.4f, Color(second)), new GradientStop(1f, Color(third))]);
        var paint = new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 0f), stops, alphaInterpolation: alpha);
        byte[] brush = EmfGradientWriter.Linear(paint, new RectangleF(0f, 0f, 100f, 10f), 1f)!;
        float Single(int at)
        {
            return BinaryPrimitives.ReadSingleLittleEndian(brush.AsSpan(at));
        }

        int count = BinaryPrimitives.ReadInt32LittleEndian(brush.AsSpan(72));
        GradientStop[] written = [.. Enumerable.Range(0, count).Select(i => new GradientStop(
            (Single(16) + (Single(76 + (4 * i)) * Single(24))) / 100f, Color(BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(76 + (4 * count) + (4 * i))))))];
        for (int i = 0; i <= 200; i++)
        {
            double[] expected = OverWhite(stops.AsSpan(), i / 200.0, alpha == AlphaInterpolation.Premultiplied);
            double[] actual = OverWhite(written, i / 200.0, premultipliedPlayer);
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(expected[c], actual[c], 3, $"Channel {c} at {i / 200.0}");
            }
        }
    }

    // A gradient whose colors are premultiplied before they are interpolated, over white at t.
    private static double[] OverWhite(ReadOnlySpan<GradientStop> stops, double t, bool premultiplied)
    {
        int i = 1;
        while (i < stops.Length - 1 && stops[i].Offset < t)
        {
            i++;
        }

        (GradientStop a, GradientStop b) = (stops[i - 1], stops[i]);
        double f = b.Offset > a.Offset ? Math.Clamp((t - a.Offset) / (b.Offset - a.Offset), 0, 1) : 1;
        double alpha = ((1 - f) * a.Color.A) + (f * b.Color.A);
        double Channel(double from, double to)
        {
            double seen = premultiplied ? ((1 - f) * from * a.Color.A) + (f * to * b.Color.A) : (((1 - f) * from) + (f * to)) * alpha;
            return 255 * (seen + 1 - alpha);
        }

        return [Channel(a.Color.R, b.Color.R), Channel(a.Color.G, b.Color.G), Channel(a.Color.B, b.Color.B)];
    }

    [TestMethod]
    public void Linear_RefusesWhatHasNoDirection()
    {
        var area = new RectangleF(0f, 0f, 10f, 10f);
        Assert.IsNull(EmfGradientWriter.Linear(new LinearGradientPaint(new PointF(1f, 1f), new PointF(1f, 1f), s_redBlue), area, 1f));
        Assert.IsNull(EmfGradientWriter.Linear(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), s_redBlue, transform: new Matrix3x2(1f, 1f, 1f, 1f, 0f, 0f)), area, 1f));
    }

    [TestMethod]
    [DataRow("linear-pad", 4u, 0)]
    [DataRow("radial", 3u, 0)]
    [DataRow("rect", 3u, 0)]
    [DataRow("shape", 2u, 0)]
    public void Brush_IsOfTheKindOfTheGradient(string name, uint kind, int unused)
    {
        Assert.AreEqual(0, unused);
        using var scene = new EmfScene(white: false);
        PowerSharp.Graphics.Paths.Path path = EmfScene.Rectangle(10f, 10f, 100f, 60f);
        Paint paint = name switch
        {
            "linear-pad" => new LinearGradientPaint(new PointF(20f, 0f), new PointF(80f, 0f), s_redBlue),
            "radial" => new RadialGradientPaint(new PointF(60f, 40f), 0f, new PointF(60f, 40f), 30f, s_redBlue),
            "rect" => new RectGradientPaint(new RectangleF(60f, 40f, 0f, 0f), new RectangleF(10f, 10f, 100f, 60f), s_redBlue),
            _ => new ShapeGradientPaint(scene.Builder.AddPath(path), new RectangleF(60f, 40f, 0f, 0f), s_redBlue),
        };
        scene.Fill(path, paint);
        EmfFile file = scene.Write(EmfMode.EmfPlusOnly);
        EmfFileRecord brush = file.OfType(0x4008).First(r => ((r.Flags >> 8) & 0x7F) == 1);

        // The first part of a large object has its total size before it.
        Assert.AreEqual(kind, brush.U32((brush.Flags & 0x8000) != 0 ? 8 : 4));
        Assert.AreEqual(kind == 2 ? 1 : 0, scene.Result!.RasterIslands);
    }

    // Evaluates a linear gradient brush ([MS-EMFPLUS] section 2.2.2.24) at a point: the share of blue.
    private static double Blue(byte[] brush, Vector2 point)
    {
        float F(int at)
        {
            return BinaryPrimitives.ReadSingleLittleEndian(brush.AsSpan(at));
        }

        Assert.AreEqual(4u, BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(4)));
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(8));
        uint wrap = BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(12));
        Assert.AreEqual(2u, flags & 2);
        _ = Matrix3x2.Invert(new Matrix3x2(F(48), F(52), F(56), F(60), F(64), F(68)), out Matrix3x2 inverse);
        double t = (Vector2.Transform(point, inverse).X - F(16)) / F(24);
        double cycle = Math.Floor(t);
        t -= cycle;
        if (wrap is 1 or 3 && (long)cycle % 2 != 0)
        {
            t = 1 - t;
        }

        if ((flags & 4) == 0)
        {
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(32));
            uint end = BinaryPrimitives.ReadUInt32LittleEndian(brush.AsSpan(36));
            return ((start & 255) + (t * ((end & 255) - (double)(start & 255)))) / 255;
        }

        int count = BinaryPrimitives.ReadInt32LittleEndian(brush.AsSpan(72));
        int i = 1;
        while (i < count - 1 && F(76 + (4 * i)) < t)
        {
            i++;
        }

        double from = F(76 + (4 * (i - 1)));
        double to = F(76 + (4 * i));
        double a = brush[76 + (4 * count) + (4 * (i - 1))];
        double b = brush[76 + (4 * count) + (4 * i)];
        return (a + ((b - a) * (to > from ? (t - from) / (to - from) : 0))) / 255;
    }

}
