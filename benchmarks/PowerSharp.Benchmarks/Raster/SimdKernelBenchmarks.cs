// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// The compositing kernels and the gradients of each width on rows of 1,920 pixels, against the scalar ones (T25.17.04, NFR-RAS-009). The kernels run at every width on every computer; only
/// those that the processor has are timed, because the others are emulated.
/// </summary>
public static class SimdKernelBenchmarks
{
    /// <summary>How much faster than the scalar path the kernels of 256 bits have to be.</summary>
    public const double RequiredSpeedup = 2.5;

    /// <summary>The pixels of a row.</summary>
    public const int RowPixels = 1920;

    private static readonly string[] s_operations = ["source-over of a colour", "source-over of a row", "coverage-multiply", "mask-multiply", "linear gradient", "radial gradient"];

    /// <summary>Gets the names of the operations.</summary>
    public static IReadOnlyList<string> Operations => s_operations;

    /// <summary>Gets the widths that the processor has, beside the scalar kernels.</summary>
    /// <returns>128, 256 and 512, as far as the hardware goes.</returns>
    public static IReadOnlyList<int> Widths()
    {
        int widest = RasterSimd.Automatic.Width;
        return [.. ((int[])[128, 256, 512]).Where(width => width <= widest)];
    }

    /// <summary>Creates an operation on rows.</summary>
    /// <param name="operation">One of <see cref="Operations"/>.</param>
    /// <param name="width">0 for the scalar kernels, or 128, 256 or 512.</param>
    /// <returns>What runs the operation on a given number of rows.</returns>
    /// <exception cref="ArgumentException"><paramref name="operation"/> is not one of <see cref="Operations"/>.</exception>
    public static Action<int> Create(string operation, int width)
    {
        var random = new Random(251_704);
        byte[] row = new byte[RowPixels * 4];
        byte[] source = new byte[RowPixels * 4];
        byte[] mask = new byte[RowPixels];
        random.NextBytes(source);
        random.NextBytes(mask);
        for (int i = 0; i < source.Length; i++)
        {
            source[i] = Math.Min(source[i], source[i | 3]);
        }

        var simd = RasterSimd.Select(width);
        SimdKernelSet kernels = simd.Kernels;
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0.2f, 0f, 1f)), new GradientStop(0.4f, new ColorF(0f, 0.7f, 0.3f, 0.6f)), new GradientStop(1f, new ColorF(0.1f, 0f, 1f, 1f))]);
        return operation switch
        {
            "source-over of a colour" => Rows(() => SpanKernels.SourceOverSolid(kernels, row, 60, 90, 30, 128)),
            "source-over of a row" => Rows(() => SpanKernels.SourceOverRow(kernels, row, source, 200)),
            "coverage-multiply" => Rows(() => SpanKernels.Multiply(kernels, row, 250)),
            "mask-multiply" => Rows(() => SpanKernels.MultiplyMask(kernels, row, mask)),
            "linear gradient" => Gradient(new LinearGradientPaint(new PointF(100f, 0f), new PointF(1800f, 700f), stops)),
            "radial gradient" => Gradient(new RadialGradientPaint(new PointF(900f, 500f), 20f, new PointF(960f, 540f), 900f, stops)),
            _ => throw new ArgumentException("The operation is not known: " + operation, nameof(operation)),
        };

        Action<int> Gradient(Paint paint)
        {
            if (!ShaderFactory.TryCreate(paint, Matrix3x2.Identity, simd, out SpanSource shaded) || shaded.Shader is not { } shader)
            {
                throw new InvalidOperationException("The paint has no shader.");
            }

            int y = 0;
            return Rows(() => shader.Shade(0, y++ % 1080, row));
        }

        static Action<int> Rows(Action run)
        {
            return rows =>
            {
                for (int i = 0; i < rows; i++)
                {
                    run();
                }
            };
        }
    }

    /// <summary>Times every operation at every width that the processor has.</summary>
    /// <param name="runs">The timed runs of each.</param>
    /// <param name="rows">The rows of a run.</param>
    /// <returns>One result for each operation and width.</returns>
    public static IReadOnlyList<KernelResult> Measure(int runs = 25, int rows = 2_000)
    {
        List<KernelResult> results = [];
        foreach (string operation in s_operations)
        {
            Action<int> scalar = Create(operation, 0);
            foreach (int width in Widths())
            {
                Action<int> wide = Create(operation, width);
                (double slow, double fast) = RasterTimer.Compare(runs, () => scalar(rows), () => wide(rows));
                results.Add(new KernelResult(operation, width, slow * 1e6 / rows, fast * 1e6 / rows));
            }
        }

        return results;
    }
}

/// <summary>The time of a row with the scalar kernels and with those of a width.</summary>
/// <param name="Operation">What was done.</param>
/// <param name="Width">The width of the vectors in bits.</param>
/// <param name="ScalarNanoseconds">The time of a row with the scalar kernels.</param>
/// <param name="Nanoseconds">The time of a row with the vectors.</param>
public sealed record KernelResult(string Operation, int Width, double ScalarNanoseconds, double Nanoseconds)
{
    /// <summary>Gets how many times faster the vectors are.</summary>
    public double Speedup => Nanoseconds > 0 ? ScalarNanoseconds / Nanoseconds : 0.0;

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"NFR-RAS-009 {Operation}, {Width} bits: {Nanoseconds:0} ns a row against {ScalarNanoseconds:0} ns, {Speedup:0.00} times as fast");
    }
}
