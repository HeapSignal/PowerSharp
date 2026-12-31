// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Equations;

/// <summary>How an equation stands in its paragraph.</summary>
internal enum MathZoneForm
{
    /// <summary>In a line of text, in the small form.</summary>
    Inline,

    /// <summary>In the large form and as wide as its paragraph, in which its justification places it.</summary>
    Display,

    /// <summary>In the large form and as wide as its content, in a paragraph that is centred.</summary>
    Alone,
}

/// <summary>
/// Finds the form of an equation. The paragraph decides and not only the element (measured in PowerPoint for macOS 16): a paragraph that has equations and nothing else shows them as display math also
/// when they are inline math in the file, and centres them whatever its own alignment says; and after a bullet or a number every equation has the inline form.
/// </summary>
internal static class MathZoneForms
{
    /// <summary>Gets the form of an equation in its paragraph.</summary>
    /// <param name="item">The equation.</param>
    /// <returns>The form. An equation in no paragraph has that of its element.</returns>
    public static MathZoneForm Of(EquationItem item)
    {
        if (item.Paragraph is not { } paragraph)
        {
            return item.IsDisplay ? MathZoneForm.Display : MathZoneForm.Inline;
        }

        if (item.IsDisplay)
        {
            return paragraph.GetEffective().Bullet.IsVisible ? MathZoneForm.Inline : MathZoneForm.Display;
        }

        return IsAlone(paragraph) && !paragraph.GetEffective().Bullet.IsVisible ? MathZoneForm.Alone : MathZoneForm.Inline;
    }

    /// <summary>Tells whether a paragraph consists of inline equations only. A space is a text too.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns><see langword="true"/> when nothing else is in it.</returns>
    public static bool IsAlone(Paragraph paragraph)
    {
        bool found = false;
        foreach (InlineItem item in paragraph.Items)
        {
            if (item is EquationItem { IsDisplay: false })
            {
                found = true;
            }
            else if (item is not Run { Text.Length: 0 })
            {
                return false;
            }
        }

        return found;
    }
}
