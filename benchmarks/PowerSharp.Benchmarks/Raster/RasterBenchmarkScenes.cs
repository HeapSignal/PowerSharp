// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// The pages of the raster benchmarks (T25.16.01, TR-RAS-014), as display lists, so that only the rasterizer is measured: the typical slide of NFR-DLS-001, a slide of effects and a page
/// of text. They are built in code and are the same on every machine; no font or picture of the computer is used.
/// </summary>
public static class RasterBenchmarkScenes
{
    /// <summary>The shapes of the slide of effects (NFR-RAS-003).</summary>
    public const int EffectShapes = 10;

    /// <summary>The glyphs of the page of text (NFR-RAS-011).</summary>
    public const int TextGlyphs = 3_000;

    /// <summary>The faces of the page of text.</summary>
    public const int TextFaces = 4;

    private const float SlideWidth = 960f;
    private const float SlideHeight = 540f;
    private const float EffectRadius = 10f;

    private static readonly float[] s_textSizes = [9f, 10f, 11f, 12f, 14f, 16f, 18f, 20f, 24f, 28f];

    /// <summary>Gets the smallest size of the page of text, in points.</summary>
    public static float SmallestText => s_textSizes[0];

    /// <summary>Gets the largest size of the page of text, in points.</summary>
    public static float LargestText => s_textSizes[^1];

    /// <summary>Builds the typical slide: 40 shapes, 2 pictures and 500 glyphs.</summary>
    /// <returns>The page.</returns>
    public static DisplayList Typical()
    {
        return TypicalSlideScene.Build();
    }

    /// <summary>Builds the slide of effects: ten rounded shapes, each with an outer shadow of 10 points of blur and a glow of 10 points.</summary>
    /// <returns>The page.</returns>
    public static DisplayList Effects()
    {
        var builder = new DisplayListBuilder(new SizeF(SlideWidth, SlideHeight), background: new ColorF(1f, 1f, 1f, 1f));
        var effects = EffectStack.Create(
            new GlowEffect(new ColorF(1f, 0.6f, 0f, 0.6f), EffectRadius),
            new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), EffectRadius, 6f, MathF.PI / 4f));
        PathId shape = builder.AddPath(RoundRectangle(140f, 180f, 20f));

        // A layer without bounds has the size of the page; the scenes of slides give them.
        var bounds = new RectangleF(0f, 0f, 140f, 180f);
        for (int i = 0; i < EffectShapes; i++)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(40f + ((i % 5) * 185f), 50f + ((i / 5) * 250f)));
            builder.PushLayer(new LayerParams(1f, isolated: true, effects: effects, bounds: bounds));
            builder.FillPath(shape, builder.AddPaint(new SolidPaint(new ColorF(0.1f * i, 0.45f, 0.9f - (0.08f * i), 1f))));
            builder.PopLayer();
            builder.PopTransform();
        }

        return builder.Build();
    }

    /// <summary>Builds the page of text: lines of 9 to 28 points in four faces.</summary>
    /// <param name="glyphs">The number of glyphs.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphs"/> is below 1, or does not fit on the page.</exception>
    public static DisplayList Text(int glyphs = TextGlyphs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(glyphs, 1);
        var builder = new DisplayListBuilder(new SizeF(SlideWidth, SlideHeight), background: new ColorF(1f, 1f, 1f, 1f));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1f)));
        BenchmarkGlyphFace[] faces = [new(0), new(1), new(2), new(3)];
        uint next = 17;
        float y = 0f;
        for (int line = 0; glyphs > 0; line++)
        {
            float size = s_textSizes[line % s_textSizes.Length];
            y += size * 1.15f;
            if (y > SlideHeight)
            {
                throw new ArgumentOutOfRangeException(nameof(glyphs), glyphs, "The text does not fit on the page.");
            }

            float advance = BenchmarkGlyphFace.AdvanceEm * size;
            int count = Math.Min(glyphs, (int)((SlideWidth - 40f) / advance));
            glyphs -= count;
            uint[] ids = new uint[count];
            float[] advances = new float[count];
            var clusters = new GlyphCluster[count];
            for (int i = 0; i < count; i++)
            {
                // The letters of a text repeat; a small linear generator chooses among those of an alphabet.
                next = (next * 1_103_515_245u) + 12_345u;
                ids[i] = 'a' + ((next >> 16) % 26);
                advances[i] = advance;
                clusters[i] = new GlyphCluster(i, 1);
            }

            string text = string.Create(count, ids, static (span, source) =>
            {
                for (int i = 0; i < span.Length; i++)
                {
                    span[i] = (char)source[i];
                }
            });
            var run = GlyphRun.Create(faces[line % TextFaces], size, ids, GlyphPositions.FromAdvances(advances), new PointF(20f, y), GlyphOrientation.Horizontal, 0, "en-US", text, clusters);
            builder.DrawGlyphRun(builder.AddGlyphRun(run), paint);
        }

        return builder.Build();
    }

    /// <summary>Creates a managed backend that gives the pictures of the typical slide.</summary>
    /// <returns>The backend.</returns>
    public static ManagedRasterBackend CreateBackend()
    {
        return new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = Pictures.Shared });
    }

    /// <summary>Gives a rounded rectangle at the origin.</summary>
    private static Path RoundRectangle(float width, float height, float radius)
    {
        const float Kappa = 0.5522848f;
        float control = radius * (1f - Kappa);
        return new PathBuilder()
            .MoveTo(new Vector2(radius, 0f))
            .LineTo(new Vector2(width - radius, 0f))
            .CubicTo(new Vector2(width - control, 0f), new Vector2(width, control), new Vector2(width, radius))
            .LineTo(new Vector2(width, height - radius))
            .CubicTo(new Vector2(width, height - control), new Vector2(width - control, height), new Vector2(width - radius, height))
            .LineTo(new Vector2(radius, height))
            .CubicTo(new Vector2(control, height), new Vector2(0f, height - control), new Vector2(0f, height - radius))
            .LineTo(new Vector2(0f, radius))
            .CubicTo(new Vector2(0f, control), new Vector2(control, 0f), new Vector2(radius, 0f))
            .Close()
            .ToPath();
    }

    /// <summary>The two pictures of the typical slide, decoded: 640 x 480 pixels each, so that decoding is not part of a render.</summary>
    [SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "There is one object, which lives as long as the process.")]
    internal sealed class Pictures : IImageMaterializer
    {
        private const int Width = 640;
        private const int Height = 480;

        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        private readonly byte[] _pixels = new byte[Width * Height * 4];

        private Pictures()
        {
            for (int i = 0; i < _pixels.Length; i += 4)
            {
                int x = (i / 4) % Width;
                int y = i / 4 / Width;
                _pixels[i] = (byte)(x * 255 / Width);
                _pixels[i + 1] = (byte)(y * 255 / Height);
                _pixels[i + 2] = (byte)((x ^ y) & 255);
                _pixels[i + 3] = 255;
            }
        }

        /// <summary>Gets the pictures.</summary>
        internal static Pictures Shared { get; } = new();

        /// <inheritdoc />
        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            // The caller gives the pixels back, as those of the decoders.
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(_pixels.Length);
            _pixels.CopyTo(buffer.Span);
            return new MaterializedImage(buffer, new Size2I(Width, Height), Width * 4);
        }
    }
}
