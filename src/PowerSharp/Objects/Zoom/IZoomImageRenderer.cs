// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects
{
    /// <summary>What a preview image of a zoom shows (spec 15 section 4.11).</summary>
    /// <param name="Target">The slide to show: the target of a slide zoom, or the first slide of the section of a section or summary zoom.</param>
    /// <param name="Size">The size of the frame that shows the image; the image has its aspect.</param>
    /// <param name="ShowBackground">Whether the background of the slide is part of the image.</param>
    public sealed record ZoomImageRequest(Slide Target, Size2D Size, bool ShowBackground);

    /// <summary>
    /// Draws the preview images of zooms (FR-MED-166). The rendering package has one; register it with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>.
    /// </summary>
    /// <remarks>The images are those of <c>zmPr/p166:blipFill</c> ([MS-PPTX]).</remarks>
    public interface IZoomImageRenderer
    {
        /// <summary>Draws the image of a target.</summary>
        /// <param name="request">What to show.</param>
        /// <returns>An image file in a format that <c>Presentation.Images</c> takes.</returns>
        /// <remarks>The image is that of <c>zmPr/p166:blipFill</c> ([MS-PPTX]).</remarks>
        ReadOnlyMemory<byte> RenderImage(ZoomImageRequest request);
    }

    /// <content>The refresh of the preview image of a slide or section zoom.</content>
    public abstract partial class ZoomShape
    {
        /// <summary>Draws the image of the zoom again from the current content of its target (FR-MED-166).</summary>
        /// <exception cref="InvalidOperationException">
        /// No renderer is registered with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>, or the zoom has no target slide.
        /// </exception>
        /// <remarks>Maps to <c>zmPr/p166:blipFill</c> of the zoom object ([MS-PPTX]).</remarks>
        public void RefreshImage()
        {
            Image = ZoomImages.Draw(Presentation, ShownSlide, ZoomImages.SizeOf(this), ShowBackground);
        }

        /// <summary>Gets whether there is a slide and a size to draw an image from.</summary>
        internal bool CanRefreshImage => ShownSlide is not null && ZoomImages.HasArea(ZoomImages.SizeOf(this));

        private Slide? ShownSlide => this switch
        {
            SlideZoomShape { IsStale: false } zoom => zoom.Target,
            SectionZoomShape { IsStale: false, Target.Slides: [var first, ..] } => first,
            _ => null,
        };
    }

    /// <content>The refresh of the preview image of a summary zoom item.</content>
    public sealed partial class SummaryZoomItem
    {
        /// <summary>Draws the image of the item again from the current content of the first slide of its section (FR-MED-166).</summary>
        /// <exception cref="InvalidOperationException">
        /// No renderer is registered with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>, or the section has no slide.
        /// </exception>
        /// <remarks>Maps to <c>zmPr/p166:blipFill</c> of the zoom object ([MS-PPTX]).</remarks>
        public void RefreshImage()
        {
            Image = ZoomImages.Draw(Presentation, ShownSlide, Bounds.Size, ShowBackground);
        }

        /// <summary>Gets whether there is a slide and a size to draw an image from.</summary>
        internal bool CanRefreshImage => ShownSlide is not null && ZoomImages.HasArea(Bounds.Size);

        private Slide? ShownSlide => !IsStale && Target.Slides is [var first, ..] ? first : null;
    }

    internal static class ZoomImages
    {
        internal static Size2D SizeOf(ZoomShape zoom)
        {
            return zoom.Transform is { Extent: { } extent } ? extent : default;
        }

        internal static bool HasArea(Size2D size)
        {
            return size.Width.Emu > 0 && size.Height.Emu > 0;
        }

        /// <summary>Tells whether a zoom shows a preview that nobody drew yet, and has a size to draw it at.</summary>
        internal static bool IsMissing(ZoomImageKind kind, PowerSharp.Formatting.PictureFill? image, Size2D size)
        {
            return kind == ZoomImageKind.Preview && image is null or { Blip: { Image: null, Link: null } } && HasArea(size);
        }

        internal static PowerSharp.Formatting.PictureFill Draw(PowerSharp.Presentation? presentation, Slide? target, Size2D size, bool showBackground)
        {
            if (presentation?.ZoomImageRenderer is not { } renderer)
            {
                throw new InvalidOperationException("No zoom image renderer is registered; set Presentation.ZoomImageRenderer.");
            }

            if (target is null || !HasArea(size))
            {
                throw new InvalidOperationException("The zoom has no target slide or no size.");
            }

            PowerSharp.Pictures.PresentationImage image = presentation.Images.Add(renderer.RenderImage(new ZoomImageRequest(target, size, showBackground)));
            return new PowerSharp.Formatting.PictureFill(new PowerSharp.Formatting.Blip(image.Reference), null, new PowerSharp.Formatting.StretchMode(null));
        }
    }
}

namespace PowerSharp
{
    /// <content>The renderer of zoom images (spec 15 section 4.11).</content>
    public sealed partial class Presentation
    {
        /// <summary>
        /// Gets or sets what draws the preview images of zooms, or <see langword="null"/> (the default) to keep the stored ones. A save draws the images of the previews that have none, because
        /// PowerPoint shows an error text in place of a missing one; the images that are there stay until <c>RefreshImage</c> is called. It is not saved.
        /// </summary>
        public IZoomImageRenderer? ZoomImageRenderer { get; set; }

        private void DrawMissingZoomImages(CancellationToken cancellationToken)
        {
            if (ZoomImageRenderer is null)
            {
                return;
            }

            // Setting an image does not change the shapes, but a renderer is code of others.
            foreach (Shape shape in GetPages().SelectMany(static page => page.Shapes.Descendants()).ToArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (shape is SlideZoomShape { IsStale: false } or SectionZoomShape { IsStale: false, Target.Slides.Count: > 0 })
                {
                    var zoom = (ZoomShape)shape;
                    if (ZoomImages.IsMissing(zoom.ImageKind, zoom.Image, ZoomImages.SizeOf(zoom)))
                    {
                        zoom.RefreshImage();
                    }
                }
                else if (shape is SummaryZoomShape summary)
                {
                    foreach (SummaryZoomItem item in summary.Items.Where(static item => !item.IsStale && item.Target.Slides.Count > 0 && ZoomImages.IsMissing(item.ImageKind, item.Image, item.Bounds.Size)))
                    {
                        item.RefreshImage();
                    }
                }
            }
        }
    }
}
