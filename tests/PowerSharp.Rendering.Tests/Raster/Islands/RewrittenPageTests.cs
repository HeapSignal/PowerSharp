// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using BlendMode = PowerSharp.Graphics.Layers.BlendMode;
using ImageFormat = PowerSharp.Graphics.Images.ImageFormat;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>Pages whose blends and composite operators became islands look like the pages themselves (FR-DLS-073, FR-DLS-076).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RewrittenPageTests
{
    private const int Width = 200;
    private const int Height = 100;

    // Pages of the generator below. Those with effects had up to 340 wrong pixels: the blurs in an island saw content that a layer around it cuts away on the page.
    [TestMethod]
    [Requirement("FR-DLS-076")]
    [Requirement("FR-RAS-261")]
    [DataRow("blend", 4, 9, 18, 61)]
    [DataRow("blend+effect", 32, 37, 38, 145, 155, 191)]
    [DataRow("blend+mask", 14, 17, 26, 50)]
    [DataRow("blend+operator", 2, 9, 33, 41)]
    public void APageWithIslands_LooksAsBefore(string kind, params int[] seeds)
    {
        foreach (int seed in seeds)
        {
            var builder = new DisplayListBuilder(new SizeF(Width, Height));
            new Scene(seed, kind).Draw(builder);
            int different = Differ(builder.Build(), 3);

            Assert.AreEqual(0, different, string.Create(CultureInfo.InvariantCulture, $"Page {seed}: {different} pixels differ."));
        }
    }

    private static int Differ(DisplayList page, int tolerance)
    {
        FallbackPlan plan = FallbackPlanner.Plan(page, (BackendCapabilities)~0 & ~(BackendCapabilities.BlendModes | BackendCapabilities.CompositeOperators));
        using var pictures = new Pictures();
        DisplayList rewritten = pictures.Resolve(FallbackRewriter.Rewrite(plan, new PlannerOptions { IslandDpi = 72f }));
        byte[] expected = Pixels(page, null);
        byte[] actual = Pixels(rewritten, pictures);
        int different = 0;
        for (int i = 0; i < expected.Length; i += 4)
        {
            bool same = true;
            for (int c = 0; c < 4; c++)
            {
                same &= Math.Abs(expected[i + c] - actual[i + c]) <= tolerance;
            }

            different += same ? 0 : 1;
        }

        return different;
    }

    private static byte[] Pixels(DisplayList page, IImageMaterializer? images)
    {
        using RasterImage image = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = images }).Rasterize(page, new PixelSize(Width, Height), CancellationToken.None);
        using RasterImage rgba = PowerSharp.Imaging.Processing.PixelConverter.Convert(image, PixelFormat.Rgba32Premultiplied);
        byte[] result = new byte[4 * Width * Height];
        for (int y = 0; y < Height; y++)
        {
            rgba.GetRowSpan(y)[..(4 * Width)].CopyTo(result.AsSpan(4 * Width * y));
        }

        return result;
    }

    // Renders the islands of a rewritten page and puts pictures in their place.
    private sealed class Pictures : IImageMaterializer, IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        private readonly Dictionary<BlobId, RasterIsland> _islands = [];

        public DisplayList Resolve(DisplayList page)
        {
            DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object> old = page.Resources;
            object[] images = new object[old.ImageCount];
            for (int i = 0; i < images.Length; i++)
            {
                images[i] = old.Images[new ImageId(i)];
                if (images[i] is IslandImageResource island)
                {
                    var id = BlobId.Compute([(byte)i, (byte)(i >> 8)]);
                    RasterIsland rendered = island.Render(new ManagedRasterBackend());
                    _islands[id] = rendered;
                    images[i] = ImageResource.CreateRaster(id, ImageFormat.Png, rendered.PixelSize, 72f, 72f, ImageColorSpace.Srgb, null, new RectangleF(0f, 0f, 1f, 1f));
                }
            }

            var resources = new DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object>(old.Paths, old.Paints, old.Strokes, ResourceTable.Create<ImageId, object>(images), old.GlyphRuns, old.SubLists, old.Links, old.Tags);
            return new DisplayList(page.PageSize, page.Background, page.Info, [.. page.Commands], [], resources, page.Payloads);
        }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            RasterIsland island = _islands[image.Source];
            RentedBuffer<byte> copy = _budget.Buffers.Rent<byte>(island.Image.Stride * island.PixelSize.Height);
            island.Image.Pixels[..(island.Image.Stride * island.PixelSize.Height)].CopyTo(copy.Span);
            return new MaterializedImage(copy, island.PixelSize, island.Image.Stride);
        }

        public void Dispose()
        {
            foreach (RasterIsland island in _islands.Values)
            {
                island.Dispose();
            }

            _budget.Dispose();
        }
    }

    // Random pages with fixed seeds.
    private sealed class Scene(int seed, string kind)
    {
        private static readonly BlendMode[] s_modes = [BlendMode.Multiply, BlendMode.Screen, BlendMode.Difference, BlendMode.Darken, BlendMode.Lighten];
        private static readonly CompositeOperator[] s_operators = [CompositeOperator.DestinationOut, CompositeOperator.SourceAtop, CompositeOperator.Xor, CompositeOperator.DestinationIn];

        private uint _state = (uint)((seed * 7919) + 17);

        public void Draw(DisplayListBuilder builder)
        {
            Fill(builder, 0f, 0f, Width, Height, new ColorF(1f, 0.9f, 0.7f, 1f));
            for (int i = 0; i < 3; i++)
            {
                Shape(builder);
            }

            for (int i = 0; i < 3; i++)
            {
                Layer(builder, 0);
                Shape(builder);
            }
        }

        private int Next(int limit)
        {
            _state = (_state * 1664525u) + 1013904223u;
            return (int)((_state >> 8) % (uint)limit);
        }

        private void Shape(DisplayListBuilder builder)
        {
            float x = Next(140), y = Next(60), width = 20 + Next(50), height = 15 + Next(30);
            Fill(builder, x, y, width, height, new ColorF(Next(5) / 4f, Next(5) / 4f, Next(5) / 4f, Next(3) == 0 ? 0.5f : 1f));
        }

        private void Layer(DisplayListBuilder builder, int depth, bool isolated = false)
        {
            bool effects = kind == "blend+effect" && Next(3) == 0;
            bool operators = kind == "blend+operator" && isolated && Next(3) == 0;
            SoftMask? mask = null;
            if (kind == "blend+mask" && Next(3) == 0)
            {
                DisplayListBuilder content = builder.BeginSubList();
                for (int i = 0; i < 3; i++)
                {
                    Shape(content);
                }

                mask = SoftMask.CreateAlpha(content.EndSubList());
            }

            EffectStack? stack = !effects ? null : EffectStack.Create([Next(3) switch { 0 => new BlurEffect(4f, true), 1 => new GlowEffect(new ColorF(1f, 0f, 0f, 0.8f), 6f), _ => new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.8f), 3f, 8f, 0.8f) }]);
            PathId? clip = Next(4) == 0 ? builder.AddPath(Rectangle(Next(60), Next(30), 100, 60)) : null;
            var parameters = new LayerParams(
                Next(3) == 0 ? 0.5f : 1f,
                !operators && Next(2) == 0 ? s_modes[Next(s_modes.Length)] : BlendMode.Normal,
                Next(3) == 0,
                clip,
                mask,
                stack,
                null,
                operators ? s_operators[Next(s_operators.Length)] : CompositeOperator.SourceOver);
            builder.PushLayer(parameters);
            int items = 1 + Next(3);
            for (int i = 0; i < items; i++)
            {
                if (depth < 3 && Next(2) == 0)
                {
                    if (Next(4) == 0)
                    {
                        DisplayListBuilder list = builder.BeginSubList();
                        Shape(list);
                        Layer(list, depth + 1, isolated || parameters.Isolated);
                        builder.DrawList(list.EndSubList(), Matrix3x2.Identity);
                    }
                    else
                    {
                        Layer(builder, depth + 1, isolated || parameters.Isolated);
                    }
                }
                else
                {
                    Shape(builder);
                }
            }

            builder.PopLayer();
        }

        private static Path Rectangle(float x, float y, float width, float height)
        {
            return new PathBuilder().MoveTo(new Vector2(x, y)).LineTo(new Vector2(x + width, y)).LineTo(new Vector2(x + width, y + height)).LineTo(new Vector2(x, y + height)).Close().ToPath();
        }

        private static void Fill(DisplayListBuilder builder, float x, float y, float width, float height, ColorF color)
        {
            builder.FillPath(builder.AddPath(Rectangle(x, y, width, height)), builder.AddPaint(new SolidPaint(color)));
        }
    }
}
