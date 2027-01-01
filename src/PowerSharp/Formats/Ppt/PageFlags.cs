// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Ppt;

/// <summary>The two flags of a page that the binary format has no record for (FR-PPT-370): <c>showMasterPhAnim</c> and <c>p:bgPr@shadeToTitle</c>.</summary>
internal static class PageFlags
{
    /// <summary>Tells whether a page leaves out the animations of the placeholders of its master.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> for <c>showMasterPhAnim="0"</c>.</returns>
    internal static bool HidesMasterAnimations(SlideBase page)
    {
        return page is Slide { ShowMasterPlaceholderAnimations: false } or SlideLayout { ShowMasterPlaceholderAnimations: false } or NotesPage { ShowMasterPlaceholderAnimations: false };
    }

    /// <summary>Tells whether the background of a page is shaded to the title.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> for <c>shadeToTitle="1"</c>.</returns>
    internal static bool IsShadedToTitle(SlideBase page)
    {
        return page.BackgroundOrNull?.Properties is { ShadeToTitle: true };
    }
}
