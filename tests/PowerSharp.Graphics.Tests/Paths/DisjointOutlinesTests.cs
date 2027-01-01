// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>The quick look at outlines says only what the subdivision of <see cref="SweepLine"/> says too.</summary>
[TestClass]
public sealed class DisjointOutlinesTests
{
    [TestMethod]
    public void OutlinesApart_WindOnce()
    {
        Assert.IsTrue(WindOnce(Square(0, 0, 10)));
        Assert.IsTrue(WindOnce(Square(0, 0, 10), Square(20, 0, 10)));
        Assert.IsTrue(WindOnce(Square(0, 0, 10), Reversed(Square(2, 2, 6))), "A hole");
        Assert.IsTrue(WindOnce(Square(0, 0, 10), Reversed(Square(2, 2, 6)), Square(4, 4, 2)), "An island in a hole");
        Assert.IsTrue(WindOnce(Polygon(new(0, 0), new(5, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0))), "A point on an edge and the start again at the end");
        Assert.IsTrue(WindOnce(Polygon(new Vector2(3, 3)), Square(0, 0, 10)), "A point");
        Assert.IsTrue(WindOnce());
    }

    [TestMethod]
    public void OutlinesThatMeetOrLieInEachOther_AreLeftToTheSubdivision()
    {
        Assert.IsFalse(WindOnce(Square(0, 0, 10), Square(2, 2, 6)), "The same direction");
        Assert.IsFalse(WindOnce(Square(0, 0, 10), Square(5, 5, 10)), "They cross");
        Assert.IsFalse(WindOnce(Square(0, 0, 10), Square(10, 0, 10)), "A common edge");
        Assert.IsFalse(WindOnce(Square(0, 0, 10), Square(10, 10, 10)), "A common corner");
        Assert.IsFalse(WindOnce(Square(0, 0, 10), Square(0, 0, 10)), "Twice the same");
        Assert.IsFalse(WindOnce(Polygon(new(0, 0), new(10, 10), new(10, 0), new(0, 10))), "An outline that crosses itself");
        Assert.IsFalse(WindOnce(Polygon(new(0, 0), new(10, 0), new(5, 0), new(5, 9))), "An edge that goes back on the one before");
        Assert.IsFalse(WindOnce(Polygon(new(0, 0), new(10, 0))), "No area");
        Assert.IsFalse(WindOnce(Polygon(new(0, 0), new(float.NaN, 0), new(5, 5))), "No number");
        Assert.IsFalse(WindOnce(Polygon(new(0, 0), new(3e9f, 0), new(5, 5))), "Outside the grid");
    }

    [TestMethod]
    public void AtTheEndsOfTheGrid_TheArithmeticHolds()
    {
        const int End = SweepLine.MaxGridCoordinate;
        Vector2[] outer = [new(-End, -End), new(End, -End), new(End, End), new(-End, End)];
        Assert.IsTrue(WindOnce(outer));
        Assert.IsTrue(WindOnce(outer, Reversed(Square(-100, -100, 200))));
        Assert.IsFalse(WindOnce(outer, Square(-100, -100, 200)));
    }

    // Few grid steps between the vertices: the rounding moves edges onto each other and closes regions in most of the trials.
    [TestMethod]
    public void WhatWindsOnce_HasNoOtherWindingInTheSubdivision()
    {
        var random = new Random(70201);
        int found = 0;
        int nested = 0;
        for (int trial = 0; trial < 60_000; trial++)
        {
            int size = random.Next(6, 60);
            Vector2[][] polygons = [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => Star(random, size))];
            if (!WindOnce(polygons))
            {
                continue;
            }

            found++;
            nested += polygons.Length > 1 ? 1 : 0;
            foreach (SweepEdge edge in Split(polygons))
            {
                Assert.IsTrue(edge.WindingLeft is >= -1 and <= 1 && edge.WindingRight is >= -1 and <= 1, $"Trial {trial}: {edge}");
            }
        }

        Assert.IsGreaterThan(5_000, found);
        Assert.IsGreaterThan(500, nested);
    }

    [TestMethod]
    public void WhatTheSubdivisionFinds_IsNeverDenied()
    {
        // Outlines of few points cross, touch and hold each other in every way.
        var random = new Random(70202);
        int overlaps = 0;
        for (int trial = 0; trial < 20_000; trial++)
        {
            int size = random.Next(3, 20);
            Vector2[][] polygons = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ =>
                Enumerable.Range(0, random.Next(1, 6)).Select(_ => new Vector2(random.Next(0, size), random.Next(0, size))).ToArray())];
            if (Split(polygons).Any(static e => Math.Abs(e.WindingLeft) > 1 || Math.Abs(e.WindingRight) > 1))
            {
                overlaps++;
                Assert.IsFalse(WindOnce(polygons), $"Trial {trial}");
            }
        }

        Assert.IsGreaterThan(1_000, overlaps);
    }

    // A polygon around a point, with its corners at growing angles and any distance; in either direction.
    private static Vector2[] Star(Random random, int size)
    {
        var centre = new Vector2(random.Next(0, size), random.Next(0, size));
        int corners = random.Next(3, 14);
        float radius = (random.NextSingle() * size) + 1f;
        var star = new Vector2[corners];
        for (int i = 0; i < corners; i++)
        {
            (float sin, float cos) = MathF.SinCos(2f * MathF.PI * i / corners);
            star[i] = centre + (new Vector2(cos, sin) * radius * (0.3f + (0.7f * random.NextSingle())));
        }

        return random.Next(2) == 0 ? star : Reversed(star);
    }

    private static Vector2[] Polygon(params Vector2[] points)
    {
        return points;
    }

    private static Vector2[] Square(float x, float y, float size)
    {
        return [new(x, y), new(x + size, y), new(x + size, y + size), new(x, y + size)];
    }

    private static Vector2[] Reversed(Vector2[] polygon)
    {
        return [.. Enumerable.Reverse(polygon)];
    }

    private static bool WindOnce(params Vector2[][] polygons)
    {
        (Vector2[] points, FlatSubpath[] runs) = Flat(polygons);
        return DisjointOutlines.WindOnce(points, runs, 1f);
    }

    private static SweepEdge[] Split(Vector2[][] polygons)
    {
        (Vector2[] points, FlatSubpath[] runs) = Flat(polygons);
        var edges = new ArrayBufferWriter<SweepEdge>();
        SweepLine.Split(points, runs, 1f, edges);
        return edges.WrittenSpan.ToArray();
    }

    private static (Vector2[] Points, FlatSubpath[] Runs) Flat(Vector2[][] polygons)
    {
        var points = new List<Vector2>();
        var runs = new List<FlatSubpath>();
        foreach (Vector2[] polygon in polygons)
        {
            runs.Add(new FlatSubpath(points.Count, polygon.Length, IsClosed: true));
            points.AddRange(polygon);
        }

        return ([.. points], [.. runs]);
    }
}
