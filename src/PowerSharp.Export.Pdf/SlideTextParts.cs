// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Pdf;

/// <summary>Reads the text of shapes, in groups and table cells too.</summary>
internal static class SlideTextParts
{
    public static IEnumerable<Run> GetRuns(ShapeTree shapes)
    {
        return TextScopeWalker.Bodies(shapes.Shapes, includeSmartArt: false).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Runs);
    }
}
