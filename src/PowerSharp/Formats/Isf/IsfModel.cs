// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Formats.Isf;

/// <summary>What the reader of the Ink Serialized Format found.</summary>
internal enum IsfStatus
{
    /// <summary>Every stroke was read.</summary>
    Ok,

    /// <summary>The stream is well-formed as far as it was read and has no stroke with points.</summary>
    Empty,

    /// <summary>The stream has another version than 1.0, which is stored as 0; a reader has to stop there.</summary>
    UnknownVersion,

    /// <summary>The stream is shorter than it says, or a number in it can not be right.</summary>
    Damaged,

    /// <summary>The points are compressed with a Huffman table, or a part of one, that is not known: the format description names the tables and does not print them (<see cref="IsfHuffmanTables"/>).</summary>
    HuffmanTables,

    /// <summary>The stream has an item whose layout the format description does not give.</summary>
    UnknownItem,

    /// <summary>The stream has more strokes or points than the limits allow.</summary>
    OverLimit,
}

/// <summary>How the strokes that name it are drawn: the values of a drawing attributes block, with the defaults for what it leaves out.</summary>
internal sealed record IsfDrawingAttributes
{
    /// <summary>The attributes of a stroke when the stream has none.</summary>
    internal static IsfDrawingAttributes Default { get; } = new();

    /// <summary>Gets the <c>COLORREF</c>: red in the lowest byte, then green and blue. The default is black.</summary>
    internal uint ColorRef { get; init; }

    /// <summary>Gets the width of the pen in ink units, or <see langword="null"/> for the default.</summary>
    internal uint? Width { get; init; }

    /// <summary>Gets the height of the pen in ink units, or <see langword="null"/> when it is that of the width.</summary>
    internal uint? Height { get; init; }

    /// <summary>Gets the tip; 0 is the ball, the default.</summary>
    internal uint Tip { get; init; }

    /// <summary>Gets the transparency: 0 is opaque.</summary>
    internal uint Transparency { get; init; }

    /// <summary>Gets the raster operation, or <see langword="null"/> when none is stated.</summary>
    internal uint? RasterOperation { get; init; }
}

/// <summary>One point of a stroke, after the transform of the stroke.</summary>
/// <param name="X">The x-coordinate in ink units.</param>
/// <param name="Y">The y-coordinate in ink units.</param>
/// <param name="Pressure">The pressure from 0 to 1 over the range that the metrics give, or <see langword="null"/> when the stroke has none.</param>
internal readonly record struct IsfPoint(double X, double Y, float? Pressure);

/// <summary>One stroke with at least one point.</summary>
/// <param name="points">The points.</param>
/// <param name="attributes">How it is drawn.</param>
internal sealed class IsfStroke(IsfPoint[] points, IsfDrawingAttributes attributes)
{
    public IsfPoint[] Points { get; } = points;

    public IsfDrawingAttributes Attributes { get; } = attributes;
}

/// <summary>The result of a read: the strokes, or the reason why there are none.</summary>
/// <param name="status">What was found.</param>
/// <param name="strokes">The strokes in drawing order; empty unless <paramref name="status"/> is <see cref="IsfStatus.Ok"/>.</param>
/// <param name="pointCount">The points of all strokes.</param>
internal sealed class IsfResult(IsfStatus status, IReadOnlyList<IsfStroke> strokes, int pointCount)
{
    public IsfStatus Status { get; } = status;

    public IReadOnlyList<IsfStroke> Strokes { get; } = strokes;

    public int PointCount { get; } = pointCount;
}
