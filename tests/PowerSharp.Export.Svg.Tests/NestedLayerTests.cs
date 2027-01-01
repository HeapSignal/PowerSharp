// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Export.Svg.Tests.Emf;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using BlendMode = PowerSharp.Graphics.Layers.BlendMode;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>Layers in layers: the written file, read back, looks like the page that the raster backend draws (FR-SVG-041, FR-SVG-128, FR-DLS-076).</summary>
[TestClass]
public sealed class NestedLayerTests
{
    private const int Width = 200;
    private const int Height = 100;

    // Pages of the generator below. SVG 2 was wrong on all of them: a picture of a layer with a blend mode had no backdrop, and a group with an opacity, a mask or a filter hid the page from the blends in it.
    [TestMethod]
    [Requirement("FR-SVG-041")]
    [Requirement("FR-DLS-076")]
    [DataRow("blend", 4, 9, 18, 61)]
    [DataRow("blend+effect", 1, 16, 33, 39)]
    [DataRow("blend+mask", 14, 17, 26, 50)]
    [DataRow("blend+operator", 2, 9, 33, 41)]
    public void ALayerInALayer_LooksAsOnThePage(string kind, params int[] seeds)
    {
        foreach (string format in new[] { "svg2", "svg11", "emf", "gdi" })
        {
            foreach (int seed in seeds)
            {
                int different = Differ(
                    format,
                    builder =>
                    {
                        new Scene(seed, kind).Draw(builder);
                        return builder;
                    });

                // The sides of shapes are smoothed by the reader of the file and by the writer of the picture, which are not the same.
                Assert.IsLessThanOrEqualTo(40, different, string.Create(CultureInfo.InvariantCulture, $"{format}, page {seed}: {different} pixels differ."));
            }
        }
    }

    // The number of pixels that differ by more than 24 levels from all pixels around them on the page.
    private static int Differ(string format, Func<DisplayListBuilder, DisplayListBuilder> draw)
    {
        DisplayList page;
        DisplayList read;
        using var blobs = new BlobStore();
        if (format.StartsWith("svg", StringComparison.Ordinal))
        {
            var scene = new SvgPictureScene { Profile = format == "svg2" ? SvgProfile.Svg2 : SvgProfile.Svg11 };
            _ = draw(scene.Builder);
            string body = scene.Emit();
            page = scene.Page!;
            for (int i = scene.Written.Count; i > 0; i--)
            {
                body = body.Replace("base64,IMG" + i.ToString(CultureInfo.InvariantCulture) + "\"", "base64," + Convert.ToBase64String(scene.Written[i - 1]) + "\"", StringComparison.Ordinal);
            }

            string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"200pt\" height=\"100pt\" viewBox=\"0 0 200 100\">" + body + "</svg>";
            read = SvgDocument.Load(Encoding.UTF8.GetBytes(svg), new SvgLoadOptions())
                .Interpret(new SvgInterpretOptions { Blobs = blobs, Rasterizer = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) }) }).Content;
        }
        else
        {
            using var scene = new EmfScene(Width, Height, white: false) { Options = EmfExportOptions.Default with { RasterIslandDpi = 72f } };
            _ = draw(scene.Builder);
            page = scene.Page;
            EmfFile file = scene.Write();
            read = EmfScene.Read(file.Bytes, format == "gdi", blobs).Content;
        }

        byte[] expected = Pixels(page, null);
        byte[] actual = Pixels(read, new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }));
        int bad = 0;
        for (int y = 1; y < Height - 1; y++)
        {
            for (int x = 1; x < Width - 1; x++)
            {
                bool near = false;
                for (int dy = -1; dy <= 1 && !near; dy++)
                {
                    for (int dx = -1; dx <= 1 && !near; dx++)
                    {
                        near = true;
                        for (int c = 0; c < 3; c++)
                        {
                            near &= Math.Abs(actual[(4 * ((y * Width) + x)) + c] - expected[(4 * (((y + dy) * Width) + x + dx)) + c]) <= 24;
                        }
                    }
                }

                bad += near ? 0 : 1;
            }
        }

        return bad;
    }

    private static byte[] Pixels(DisplayList page, IImageMaterializer? images)
    {
        using RasterImage image = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = images }).Rasterize(page, new PixelSize(Width, Height), CancellationToken.None);
        using RasterImage rgba = PowerSharp.Imaging.Processing.PixelConverter.Convert(image, PixelFormat.Rgba32Premultiplied);
        byte[] result = new byte[4 * Width * Height];
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> row = rgba.GetRowSpan(y);
            for (int x = 0; x < 4 * Width; x++)
            {
                result[(4 * Width * y) + x] = (byte)Math.Min(255, row[x] + 255 - row[x | 3]);
            }
        }

        return result;
    }

    // Random pages with fixed seeds.
    private sealed class Scene(int seed, string kind)
    {
        private static readonly BlendMode[] s_modes = [BlendMode.Multiply, BlendMode.Screen, BlendMode.Difference, BlendMode.Darken, BlendMode.Lighten];
        private static readonly CompositeOperator[] s_operators = [CompositeOperator.DestinationOut, CompositeOperator.SourceAtop, CompositeOperator.Xor, CompositeOperator.DestinationIn];

        private uint _state = (uint)((seed * 7919) + 17);

        public void Draw(DisplayListBuilder builder)
        {
            SvgPictureScene.Fill(builder, 0f, 0f, Width, Height, new ColorF(1f, 0.9f, 0.7f, 1f));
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
            SvgPictureScene.Fill(builder, x, y, width, height, new ColorF(Next(5) / 4f, Next(5) / 4f, Next(5) / 4f, Next(3) == 0 ? 0.5f : 1f));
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
            PathId? clip = Next(4) == 0 ? builder.AddPath(SvgPictureScene.Rectangle(Next(60), Next(30), 100, 60)) : null;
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
                        builder.DrawList(list.EndSubList(), System.Numerics.Matrix3x2.Identity);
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
    }
}
