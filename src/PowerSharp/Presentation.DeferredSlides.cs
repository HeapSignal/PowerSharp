// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The slides that are read at their first access (LoadOptions.DeferSlideParsing, spec 21 FR-PPTX-035, T21.21.02).
public sealed partial class Presentation
{
    /// <summary>
    /// Reads the slides that were not read yet. A reader of something that a slide adds to the presentation when it is read calls this first, before it takes a lock. It does nothing
    /// in a presentation without deferred slides, and on a thread that is reading a slide.
    /// </summary>
    internal void LoadDeferredSlides()
    {
        SourcePackage?.Content.DeferredSlides?.LoadAll();
    }
}
