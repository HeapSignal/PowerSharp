// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>How <see cref="SmartArtDiagram.SetLayout(SmartArtLayout, LayoutChangeOptions)"/> changes the layout.</summary>
/// <param name="KeepNodeFormatting">Whether nodes keep the formatting that they have of their own: fill, line, effects, 3D and the sign that their text has a size of its own. What belongs to a shape of the old layout goes either way.</param>
/// <param name="Library">The library of the definition; <see langword="null"/> for <see cref="SmartArtLibrary.BuiltIn"/>.</param>
public sealed record LayoutChangeOptions(bool KeepNodeFormatting = true, SmartArtLibrary? Library = null);
