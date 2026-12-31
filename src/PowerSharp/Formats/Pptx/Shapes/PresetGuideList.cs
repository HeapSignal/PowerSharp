// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Makes the guides that <c>a:avLst</c> of a preset shape gets (FR-SHP-083). PowerPoint repairs a file whose list has a name that the preset does not define, some of the
/// defined names without the others, or the names in another order than the preset (measured in PowerPoint 16.118.1 for macOS). A list is therefore empty, or complete and in the order of the preset: values that were
/// not declared are written with the default of the preset, which changes nothing. What a file has and nobody changed stays as it was. The list of a text
/// warp needs none of this: PowerPoint opens every form of it and keeps it.
/// </summary>
internal static class PresetGuideList
{
    /// <summary>Gets the guides to write.</summary>
    /// <param name="program">The program of the preset.</param>
    /// <param name="declared">The declared guides.</param>
    /// <param name="read">The guides that the file had for the same preset, or <see langword="null"/> when there was none.</param>
    /// <param name="leftOut">The names that are not written because the preset does not define them.</param>
    /// <returns><paramref name="declared"/> itself when it can be written as it is.</returns>
    internal static IReadOnlyList<GeometryGuide> Complete(GuideProgram program, IReadOnlyList<GeometryGuide> declared, IReadOnlyList<GeometryGuide>? read, out IReadOnlyList<string> leftOut)
    {
        leftOut = [];
        if (declared.Count == 0 || (read is not null && declared.SequenceEqual(read)) || IsWhole(program, declared, read))
        {
            return declared;
        }

        var guides = new List<GeometryGuide>(declared.Count);
        bool any = false;
        for (int i = 0; i < program.AdjustCount; i++)
        {
            string name = program.GetName(i);
            int index = GeometryEvaluator.FindDeclared(declared, name);
            any |= index >= 0;
            guides.Add(index >= 0 ? declared[index] : new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(GetDefault(program, i)))));
        }

        if (!any)
        {
            guides.Clear();
        }

        List<string>? unknown = null;
        foreach (GeometryGuide guide in declared.Where(guide => !IsDefined(program, guide.Name)))
        {
            if (read is not null && GeometryEvaluator.FindDeclared(read, guide.Name) >= 0)
            {
                guides.Add(guide);
            }
            else
            {
                (unknown ??= []).Add(guide.Name);
            }
        }

        leftOut = unknown ?? leftOut;
        return guides;
    }

    /// <summary>Gets whether a preset defines an adjust value.</summary>
    /// <param name="program">The program of the preset.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsDefined(GuideProgram program, string name)
    {
        for (int i = 0; i < program.AdjustCount; i++)
        {
            if (string.Equals(program.GetName(i), name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The adjust values of every preset are numbers, so that their values do not depend on the size.
    private static long GetDefault(GuideProgram program, int index)
    {
        Span<double> slots = stackalloc double[BuiltInGuides.Count];
        BuiltInGuides.Seed(slots, 0.0, 0.0);
        return (long)Math.Round(program.Execute(index, slots), MidpointRounding.AwayFromZero);
    }

    // Every name of the preset once and in its order; between them only names that the file had.
    private static bool IsWhole(GuideProgram program, IReadOnlyList<GeometryGuide> declared, IReadOnlyList<GeometryGuide>? read)
    {
        int next = 0;
        foreach (GeometryGuide guide in declared)
        {
            if (next < program.AdjustCount && string.Equals(guide.Name, program.GetName(next), StringComparison.Ordinal))
            {
                next++;
            }
            else if (IsDefined(program, guide.Name) || read is null || GeometryEvaluator.FindDeclared(read, guide.Name) < 0)
            {
                return false;
            }
        }

        return next == program.AdjustCount;
    }
}
