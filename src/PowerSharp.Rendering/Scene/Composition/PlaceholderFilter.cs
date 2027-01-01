// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Leaves out the empty placeholders of a slide that have neither a fill nor a line, unless the options ask for them (FR-SCN-044, RR-DOM-003), and gives the prompt text that they
/// show then. The placeholders of layouts and masters are their content on their own pages; on slides the walker skips them.
/// </summary>
internal sealed class PlaceholderFilter : IShapeFilter
{
    public bool IsDrawn(Shape shape, PageBuildState page)
    {
        // Of the placeholders of the handout master, handout pages have only those for the header and footer items (FR-SCN-320).
        if (page.Request.Page.Kind == ScenePageKind.HandoutPage && shape.Placeholder is { } marker)
        {
            return HandoutPageBuilder.IsPlaceholderDrawn(marker.Type, (page.Request.Source as HandoutMaster)?.HeaderFooter);
        }

        // A notes page without a notes slide is drawn from the placeholders of the notes master (FR-SCN-281).
        if (page.Request is { Page.Kind: ScenePageKind.NotesPage, Source: NotesMaster master } && shape.Placeholder is { } generated)
        {
            return NotesHeaderFooter.IsPlaceholderDrawn(generated.Type, master.HeaderFooter);
        }

        return page.Options.RenderEmptyPlaceholders || !IsUnseen(shape, page);
    }

    /// <summary>Tells whether a shape is an empty placeholder of a slide that has neither a fill nor a line, so that nothing of it is seen.</summary>
    internal static bool IsUnseen(Shape shape, PageBuildState page)
    {
        return IsEmptyOnPage(shape, page) && !HasLook(shape, page);
    }

    /// <summary>Gets the text that a shape shows on a page: its own, or for an empty placeholder of a slide its prompt text.</summary>
    internal static TextBody? GetShownText(Shape shape, PageBuildState page)
    {
        TextBody? own = (shape as VectorShape)?.TextBody;

        // On the preview of a layout or master the text of a placeholder is its prompt (spec 07 RR-DOM-010); dates, footers and numbers are not prompts.
        if (page.Request.Source is SlideLayout or SlideMaster && !page.Options.ShowPlaceholderPrompts
            && shape.Placeholder is { Type: not (PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.Header or PlaceholderRole.SlideNumber) })
        {
            return null;
        }

        if (!IsEmptyOnPage(shape, page))
        {
            return own;
        }

        if (!page.Options.RenderEmptyPlaceholders)
        {
            return null;
        }

        // The custom prompt of a layout placeholder is its text, so the nearest placeholder up the chain that has text gives both.
        for (Shape? parent = shape.GetPlaceholderParent(); parent is not null; parent = parent.GetPlaceholderParent())
        {
            if (parent is VectorShape { TextBody: { } body } && HasContent(body))
            {
                return body;
            }
        }

        return own;
    }

    /// <summary>Tells whether a text holds characters, fields or inline objects.</summary>
    internal static bool HasContent(TextBody body)
    {
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            IReadOnlyList<InlineItem> items = body.Paragraphs[i].Items;
            for (int j = 0; j < items.Count; j++)
            {
                if (items[j] is not Run { Text.Length: 0 })
                {
                    return true;
                }
            }
        }

        return false;
    }

    // PowerPoint 16.0 build 20729 exports an empty placeholder with its fill and its line, and without its prompt.
    private static bool HasLook(Shape shape, PageBuildState page)
    {
        EffectiveShapeFormat format = new ElementContext(page, shape).Format;
        return format.Fill.Value is not NoFill || format.Line.IsVisible;
    }

    // Pictures and graphic frames hold a picture or a graphic by their kind.
    private static bool IsEmptyOnPage(Shape shape, PageBuildState page)
    {
        return page.Request.Source is Slide or NotesPage
            && shape is VectorShape { Placeholder.Type: not PlaceholderRole.SlideImage } placeholder
            && (placeholder.TextBody is not { } body || !HasContent(body))
            && placeholder.FormatOrNull?.Fill is not PictureFill;
    }
}
