// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>What a <see cref="PlaceholderKind"/> makes (spec 07 section 6.12).</summary>
internal static class PlaceholderKindMap
{
    /// <summary>Gets the placeholder type and orientation of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The type and the orientation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member.</exception>
    internal static (PlaceholderRole Type, PlaceholderOrientation Orientation) Of(PlaceholderKind kind)
    {
        const PlaceholderOrientation Horizontal = PlaceholderOrientation.Horizontal;
        const PlaceholderOrientation Vertical = PlaceholderOrientation.Vertical;
        return kind switch
        {
            PlaceholderKind.Content => (PlaceholderRole.Object, Horizontal),
            PlaceholderKind.VerticalContent => (PlaceholderRole.Object, Vertical),
            PlaceholderKind.Text => (PlaceholderRole.Body, Horizontal),
            PlaceholderKind.VerticalText => (PlaceholderRole.Body, Vertical),
            PlaceholderKind.Picture => (PlaceholderRole.Picture, Horizontal),
            PlaceholderKind.Chart => (PlaceholderRole.Chart, Horizontal),
            PlaceholderKind.Table => (PlaceholderRole.Table, Horizontal),
            PlaceholderKind.SmartArt => (PlaceholderRole.Diagram, Horizontal),
            PlaceholderKind.Media => (PlaceholderRole.Media, Horizontal),
            PlaceholderKind.OnlineImage => (PlaceholderRole.ClipArt, Horizontal),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a placeholder kind."),
        };
    }
}
