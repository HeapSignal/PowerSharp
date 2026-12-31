// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>What a reader of a deferred slide asks for. Most of the slide is in one part, but some of its content is in parts of their own, which the relationships of the slide name.</summary>
internal enum DeferredContentKind
{
    /// <summary>Content of the slide part itself.</summary>
    Slide,

    /// <summary>The comments.</summary>
    Comments,

    /// <summary>The notes slide.</summary>
    Notes,

    /// <summary>The theme override.</summary>
    ThemeOverride,
}

/// <summary>
/// The content of a slide that was not read yet (<see cref="LoadOptions.DeferSlideParsing"/>, spec 21 FR-PPTX-035). The format that loaded the slide implements it; the slide asks
/// it in the getters and setters of its content (<see cref="Slide.Defer"/>) and knows nothing else about it.
/// </summary>
internal abstract class DeferredContent
{
    /// <summary>Tells whether the document has content of a kind for the slide. Without it a reader gets the empty answer, and nothing is read.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when the slide has to be read for the kind.</returns>
    internal abstract bool Has(DeferredContentKind kind);

    /// <summary>
    /// Reads the content into the slide. It returns when the content is there, also when another thread read it, and at once on the thread that is reading a slide. A failure is
    /// thrown on this call and on every later one: a slide is never half there.
    /// </summary>
    internal abstract void Load();
}
