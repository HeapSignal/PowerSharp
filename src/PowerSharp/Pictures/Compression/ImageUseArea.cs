// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Pictures.Compression;

/// <summary>What a use of an image fills with it: the picture fill and the size on the page of the area that it fills (spec 14 section 6.5.1, spec 34 section 6.4).</summary>
internal static class ImageUseArea
{
    /// <summary>Gets the picture fill of a use, or <see langword="null"/> when the use has none that is known here: a picture bullet, the fill of text, of a cell or of a chart, an effect, and kept content.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="image">The image.</param>
    /// <param name="usage">A use of it.</param>
    internal static PictureFill? GetFill(Presentation presentation, PresentationImage image, ImageUsage usage)
    {
        PictureFill? fill = usage switch
        {
            { Kind: ImageUsageKind.Picture, Node: IPreviewImageOwner owner } => owner.PreviewImage,
            { Kind: ImageUsageKind.Picture, Node: PictureShape frame } => frame.Fill,
            { Kind: ImageUsageKind.ShapeFill, Node: Shape shape } => ImageUsageTracker.GetFormatFill(shape) as PictureFill,
            { Kind: ImageUsageKind.Background, Node: SlideBase page } => page.BackgroundOrNull?.Properties?.Fill as PictureFill,
            _ => null,
        };

        // The effects of the same shape can have the image too; then the fill is not what uses it.
        return fill?.Blip.Image is { } shown && usage.Role == ImageUsageRole.Image && !ReferenceEquals(presentation.Images.FindForUse(shown), image) ? null : fill;
    }

    /// <summary>Gets the size on the page of the area that a use fills, or <see langword="null"/> when it is not known.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="usage">The use.</param>
    /// <param name="fill">Its fill.</param>
    internal static Size2D? GetExtent(Presentation presentation, ImageUsage usage, PictureFill fill)
    {
        switch (usage.Node)
        {
            case SlideBase page:
                return page.Kind is PageKind.NotesPage or PageKind.NotesMaster or PageKind.HandoutMaster
                    ? presentation.NotesSize
                    : new Size2D(presentation.DeckSize.Width, presentation.DeckSize.Height);

            // The placeholders of slides take the fill of their layout and master, in sizes of their own.
            case Shape { Placeholder: not null, Tree.Parent: SlideLayout or SlideMaster } when usage.Kind == ImageUsageKind.ShapeFill:
                return null;
            case PictureShape { ContainingGroup: null } frame:
                return Known(frame.DisplayedExtent);
            case Shape shape:
                ShapeTransform transform = shape.GetLocalToSlideTransform();
                Size2D size = transform.LocalSize;
                if (fill.RotateWithShape == false && IsTurned(shape))
                {
                    // The image stays upright and fills the box around the turned shape, whose sides are no longer than the diagonal.
                    double width = size.Width.Emu;
                    double height = size.Height.Emu;
                    var diagonal = new Length((long)Math.Min(Math.Ceiling(Math.Sqrt((width * width) + (height * height))), Length.MaxCoordinate.Emu));
                    size = new Size2D(diagonal, diagonal);
                }

                return Known(size);
            default:
                return null;
        }
    }

    private static Size2D? Known(Size2D? size)
    {
        return size is { Width.Emu: > 0, Height.Emu: > 0 } ? size : null;
    }

    private static bool IsTurned(Shape shape)
    {
        for (Shape? current = shape; current is not null; current = current.ContainingGroup)
        {
            if (current.GetEffectiveFrame().Value.Rotation != Angle.Zero)
            {
                return true;
            }
        }

        return false;
    }
}
