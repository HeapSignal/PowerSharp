// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>The arcs of round joins and caps: they have the points of all their bisections, but are not bisected where these are the same point (FR-DLS-026).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-026")]
public sealed class StrokeJoinsTests
{
    private const int MaxDepth = 12;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(false)]
    [DataRow(true)]
    public void Arc_KeepsThePointsOfAllItsBisections(bool transformed)
    {
        const int Arcs = 60_000;
        var random = new Random(7);
        var sink = new OutlineSink();
        int shortened = 0;
        int whole = 0;
        for (int i = 0; i < Arcs; i++)
        {
            // A quarter of the arcs begins at an axis, where a component turns back.
            double angle = i % 4 == 0 ? random.Next(4) * (Math.PI / 2) : random.NextDouble() * Math.Tau;
            double turn = Math.Min(random.NextDouble() * (Math.PI / 2), Power(random, -16, 0));
            double start = angle - (i % 8 < 4 ? 0 : turn * random.NextDouble());
            (double X, double Y) from = Unit(start);
            (double X, double Y) to = Unit(start + turn);
            double radius = Power(random, -12, 16);
            double cx = Coordinate(random, i);
            double cy = Coordinate(random, i);

            // The sagitta of the last bisection is the tolerance, so that every number of bisections occurs.
            int depth = random.Next(1, MaxDepth + 1);
            double cosine = Math.Min(1.0, (from.X * to.X) + (from.Y * to.Y));
            for (int k = 0; k < depth; k++)
            {
                cosine = Math.Sqrt((1.0 + cosine) * 0.5);
            }

            double tolerance = radius * (1.0 - cosine);
            Matrix3x2 transform = transformed
                ? new Matrix3x2(Factor(random), Factor(random), Factor(random), Factor(random), (float)Coordinate(random, i), (float)Coordinate(random, i))
                : Matrix3x2.Identity;
            var expected = new List<(int X, int Y)>();
            Bisect(expected, transform, cx, cy, radius, from, to, Depth(radius, tolerance, from, to));

            var points = new ArrayBufferWriter<Vector2>();
            var contours = new ArrayBufferWriter<FlatSubpath>();
            sink.Begin(points, contours, transform);
            StrokeJoins.Arc(sink, cx, cy, radius, from.X, from.Y, to.X, to.Y, tolerance);
            long added = sink.Added;
            var actual = new List<(int X, int Y)>();
            foreach (Vector2 point in sink.Open)
            {
                actual.Add(Bits(point));
            }

            CollectionAssert.AreEqual(expected, actual, $"{i}: ({cx:R}, {cy:R}) {radius:R} {from} {to} {transform}");
            if (added < 1 << Depth(radius, tolerance, from, to))
            {
                shortened++;
            }
            else
            {
                whole++;
            }
        }

        // Both kinds are there.
        Assert.IsGreaterThan(Arcs / 20, shortened);
        Assert.IsGreaterThan(Arcs / 20, whole);
    }

    [TestMethod]
    [DataRow(1e-3f)]
    [DataRow(1e-9f)]
    [DataRow(1e-15f)]
    [DataRow(1e-20f)]
    public void PointsOfAJoin_AreBoundedByThoseItKeeps(float tolerance)
    {
        var sink = new OutlineSink();
        sink.Begin(new ArrayBufferWriter<Vector2>(), new ArrayBufferWriter<FlatSubpath>(), Matrix3x2.Identity);
        double length = Math.Sqrt((30.0 * 30.0) + (39.0 * 39.0));

        StrokeJoins.Vertex(sink, new Vector2(30, 40), 0.6, 0.8, 50, 30 / length, 39 / length, length, corner: false, new StrokeGeometry(0.025, StrokeJoin.Round, 4f, tolerance));

        // At most two arcs of four points on each side of a kept one, and those at the axes.
        Assert.IsLessThanOrEqualTo((16 * sink.Open.Length) + 20, sink.Added);
    }

    [TestMethod]
    public void StrokeWithin_ChecksOncePerManyPoints_AndCountsThoseThatRepeat()
    {
        Path path = Curves();
        var style = new StrokeStyle(0.05f, StrokeCap.Round, StrokeJoin.Round);
        var counts = new List<long>();

        _ = Stroker.StrokeWithin(path, style, 1e-15f, null, new ArrayBufferWriter<Vector2>(), new ArrayBufferWriter<FlatSubpath>(), counts.Add);

        Assert.IsGreaterThan(10, counts.Count);
        Assert.IsGreaterThan(0, counts[0]);
        Assert.IsLessThanOrEqualTo(OutlineSink.PointsPerCheck, counts[0]);
    }

    [TestMethod]
    public void StrokeWithin_EndsAtTheCheckThatThrows()
    {
        Path path = Curves();
        var style = new StrokeStyle(0.05f, StrokeCap.Round, StrokeJoin.Round);
        var points = new ArrayBufferWriter<Vector2>();
        int checks = 0;

        Assert.ThrowsExactly<OperationCanceledException>(() => Stroker.StrokeWithin(path, style, 1e-15f, null, points, new ArrayBufferWriter<FlatSubpath>(), _ =>
        {
            checks++;
            throw new OperationCanceledException();
        }));

        Assert.AreEqual(1, checks);

        // The stroker can be used again.
        Path expected = Stroker.Stroke(path, style, 0.1f);
        Assert.IsGreaterThan(0, expected.Points.Length);
    }

    private static Path Curves()
    {
        PathBuilder builder = new PathBuilder().MoveTo(Vector2.Zero);
        for (int i = 0; i < 4; i++)
        {
            builder.CubicTo(new Vector2(60 + i, 5), new Vector2(-20, 70 + i), new Vector2(30 + i, 40 - i));
        }

        return builder.Close().ToPath();
    }

    private static int Depth(double radius, double tolerance, (double X, double Y) from, (double X, double Y) to)
    {
        double cosine = Math.Min(1.0, (from.X * to.X) + (from.Y * to.Y));
        int depth = 0;
        while (depth < MaxDepth && radius * (1.0 - Math.Sqrt((1.0 + cosine) * 0.5)) > tolerance)
        {
            cosine = Math.Sqrt((1.0 + cosine) * 0.5);
            depth++;
        }

        return depth;
    }

    private static void Bisect(List<(int X, int Y)> kept, in Matrix3x2 m, double cx, double cy, double radius, (double X, double Y) from, (double X, double Y) to, int depth)
    {
        if (depth == 0)
        {
            double x = cx + (to.X * radius);
            double y = cy + (to.Y * radius);
            (int X, int Y) point = m.IsIdentity
                ? Bits(new Vector2((float)x, (float)y))
                : Bits(new Vector2((float)(((x * m.M11) + (y * m.M21)) + m.M31), (float)(((x * m.M12) + (y * m.M22)) + m.M32)));
            if (kept.Count == 0 || kept[^1] != point)
            {
                kept.Add(point);
            }

            return;
        }

        (double X, double Y) middle = Normalize(from.X + to.X, from.Y + to.Y);
        Bisect(kept, m, cx, cy, radius, from, middle, depth - 1);
        Bisect(kept, m, cx, cy, radius, middle, to, depth - 1);
    }

    private static (int X, int Y) Bits(Vector2 point)
    {
        return (BitConverter.SingleToInt32Bits(point.X), BitConverter.SingleToInt32Bits(point.Y));
    }

    private static (double X, double Y) Unit(double angle)
    {
        return Normalize(Math.Cos(angle), Math.Sin(angle));
    }

    private static (double X, double Y) Normalize(double x, double y)
    {
        double length = Math.Sqrt((x * x) + (y * y));
        return (x / length, y / length);
    }

    private static double Power(Random random, double low, double high)
    {
        return Math.Pow(10.0, low + (random.NextDouble() * (high - low)));
    }

    private static float Factor(Random random)
    {
        return (float)(Power(random, -3, 3) * (random.Next(2) == 0 ? -1 : 1));
    }

    private static double Coordinate(Random random, int index)
    {
        return (index % 5) switch
        {
            0 => 0.0,

            // At the border between two roundings.
            1 => (float)Power(random, -6, 6) * (1.0 + (1.0 / (1 << 25))),
            _ => (float)(Power(random, -6, 12) * (random.Next(2) == 0 ? -1 : 1)),
        };
    }
}
