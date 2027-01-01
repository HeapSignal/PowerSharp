// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Visual;

/// <summary>Soft masks that show something where their sub-list paints nothing look in viewers as in the raster backend (FR-PDF-094).</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
public sealed class MaskBackdropVisualTests
{
    private const int Width = 120;
    private const int Height = 80;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    [DataRow(PdfViewer.Poppler, false)]
    [DataRow(PdfViewer.Poppler, true)]
    [DataRow(PdfViewer.MuPdf, false)]
    [DataRow(PdfViewer.MuPdf, true)]
    public async Task TheLayerOutsideTheContentOfItsMask_IsShown(PdfViewer viewer, bool byTable)
    {
        var renderer = PdfViewerRenderers.Require(viewer);
        byte[] inverted = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < inverted.Length; i++)
        {
            inverted[i] = (byte)(255 - i);
        }

        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        DisplayListBuilder content = builder.BeginSubList();
        Fill(content, 40f, 30f, 30f, 20f, new ColorF(0.25f, 0.25f, 0.25f, 1f));
        SubListId id = content.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: byTable ? SoftMask.CreateAlpha(id, inverted) : SoftMask.CreateLuminosity(id, new ColorF(0.75f, 0.75f, 0.75f, 1f))));
        Fill(builder, 10f, 10f, 70f, 40f, new ColorF(1f, 0f, 0f, 1f));
        Fill(builder, 30f, 20f, 80f, 50f, new ColorF(0f, 0f, 1f, 1f));
        builder.PopLayer();
        DisplayList page = builder.Build();

        RgbaImage seen = (await renderer.RenderAsync(ExportedPdf.Export([page], ExportedPdf.PlainClassic), 1, TestContext.CancellationToken, dpi: 72))[0];

        using RasterImage drawn = new ManagedRasterBackend().Rasterize(page, new PixelSize(Width, Height), TestContext.CancellationToken);
        using RasterImage expected = PowerSharp.Imaging.Processing.PixelConverter.Convert(drawn, PixelFormat.Rgba32Premultiplied);
        int worst = 0;
        int compared = 0;
        string where = string.Empty;
        for (int y = 1; y < Height - 1; y++)
        {
            for (int x = 1; x < Width - 1; x++)
            {
                // Poppler smooths the sides of a shape that lie on whole pixels, so a pixel at a side is not compared.
                if (!IsInside(expected, x, y))
                {
                    continue;
                }

                compared++;
                ReadOnlySpan<byte> pixel = expected.GetRowSpan(y).Slice(4 * x, 4);
                for (int c = 0; c < 3; c++)
                {
                    int difference = Math.Abs(pixel[c] + 255 - pixel[3] - seen.Pixels[(4 * ((y * Width) + x)) + c]);
                    if (difference > worst)
                    {
                        (worst, where) = (difference, string.Create(CultureInfo.InvariantCulture, $"({x}, {y})"));
                    }
                }
            }
        }

        Assert.IsGreaterThan(Width * Height * 3 / 4, compared);
        Assert.IsLessThanOrEqualTo(4, worst, where);
    }

    // Whether the pixels around a pixel have its color.
    private static bool IsInside(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.GetRowSpan(y).Slice(4 * x, 4);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!pixel.SequenceEqual(image.GetRowSpan(y + dy).Slice(4 * (x + dx), 4)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Fill(DisplayListBuilder builder, float x, float y, float width, float height, ColorF color)
    {
        var path = new PathBuilder().MoveTo(new Vector2(x, y)).LineTo(new Vector2(x + width, y)).LineTo(new Vector2(x + width, y + height)).LineTo(new Vector2(x, y + height)).Close().ToPath();
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
    }
}
