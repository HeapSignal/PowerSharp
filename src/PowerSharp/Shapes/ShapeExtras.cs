// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>What few shapes declare. A shape refers to one object of them, which it replaces when one changes, so that the thousands of shapes without any stay small (NFR-NFR-101).</summary>
internal sealed record ShapeExtras
{
    /// <summary>Gets the object of a shape that declares none of them.</summary>
    public static ShapeExtras None { get; } = new();

    /// <summary>Gets the markup-compatibility block the shape was read from.</summary>
    public AlternateContentInfo? AlternateContent { get; init; }

    /// <summary>Gets the geometry of a shape in the sketched style.</summary>
    public SketchedGeometry? SketchedGeometry { get; init; }

    /// <summary>Gets the click action.</summary>
    public Hyperlink? ClickAction { get; init; }

    /// <summary>Gets the hover action.</summary>
    public Hyperlink? HoverAction { get; init; }

    /// <summary>Gets the title of the alternative text.</summary>
    public string? AltTextTitle { get; init; }

    /// <summary>Gets the black-and-white mode.</summary>
    public GrayscaleMode? BlackWhiteMode { get; init; }

    /// <summary>Gets the token of a black-and-white mode that is not in the schema.</summary>
    public string? UnknownBlackWhiteModeToken { get; init; }
}
