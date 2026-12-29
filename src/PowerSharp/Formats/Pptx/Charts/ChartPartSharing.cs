// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Finds the frames of a presentation that show the same chart part (SR-CHM-007). They have models of their own, and keep the part together until one of the charts changes.</summary>
internal sealed class ChartPartSharing
{
    // The parts of a chart whose content the model can replace.
    private static readonly ChartPartFamily[] s_families =
    [
        ChartPartFamily.ChartUserShapes, ChartPartFamily.ChartStyle, ChartPartFamily.ChartColorStyle, ChartPartFamily.ThemeOverride, ChartPartFamily.WorkbookXlsx, ChartPartFamily.WorkbookXlsm,
        ChartPartFamily.WorkbookXltx, ChartPartFamily.WorkbookXltm,
    ];

    // The frames that were read with each part, in the order of the pages. A clone gets a copy of the part in any case.
    // The frames that show each chart part, and each part that a changed chart writes anew.
    private readonly Dictionary<PartName, List<(ChartShape Frame, ChartFrameReader Home)>> _users = [];

    /// <summary>Collects the frames.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages that are saved.</param>
    public ChartPartSharing(Presentation presentation, IEnumerable<SlideBase> pages)
    {
        foreach (ChartShape frame in pages.SelectMany(static page => page.Shapes.Descendants()).OfType<ChartShape>())
        {
            if (PageShapeReaders.FindHome(presentation, frame) is { Imported: null } home && !home.Readers.IsClone(frame) && home.Readers.Charts.GetParts(frame) is { } parts)
            {
                Add(parts.Chart.Name, frame, home.Readers.Charts);
                foreach (ChartPartFamily family in s_families)
                {
                    if (parts.Find(family)?.Part is { } part)
                    {
                        Add(part.Name, frame, home.Readers.Charts);
                    }
                }
            }
        }
    }

    /// <summary>Tells whether a changed chart has to leave a part to others: to one that did not change, or to the first one when all changed.</summary>
    /// <param name="part">The chart part or drawing part.</param>
    /// <param name="frame">The frame with the changed chart.</param>
    /// <param name="isChanged">Tells whether the parts of a chart have to be written.</param>
    /// <returns><see langword="true"/> when the chart needs a part of its own.</returns>
    public bool MustSplit(PartName part, ChartShape frame, Func<ChartShape, ChartFrameReader, bool> isChanged)
    {
        ArgumentNullException.ThrowIfNull(isChanged);
        if (!_users.TryGetValue(part, out List<(ChartShape Frame, ChartFrameReader Home)>? users))
        {
            return false;
        }

        int unchanged = users.FindIndex(user => !isChanged(user.Frame, user.Home));
        return !ReferenceEquals(users[Math.Max(unchanged, 0)].Frame, frame);
    }

    /// <summary>Gives a changed chart copies of the parts that it has to leave to others: its workbook, drawing, style parts and theme override. The relationships keep their identifiers.</summary>
    /// <param name="frame">The frame with the changed chart.</param>
    /// <param name="own">The relationships of the chart part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="isChanged">Tells whether the parts of a chart have to be written.</param>
    public void Separate(ChartShape frame, RelationshipList own, ClonedParts parts, Func<ChartShape, ChartFrameReader, bool> isChanged)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(parts);
        foreach (Relationship relationship in own.ToArray())
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } && parts.Contains(part) && MustSplit(part, frame, isChanged))
            {
                _ = own.Remove(relationship.Id);
                _ = own.AddInternal(relationship.Type, parts.Copy(part), relationship.Id);
            }
        }
    }

    private void Add(PartName part, ChartShape frame, ChartFrameReader home)
    {
        if (!_users.TryGetValue(part, out List<(ChartShape Frame, ChartFrameReader Home)>? users))
        {
            _users.Add(part, users = []);
        }

        users.Add((frame, home));
    }
}
