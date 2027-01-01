// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.SmartArt;

/// <summary>
/// One shape of a node: its overrides (<c>dgm:spPr</c> and the <c>cust*</c> attributes) and its effective formatting (spec 18 section 3.4, FR-SMA-060 to FR-SMA-063, FR-SMA-066). A member
/// that is <see langword="null"/> is inherited from the styles of the diagram.
/// </summary>
/// <remarks>
/// As in PowerPoint, the main shape of a node keeps its fill, line, effects and 3D on every node that it shows, so they stay with the nodes when the layout changes. The geometry, the placement,
/// and the formats of a shape that only belongs to a node are on its presentation point. Every change makes the cached drawing stale.
/// </remarks>
public sealed class SmartArtShapeFormat
{
    private readonly SmartArtPoint _point;

    internal SmartArtShapeFormat(SmartArtPoint point)
    {
        _point = point;
    }

    /// <summary>Gets the name of the layout node of the shape (<c>prSet@presName</c>).</summary>
    public string PresentationName => _point.PropertySet?.PresentationName ?? string.Empty;

    /// <summary>Gets the style label of the shape (<c>prSet@presStyleLbl</c>), or <see langword="null"/> for a point without an output shape.</summary>
    public string? StyleLabel => _point.PropertySet?.StyleLabel;

    /// <summary>Gets or sets the fill override.</summary>
    public Fill? Fill
    {
        get => Get(static format => format.Fill);
        set => Change(static format => format.Fill, static (format, member) => format.Fill = member, value);
    }

    /// <summary>Gets or sets the line override; a member it leaves out is inherited.</summary>
    public LineProperties? Line
    {
        get => Get(static format => format.Line);
        set => Change(static format => format.Line, static (format, member) => format.Line = member, value);
    }

    /// <summary>Gets or sets the effects override.</summary>
    public EffectProperties? Effects
    {
        get => Get(static format => format.Effects);
        set => Change(static format => format.Effects, static (format, member) => format.Effects = member, value);
    }

    /// <summary>Gets or sets the scene override.</summary>
    public Scene3D? Scene3D
    {
        get => Get(static format => format.Scene3D);
        set => Change(static format => format.Scene3D, static (format, member) => format.Scene3D = member, value);
    }

    /// <summary>Gets or sets the shape 3D override.</summary>
    public Shape3D? Shape3D
    {
        get => Get(static format => format.Shape3D);
        set => Change(static format => format.Shape3D, static (format, member) => format.Shape3D = member, value);
    }

    /// <summary>Gets the geometry that replaces the shape of the layout node, or <see langword="null"/> (FR-SMA-062).</summary>
    public ShapeGeometry? Geometry => _point.ShapeProperties?.Geometry;

    /// <summary>Gets or sets the placement that a person gave the shape; setting a record without values removes it.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public CustomPlacement Placement
    {
        get => CustomPlacement.From(_point.PropertySet?.CustomPlacement);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            PointCustomPlacement placement = value.ToPoint();
            if (value == Placement || _point.PropertySet is not { } properties)
            {
                return;
            }

            SmartArtDiagram diagram = Diagram;
            using var batch = ChangeBatch.Begin(diagram);
            properties.CustomPlacement = placement;
            diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
        }
    }

    internal SmartArtPoint Point => _point;

    internal bool HasOverrides => _point.PropertySet?.CustomPlacement is not null || HasShapeOverrides(_point);

    private SmartArtDiagram Diagram => _point.FindAncestor<SmartArtDiagram>()
        ?? throw new InvalidOperationException("The shape of the point " + _point.ModelId + " was removed from its diagram.");

    /// <summary>Replaces the shape of the layout node with a preset shape (<c>a:prstGeom</c>).</summary>
    /// <param name="preset">The shape.</param>
    public void SetGeometry(PresetShape preset)
    {
        SetGeometry(PresetGeometry.Create(preset));
    }

    /// <summary>Removes the geometry override, so that the layout node gives the shape again.</summary>
    public void ClearGeometry()
    {
        SetGeometry((ShapeGeometry?)null);
    }

    /// <summary>Returns the formatting that the shape is shown with, with the source level of each value (FR-SMA-066).</summary>
    /// <returns>The effective formatting, as of the presentation points that the diagram has.</returns>
    public SmartArtEffectiveFormat GetEffective()
    {
        return SmartArtEffectiveValues.Get(_point);
    }

    internal static bool HasShapeOverrides(SmartArtPoint point)
    {
        return point.ShapeProperties is { } properties
            && (properties.Fill is not null || properties.Line is not null || properties.Effects is not null
                || properties.Scene3D is not null || properties.Shape3D is not null || properties.Geometry is not null);
    }

    // The points that keep the formats of the shape: all that its text comes from, when it is the main shape of the first of them, or else its own one.
    internal IReadOnlyList<SmartArtPoint> FindFormattedPoints()
    {
        if (_point.FindAncestor<SmartArtDiagram>() is not { } diagram)
        {
            return [_point];
        }

        SmartArtPoint[] shown = [.. diagram.Data.GetConnectionsTo(_point.ModelId)
            .Where(static connection => connection.Type == ConnectionType.PresentationOf && connection.Source is not null)
            .OrderBy(static connection => connection.DestinationOrder)
            .Select(static connection => connection.Source!)];
        return shown.Length > 0 && ReferenceEquals(SmartArtShapePoints.Primary(diagram, shown[0], SmartArtShapePoints.OfNode(diagram.Data, shown[0])), _point) ? shown : [_point];
    }

    // Takes every override away.
    internal static void Clear(SmartArtPoint point)
    {
        if (point.ShapeProperties is { } shape && HasShapeOverrides(point))
        {
            ClearFormats(point, with3D: true);
            shape.Geometry = null;
        }

        if (point.PropertySet is { CustomPlacement: not null } properties)
        {
            properties.CustomPlacement = null;
        }
    }

    // Takes the formats away that a change of the colors or the quick style replaces.
    internal static void ClearFormats(SmartArtPoint point, bool with3D)
    {
        if (point.ShapeProperties is not { } shape || !HasShapeOverrides(point))
        {
            return;
        }

        shape.Format.Fill = null;
        shape.Format.Line = null;
        shape.Format.Effects = null;
        if (with3D)
        {
            shape.Format.Scene3D = null;
            shape.Format.Shape3D = null;
        }
    }

    private void SetGeometry(ShapeGeometry? geometry)
    {
        if (Equals(Geometry, geometry))
        {
            return;
        }

        SmartArtDiagram diagram = Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        (_point.ShapeProperties ??= new SmartArtShapeProperties()).Geometry = geometry;
        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
    }

    // What the presentation point says goes first, as in the drawing; files of other programs, and of earlier versions, have formats there.
    private T? Get<T>(Func<ShapeFormat, T?> member)
        where T : class
    {
        return (_point.ShapeProperties is { } own ? member(own.Format) : null)
            ?? (FindFormattedPoints()[0].ShapeProperties is { } shown ? member(shown.Format) : null);
    }

    private void Change<T>(Func<ShapeFormat, T?> get, Action<ShapeFormat, T?> set, T? value)
        where T : class
    {
        IReadOnlyList<SmartArtPoint> points = FindFormattedPoints();
        if (value is null && !points.Append(_point).Any(Declares))
        {
            return;
        }

        SmartArtDiagram diagram = Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        if (!points.Contains(_point) && Declares(_point))
        {
            set(_point.ShapeProperties!.Format, null);
        }

        foreach (SmartArtPoint point in points)
        {
            set((point.ShapeProperties ??= new SmartArtShapeProperties()).Format, value);
        }

        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);

        bool Declares(SmartArtPoint point)
        {
            return point.ShapeProperties is { } properties && get(properties.Format) is not null;
        }
    }
}
