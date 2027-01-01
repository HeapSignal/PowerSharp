// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>Which shapes of a slide a list has.</summary>
internal enum LintShapeList
{
    /// <summary>All, those inside groups included.</summary>
    All,

    /// <summary>Those that show, as the brand and theme rules see them.</summary>
    Visible,

    /// <summary>Those that show, without the placeholders of the footer.</summary>
    Content,

    /// <summary>Those with fill, line and effects of their own.</summary>
    Formatted,

    /// <summary>The pictures and the shapes with a picture as their fill.</summary>
    Pictured,
}

/// <summary>The lists of shapes that the rules of one run go through. Most rules go through the same ones, so the run makes each list once.</summary>
/// <param name="presentation">The presentation.</param>
internal sealed class LintShapeLists(Presentation presentation)
{
    private readonly Dictionary<(Slide Slide, LintShapeList List), Shape[]> _lists = [];
    private readonly Dictionary<Slide, (Shape Shape, TextBody Body)[]> _bodies = [];
    private long _version = presentation.Version;

    /// <summary>Gets a list, which the caller does not change.</summary>
    /// <param name="slide">A slide of the presentation.</param>
    /// <param name="list">Which shapes.</param>
    /// <param name="read">Makes the list. The same kind of list stands for the same function.</param>
    internal Shape[] Get(Slide slide, LintShapeList list, Func<Slide, Shape[]> read)
    {
        Check();
        if (!_lists.TryGetValue((slide, list), out Shape[]? shapes))
        {
            shapes = read(slide);
            _lists.Add((slide, list), shapes);
        }

        return shapes;
    }

    /// <summary>Gets the text bodies of the shapes of a slide, which the caller does not change.</summary>
    /// <param name="slide">A slide of the presentation.</param>
    /// <param name="read">Makes the list. It is the same function each time.</param>
    internal (Shape Shape, TextBody Body)[] GetBodies(Slide slide, Func<(Shape Shape, TextBody Body)[]> read)
    {
        Check();
        if (!_bodies.TryGetValue(slide, out (Shape Shape, TextBody Body)[]? bodies))
        {
            bodies = read();
            _bodies.Add(slide, bodies);
        }

        return bodies;
    }

    // A rule that changes the presentation fails; those after it see the change.
    private void Check()
    {
        if (_version != presentation.Version)
        {
            _lists.Clear();
            _bodies.Clear();
            _version = presentation.Version;
        }
    }
}
