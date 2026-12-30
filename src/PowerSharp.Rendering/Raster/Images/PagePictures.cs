// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Layers;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>Finds the pictures that a page is going to ask for, so that <see cref="ImageReadAhead"/> decodes them at the same time.</summary>
/// <remarks>
/// It finds what <c>DrawImage</c> commands of the page and its sub-lists draw on the surface, at the size of <see cref="ImageDrawer.TargetSize(RasterLimits, Matrix3x2, RectangleF, ImageResource)"/>.
/// Pictures of paints, pattern tiles, masks and vector images, and those with a fill overlay, are decoded when they are drawn. A picture that a clip hides is found
/// although it is not drawn, which costs time only.
/// </remarks>
internal static class PagePictures
{
    // More commands than any page with pictures worth reading ahead needs; the walk must not cost what it saves.
    private const int MaxCommands = 1 << 16;

    /// <summary>Starts to decode the pictures of a page, or gives <see langword="null"/> when they are decoded one after the other.</summary>
    /// <param name="page">The page, which has been validated or is about to be: one that is not valid is not read ahead.</param>
    /// <param name="materializer">The materializer that the page is drawn with.</param>
    /// <param name="limits">The limits of the render.</param>
    /// <param name="deviceTransform">The transform from page points to pixels.</param>
    /// <param name="surface">The size of the surface.</param>
    /// <param name="threads">The most threads, that of the page included.</param>
    /// <param name="ct">The token of the page.</param>
    internal static ImageReadAhead? ReadAhead(DisplayList page, IImageMaterializer? materializer, RasterLimits limits, Matrix3x2 deviceTransform, Size2I surface, int threads, CancellationToken ct)
    {
        if (threads < 2 || materializer is not MaterializationCache || page.Resources.Images.Count < 2)
        {
            return null;
        }

        var found = new List<(ImageResource Image, Size2I Target)>();
        int left = MaxCommands;
        try
        {
            Walk(page, page.Commands, page.Payloads, deviceTransform, 0, limits, surface, found, ref left);
        }
        catch (ArgumentException)
        {
            // The commands do not fit their tables. The validator of the page says so.
            return null;
        }

        return ImageReadAhead.Start(materializer, found, threads, ct);
    }

    private static void Walk(
        DisplayList page,
        ReadOnlySpan<Command> commands,
        CommandPayloads payloads,
        Matrix3x2 transform,
        int depth,
        RasterLimits limits,
        Size2I surface,
        List<(ImageResource Image, Size2I Target)> found,
        ref int left)
    {
        var outer = new Stack<Matrix3x2>();
        foreach (Command command in commands)
        {
            if (--left < 0)
            {
                return;
            }

            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    outer.Push(transform);
                    transform = PaintSpace.Compose(command.AsPushTransform(payloads).Transform, transform);
                    break;
                case Opcode.PopTransform:
                    if (!outer.TryPop(out transform))
                    {
                        return;
                    }

                    break;
                case Opcode.DrawList:
                    DrawListView list = command.AsDrawList(payloads);
                    if (depth < limits.MaxRasterLayerDepth && page.Resources.SubLists.TryGet(list.SubList, out SubList? inner))
                    {
                        Walk(page, inner.Commands, inner.Payloads, PaintSpace.Compose(list.Transform, transform), depth + 1, limits, surface, found, ref left);
                    }

                    break;
                case Opcode.DrawImage:
                    Add(page, command.AsDrawImage(payloads), transform, limits, surface, found);
                    break;
                default:
                    break;
            }
        }
    }

    private static void Add(DisplayList page, DrawImageView command, Matrix3x2 transform, RasterLimits limits, Size2I surface, List<(ImageResource Image, Size2I Target)> found)
    {
        Matrix3x2 device = PaintSpace.Compose(command.Transform, transform);
        if (!page.Resources.Images.TryGet(command.Image, out object? resource)
            || resource is not ImageResource { IsVector: false } image
            || image.Effects.Any(static effect => effect is FillOverlayImageEffect)
            || LayerStack.OpacityFactor(command.Opacity) == 0
            || !ImageMapping.IsDrawable(device, command.SourceRect))
        {
            return;
        }

        RectangleF bounds = Affine.TransformBounds(new RectangleF(0, 0, 1, 1), device);
        if (bounds.IsFinite && bounds.X < surface.Width && bounds.Y < surface.Height && bounds.X + bounds.Width > 0 && bounds.Y + bounds.Height > 0)
        {
            found.Add((image, ImageDrawer.TargetSize(limits, device, command.SourceRect, image)));
        }
    }
}
