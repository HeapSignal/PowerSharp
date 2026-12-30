// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Makes the slides that <see cref="SlideList.Insert"/> adds (spec 07 sections 4.2 and 6.2, FR-DOM-021, FR-DOM-022). The slide is complete before it joins the presentation, so that
/// adding it is one change.
/// </summary>
/// <remarks>
/// The placeholders have the form that PowerPoint gives them (PowerPoint 16.0 build 20625): the marker and the locks of the layout's placeholder, no transform, a name made of the
/// type and the shape ID less one whatever the layout calls its placeholder, and an empty text body only where the placeholder takes text.
/// </remarks>
internal static class SlideFactory
{
    /// <summary>Creates a slide that is not attached yet.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="layout">The layout, one of the presentation.</param>
    /// <param name="index">The position that the slide will get, which decides the number that its slide-number field shows.</param>
    /// <returns>The slide, with its ID and creation ID.</returns>
    internal static Slide Create(Presentation presentation, SlideLayout layout, int index)
    {
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        slide.CreationId = presentation.Ids.NewCreationId();
        slide.Layout = layout;
        HeaderFooterFlags flags = HeaderFooterRules.GetEffectiveFlags(layout);
        foreach (Shape source in layout.Shapes.Descendants())
        {
            if (source.Placeholder is not { } marker)
            {
                continue;
            }

            // The items keep their place among the other placeholders of the layout, as in PowerPoint.
            switch (marker.Type)
            {
                case PlaceholderRole.DateTime:
                    ShowItem(slide, marker.Type, flags.DateTime);
                    break;
                case PlaceholderRole.Footer:
                    ShowItem(slide, marker.Type, flags.Footer);
                    break;
                case PlaceholderRole.SlideNumber:
                    ShowItem(slide, marker.Type, flags.SlideNumber);
                    break;
                case PlaceholderRole.Header or PlaceholderRole.SlideImage:
                    break;
                default:
                    AddPlaceholder(slide, source, marker);
                    break;
            }
        }
        // The number and the count are those after the slide is attached.
        FillFields(slide, FieldContext.For(slide) with { SlideNumber = presentation.FirstSlideNumber + index, SlideCount = presentation.Slides.Count + 1 });
        return slide;
    }

    internal static VectorShape AddPlaceholder(Slide slide, Shape source, Placeholder marker)
    {
        var shape = new VectorShape { Placeholder = marker with { HasCustomPrompt = false } };
        shape.Locks = (source.Locks & shape.SupportedLocks) | ShapeLockFlags.Grouping;
        slide.Shapes.Shapes.Add(shape);
        shape.Name = NameOf(marker) + " " + (shape.Id - 1).ToString(CultureInfo.InvariantCulture);
        if (TakesText(marker.Type))
        {
            _ = TextBodyOwner.Ensure(shape);
        }

        return shape;
    }

    // The layout has the item, so it is copied from there; showing it later also looks on the master (spec 07 section 6.2).
    private static void ShowItem(Slide slide, PlaceholderRole type, bool wanted)
    {
        if (wanted)
        {
            slide.HeaderFooter.SetVisible(type, visible: true);
        }
    }
    // The copied items hold the text of their source, whose fields show no number and an old date.
    internal static void FillFields(SlideBase page, FieldContext context)
    {
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (shape is not ITextBodyOwner { TextBody.Paragraphs: { } paragraphs })
            {
                continue;
            }

            for (int p = 0; p < paragraphs.Count; p++)
            {
                IReadOnlyList<InlineItem> items = paragraphs[p].Items;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] is TextField { Type.Kind: FieldKind.SlideNumber or FieldKind.DateTime } field)
                    {
                        field.CachedText = field.Evaluate(context);
                    }
                }
            }
        }
    }

    private static bool TakesText(PlaceholderRole type)
    {
        return type is not (PlaceholderRole.Picture or PlaceholderRole.Chart or PlaceholderRole.Table or PlaceholderRole.ClipArt or PlaceholderRole.Diagram or PlaceholderRole.Media);
    }

    internal static string NameOf(Placeholder marker)
    {
        string name = marker.Type switch
        {
            PlaceholderRole.Title or PlaceholderRole.CenteredTitle => "Title",
            PlaceholderRole.Subtitle => "Subtitle",
            PlaceholderRole.Body => "Text Placeholder",
            PlaceholderRole.Picture => "Picture Placeholder",
            PlaceholderRole.Chart => "Chart Placeholder",
            PlaceholderRole.Table => "Table Placeholder",
            PlaceholderRole.ClipArt => "Online Image Placeholder",
            PlaceholderRole.Diagram => "SmartArt Placeholder",
            PlaceholderRole.Media => "Media Placeholder",
            _ => "Content Placeholder",
        };
        return marker.Orientation == PlaceholderOrientation.Vertical ? "Vertical " + name : name;
    }
}
