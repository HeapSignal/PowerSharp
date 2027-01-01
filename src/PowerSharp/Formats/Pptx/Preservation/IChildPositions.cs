// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// The children of an element that a reader has mapped so far, from which a frame of <see cref="PreservedXmlRecorder"/> gets its anchors. The trackers of the
/// readers are it themselves, because a function for each element would be more bytes than the tracker.
/// </summary>
internal interface IChildPositions
{
    /// <summary>Gives the number of mapped children in front of a position.</summary>
    /// <param name="childIndex">The position among the child elements.</param>
    /// <returns>The number.</returns>
    int KnownBefore(int childIndex);
}
