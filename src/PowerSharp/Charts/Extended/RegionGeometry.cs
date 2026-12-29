// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>A place on the earth in degrees.</summary>
/// <param name="Latitude">The latitude, from -90 in the south to 90 in the north.</param>
/// <param name="Longitude">The longitude, from -180 in the west to 180 in the east.</param>
public readonly record struct GeoPoint(double Latitude, double Longitude);

/// <summary>The outline of a region that a map gets from the caller; see <see cref="RegionMapSettings.SetGeometry"/>.</summary>
public sealed class RegionGeometry
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="name">The name of the region as the categories of the map have it.</param>
    /// <param name="rings">The closed lines around the parts of the region and around the holes in them, each with at least 3 places. The last place need not repeat the first.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, there is no ring, a ring has fewer than 3 places, or a place is not on the earth.</exception>
    public RegionGeometry(string name, IReadOnlyList<IReadOnlyList<GeoPoint>> rings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(rings);
        if (rings.Count == 0)
        {
            throw new ArgumentException("A region needs at least one ring.", nameof(rings));
        }

        foreach (IReadOnlyList<GeoPoint> ring in rings)
        {
            if (ring is null || ring.Count < 3)
            {
                throw new ArgumentException("A ring needs at least 3 places.", nameof(rings));
            }

            foreach (GeoPoint point in ring)
            {
                if (!(Math.Abs(point.Latitude) <= 90 && Math.Abs(point.Longitude) <= 180))
                {
                    throw new ArgumentException("A latitude is from -90 to 90 and a longitude from -180 to 180 degrees.", nameof(rings));
                }
            }
        }

        Name = name;
        Rings = rings;
    }

    /// <summary>Gets the name of the region.</summary>
    public string Name { get; }

    /// <summary>Gets the lines around the region and the holes in it.</summary>
    public IReadOnlyList<IReadOnlyList<GeoPoint>> Rings { get; }

    /// <summary>Gets the identifier that the data of the map can name the region by (<see cref="DataSeries.EntityIds"/>), or <see langword="null"/> to number the regions.</summary>
    public string? Id { get; init; }
}
