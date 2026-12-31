// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// The geometry of a connector (spec 09 section 3.4, T09.28.01, T09.06.02).
public sealed partial class Connector
{
    /// <summary>
    /// Gets or sets the geometry of the connector: usually the preset <c>line</c>, <c>straightConnector1</c> or one of the bent or curved connectors
    /// (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18). It is never <see langword="null"/>: a connector that declares none, such as a new one, is a <c>line</c>.
    /// A connector of a file can have another preset or custom geometry (<c>a:custGeom</c>, §20.1.9.8), which it keeps.
    /// </summary>
    /// <remarks>
    /// The geometry is an immutable value that is replaced as a whole and may be shared by any number of shapes. Assigning a geometry equal to the one
    /// that the connector declares changes nothing; any other assignment records one change. The frame and the ends stay as they are.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>. Nothing changes.</exception>
    /// <exception cref="ArgumentException">
    /// The value is custom geometry or another preset than <c>line</c>, <c>straightConnector1</c>, <c>bentConnector2</c> to <c>5</c> and
    /// <c>curvedConnector2</c> to <c>5</c>, and the connector does not have it. PowerPoint repairs a file with such a connector and removes all shapes of
    /// the slide; a <see cref="VectorShape"/> can have every geometry. Nothing changes.
    /// </exception>
    public ShapeGeometry Geometry
    {
        get => DeclaredGeometry ?? EffectiveGeometryResolver.GetDefault(this);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Allows(value) && !value.Equals(DeclaredGeometry))
            {
                throw new ArgumentException("A connector has a line or one of the straight, bent and curved connector presets; an auto shape can have every geometry.", nameof(value));
            }

            DeclaredGeometry = value;
        }
    }

    /// <summary>
    /// Returns the effective geometry of the connector (IR-SHP-009): the geometry that it declares (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18, or
    /// <c>a:custGeom</c>, §20.1.9.8); else, for a placeholder, that of its layout or master placeholder; else the preset <c>line</c>.
    /// </summary>
    /// <returns>The geometry, never <see langword="null"/>, with the level and the shape that declare it.</returns>
    /// <remarks>The result is cached per presentation version, as that of <see cref="Shape.GetEffectiveFrame"/>.</remarks>
    public EffectiveValue<ShapeGeometry> GetEffectiveGeometry()
    {
        return EffectiveGeometryResolver.Default.Get(this);
    }

    /// <summary>The presets that PowerPoint accepts in a connector (<c>p:cxnSp</c>), measured; every other geometry makes it repair the slide.</summary>
    internal static bool Allows(PresetShape preset)
    {
        return preset is PresetShape.Line or PresetShape.StraightConnector1
            or PresetShape.BentConnector2 or PresetShape.BentConnector3 or PresetShape.BentConnector4 or PresetShape.BentConnector5
            or PresetShape.CurvedConnector2 or PresetShape.CurvedConnector3 or PresetShape.CurvedConnector4 or PresetShape.CurvedConnector5;
    }

    internal static bool Allows(ShapeGeometry geometry)
    {
        return geometry is PresetGeometry preset && Allows(preset.Preset);
    }
}
