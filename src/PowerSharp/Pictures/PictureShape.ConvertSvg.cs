// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.Pictures;

// An SVG picture that becomes shapes (spec 14 section 12.3, FR-IMG-667, over FR-IMG-570 and FR-IMG-571).
public partial class PictureShape
{
    /// <summary>
    /// Replaces a picture that has an SVG image with a group of editable shapes that looks like the part of the image that the picture shows, at its place, with its rotation and its flips (FR-IMG-667). The
    /// group takes the z position, the ID, the name, the alternative text and the hyperlinks of the picture, and with the ID its comments and animations.
    /// </summary>
    /// <remarks>
    /// Content that shapes cannot express becomes a picture in the group (FR-IMG-571), and so does what the crop cuts through. The outline, the geometry and the effects of the picture itself are not
    /// carried over.
    /// </remarks>
    /// <param name="service">The service that converts, for example <c>RenderingLayoutServices.Default.Images</c> of <c>PowerSharp.Rendering</c>.</param>
    /// <param name="keepPicture">Whether the picture stays; the group then lies directly above it, with an ID of its own.</param>
    /// <param name="textAsShapes">Whether text becomes outlines instead of text boxes.</param>
    /// <param name="cancellationToken">Cancels the conversion; the picture is then unchanged.</param>
    /// <returns>The group, or <see langword="null"/> when the image cannot be converted or draws nothing; the picture is then unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The picture is on no page, or it has no SVG image.</exception>
    public ShapeGroup? ConvertSvgToShapes(IImageProcessingService service, bool keepPicture = false, bool textAsShapes = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (ParentCollection is not { } shapes || Tree is null || Presentation is null)
        {
            throw new InvalidOperationException("Only a picture on a page can be converted to shapes.");
        }

        if (!TryGetSvg(out PresentationImage? svg))
        {
            throw new InvalidOperationException("The picture has no SVG image.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        ShapePlacement place = GetEffectiveFrame().Value;
        RelativeRect inner = (_fill.Mode as StretchMode)?.FillRect ?? RelativeRect.None;
        var bounds = new Rect2D(
            place.X + Part(place.Width, inner.Left),
            place.Y + Part(place.Height, inner.Top),
            place.Width - Part(place.Width, inner.Left) - Part(place.Width, inner.Right),
            place.Height - Part(place.Height, inner.Top) - Part(place.Height, inner.Bottom));
        if (bounds.Width.Emu <= 0 || bounds.Height.Emu <= 0)
        {
            return null;
        }

        using var batch = ChangeBatch.Begin(Tree);
        if (service.ConvertSvgToShapes(svg, shapes, bounds, _fill.SourceRect ?? RelativeRect.None, textAsShapes, cancellationToken) is not { } group)
        {
            return null;
        }

        Turn(group, place);
        if (keepPicture)
        {
            shapes.Move(shapes.IndexOf(group), shapes.IndexOf(this) + 1);
            return group;
        }

        _ = shapes.Remove(group);
        group.Name = Name;
        group.AltText = AltText;
        group.AltTextTitle = AltTextTitle;
        group.DeclaredDecorative = DeclaredDecorative;
        group.IsHidden = IsHidden;
        group.IsUserDrawn = IsUserDrawn;
        group.CopyHyperlinksFrom(this);
        if (ExistingCustomData is { IsEmpty: false } customData)
        {
            group.CreateCustomData(null).CopyFrom(customData);
        }

        shapes.ReplaceWithGroup(this, group);
        return group;
    }

    /// <summary>Gets the SVG image that the picture shows.</summary>
    internal bool TryGetSvg([NotNullWhen(true)] out PresentationImage? svg)
    {
        svg = Presentation is { } presentation && (_fill.Blip.SvgPicture ?? _fill.Blip.Image) is { IsDefault: false } reference ? presentation.Images.FindForUse(reference) : null;
        if (svg?.Format != ImageFormat.Svg)
        {
            svg = null;
        }

        return svg is not null;
    }

    // The group is as large as what the image draws, so its center is not that of the picture, around which the picture is mirrored and turned.
    private static void Turn(ShapeGroup group, in ShapePlacement place)
    {
        if ((place.Rotation == Angle.Zero && !place.FlipHorizontal && !place.FlipVertical) || group.DeclaredGroupTransform is not { Offset: { } offset, Extent: { } extent } own)
        {
            return;
        }

        double centerX = place.X.Emu + (place.Width.Emu / 2.0);
        double centerY = place.Y.Emu + (place.Height.Emu / 2.0);
        double x = offset.X.Emu + (extent.Width.Emu / 2.0) - centerX;
        double y = offset.Y.Emu + (extent.Height.Emu / 2.0) - centerY;
        x = place.FlipHorizontal ? -x : x;
        y = place.FlipVertical ? -y : y;
        double angle = place.Rotation.Degrees * Math.PI / 180;
        (double sin, double cos) = (DeterministicMath.Sin(angle), DeterministicMath.Cos(angle));
        group.DeclaredGroupTransform = new DeclaredGroupTransform(
            new Point2D(
                new Length((long)Math.Round(centerX + (x * cos) - (y * sin) - (extent.Width.Emu / 2.0))),
                new Length((long)Math.Round(centerY + (x * sin) + (y * cos) - (extent.Height.Emu / 2.0)))),
            extent,
            own.ChildOffset,
            own.ChildExtent,
            place.Rotation == Angle.Zero ? null : place.Rotation,
            place.FlipHorizontal ? true : null,
            place.FlipVertical ? true : null);
    }

    private static Length Part(Length whole, Ratio part)
    {
        return new Length((long)Math.Round((double)whole.Emu * part.Units / Ratio.UnitsPerWhole));
    }
}
