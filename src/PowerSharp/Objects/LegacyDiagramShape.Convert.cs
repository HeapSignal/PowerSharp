// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Objects.Vml;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Objects;

/// <content>Conversion (spec 15 section 6.9).</content>
public sealed partial class LegacyDiagramShape
{
    /// <summary>
    /// Replaces the frame by a group of the shapes of the diagram, at the same place among the shapes and with the text kept (FR-MED-152). The group takes the name, the alternative text, the hyperlinks and the visibility of the frame.
    /// VML outside the subset of spec 15 section 6.9 is left out, which is reported with PS1507.
    /// </summary>
    /// <returns>The group.</returns>
    /// <exception cref="InvalidOperationException">The frame is not on a page, or nothing of the diagram can be converted; nothing changes then.</exception>
    /// <remarks>Converts the VML shapes (ECMA-376 Part 4) to DrawingML shapes.</remarks>
    public ShapeGroup ConvertToGroup()
    {
        ShapeList shapes = ParentCollection ?? throw new InvalidOperationException("Only a diagram on a page can be converted.");
        Rect2D frame = Transform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : default;
        Presentation? presentation = Presentation;
        int index = shapes.IndexOf(this);
        var group = new ShapeGroup();
        shapes.Insert(index, group);
        var converter = VmlToDrawingMl.Convert(_diagram, _shapeTypes, group, frame);
        if (converter.IsIncomplete || group.Shapes.Count == 0)
        {
            presentation?.EditDiagnostics?.Report(DiagnosticDescriptors.LegacyDiagramCouldNotBeConverted, elementRef: HyperlinkQuery.FormatRef(this));
        }

        if (group.Shapes.Count == 0)
        {
            _ = shapes.Remove(group);
            throw new InvalidOperationException("Nothing of the diagram can be converted to shapes.");
        }

        CopyIdentity(group);
        group.CopyHyperlinksFrom(this);
        _ = shapes.Remove(this);
        return group;
    }

    /// <summary>
    /// Replaces the frame by a SmartArt diagram with the text of the nodes and their levels, at the same place among the shapes (FR-MED-153). The diagram takes the ID, the name and the alternative text
    /// of the frame. An organization chart becomes <see cref="SmartArtLayout.OrganizationChart"/>, a cycle <see cref="SmartArtLayout.BasicCycle"/>, a radial diagram <see cref="SmartArtLayout.BasicRadial"/>,
    /// a pyramid <see cref="SmartArtLayout.BasicPyramid"/>, a Venn diagram <see cref="SmartArtLayout.BasicVenn"/> and a target <see cref="SmartArtLayout.BasicTarget"/>; colors and fonts are those of the
    /// new diagram.
    /// </summary>
    /// <returns>The diagram.</returns>
    /// <exception cref="InvalidOperationException">The frame is not on a page, its kind is <see cref="LegacyDiagramKind.Unknown"/>, or it has no text; nothing changes then.</exception>
    /// <remarks>Reads the nodes from the VML shapes and <c>o:relationtable</c> (ECMA-376 Part 4).</remarks>
    public DiagramShape ConvertToSmartArt()
    {
        if (ParentCollection is not { } shapes || Tree is not { } tree || Presentation is null)
        {
            throw new InvalidOperationException("Only a diagram on a page can be converted.");
        }

        if (!CanConvertToSmartArt(out string? reason))
        {
            throw new InvalidOperationException(reason);
        }

        SmartArtLayout layout = LegacyDiagramToSmartArt.LayoutOf(DiagramKind)!.Value;
        IReadOnlyList<SmartArtNodeSpec> nodes = LegacyDiagramToSmartArt.ReadNodes(_diagram, DiagramKind);

        Rect2D bounds = Transform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : default;
        var options = new SmartArtCreateOptions { Nodes = nodes };
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;
        using (ChangeBatch.Begin(tree))
        {
            DiagramShape frame = SmartArtBuilder.Create(
                shapes,
                bounds,
                SmartArtLibraryEntries.Layout(library, layout),
                SmartArtLibraryEntries.QuickStyle(library, options.QuickStyle),
                SmartArtLibraryEntries.Colors(library, options.ColorStyle),
                library,
                options,
                added =>
                {
                    SmartArtAnimationTargets.OnLegacyDiagramReplaced(this);
                    added.AltText = AltText;
                    added.AltTextTitle = AltTextTitle;
                    added.DeclaredDecorative = DeclaredDecorative;
                    added.IsHidden = IsHidden;
                    shapes.ReplaceKeepingId(this, added);
                    added.CopyHyperlinksFrom(this);
                });

            // The builder names new diagrams after their ID.
            frame.Name = Name;
            return frame;
        }
    }

    /// <summary>Tells whether <see cref="ConvertToSmartArt"/> can convert a diagram on a page.</summary>
    /// <param name="reason">Why not, when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a kind with a layout and at least one text.</returns>
    internal bool CanConvertToSmartArt([NotNullWhen(false)] out string? reason)
    {
        reason = LegacyDiagramToSmartArt.LayoutOf(DiagramKind) is null ? "A diagram of an unknown kind has no SmartArt layout. Convert it to a group."
            : LegacyDiagramToSmartArt.ReadNodes(_diagram, DiagramKind).Count == 0 ? "The diagram has no text to convert. Convert it to a group."
            : null;
        return reason is null;
    }

    /// <summary>Tells whether <see cref="ConvertToGroup"/> finds a shape that it can convert.</summary>
    /// <returns><see langword="true"/> when the group would have a shape.</returns>
    internal bool CanConvertToGroup()
    {
        var group = new ShapeGroup();
        _ = VmlToDrawingMl.Convert(_diagram, _shapeTypes, group, default);
        return group.Shapes.Count > 0;
    }

    private void CopyIdentity(ShapeGroup group)
    {
        group.Name = Name;
        group.AltText = AltText;
        group.AltTextTitle = AltTextTitle;
        group.DeclaredDecorative = DeclaredDecorative;
        group.IsHidden = IsHidden;
        group.IsUserDrawn = IsUserDrawn;
    }

    // The group that rendering draws, attached where the frame is and not added to the page, so that the presentation does not change (FR-MED-154). A save to a format without these diagrams writes it
    // with the name, the alternative text and the hyperlinks of the frame.
    internal (ShapeGroup? Group, bool IsIncomplete) BuildPreviewGroup(bool isSaved = false)
    {
        Rect2D frame = Transform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : default;
        var group = new ShapeGroup();
        var converter = VmlToDrawingMl.Convert(_diagram, _shapeTypes, group, frame);
        if (group.Shapes.Count == 0 || Parent is not { } parent)
        {
            return (null, true);
        }

        if (isSaved)
        {
            CopyIdentity(group);
            group.CopyHyperlinksFrom(this);
        }

        group.AttachTo(parent);
        return (group, converter.IsIncomplete);
    }
}
