// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// Content that is read at the first access (spec 21 FR-PPTX-035, T21.21.02).
public sealed partial class Slide
{
    /// <summary>
    /// Makes the slide wait for its content. What a slide answers without it is set here or before: its ID and its place, its layout, and whether it is hidden.
    /// </summary>
    /// <param name="content">What reads the content at the first access.</param>
    /// <param name="hidden">Whether the slide is hidden.</param>
    internal void Defer(DeferredContent content, bool hidden)
    {
        _hidden = hidden;
        SetDeferred(content);
    }

    /// <summary>
    /// Takes away what an unfinished read left: the slide keeps its ID, its place, its layout, its entry in the slide list and whether it is hidden, and has no content.
    /// </summary>
    internal void ClearContent()
    {
        ClearPageContent();
        _showMasterShapes = true;
        _showMasterPlaceholderAnimations = true;
        _comments = null;
        _headerFooter = null;
        _notes = null;
        _themeOverride = null;
        _timing = null;
        _transition = null;
        _colorMapOverride = null;
        _controls = null;
    }
}
