// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Objects.Vml;

/// <summary>
/// The VML drawing part that a diagram of Office 2003 names a shape of, for a page that does not have it: that of a copy, an import or a diagram from a package inside a record
/// (<c>___PowerSharp_OOXML</c>). A save gives the page a part with it.
/// </summary>
/// <param name="ShapeId">The identifier of the VML shape (<c>com:legacyDrawing@spid</c>).</param>
/// <param name="Content">The bytes of the part.</param>
/// <param name="Related">What the relationships of the part lead to.</param>
internal sealed record LegacyDiagramDrawing(string ShapeId, byte[] Content, ImmutableArray<LegacyDiagramPart> Related)
{
    /// <summary>Tells whether another diagram has the same drawing, so that one part serves both.</summary>
    /// <param name="other">The drawing of the other diagram.</param>
    /// <returns><see langword="true"/> when the bytes and the related parts are the same.</returns>
    public bool HasSamePart(LegacyDiagramDrawing other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Content.AsSpan().SequenceEqual(other.Content)
            && Related.Length == other.Related.Length
            && Related.Zip(other.Related).All(static pair => pair.First.IsSameAs(pair.Second));
    }
}

/// <summary>A relationship of a VML drawing part, with the part that it leads to.</summary>
/// <param name="Id">The identifier, which the VML names.</param>
/// <param name="Type">The type.</param>
/// <param name="Target">The name of the part, or the address outside the package.</param>
/// <param name="ContentType">The content type of the part, or <see langword="null"/> for an address outside the package.</param>
/// <param name="Content">The bytes of the part.</param>
internal sealed record LegacyDiagramPart(string Id, string Type, string Target, string? ContentType, byte[] Content)
{
    /// <summary>Tells whether another relationship has the same identifier and content.</summary>
    /// <param name="other">The other relationship.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool IsSameAs(LegacyDiagramPart other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Id == other.Id && Type == other.Type && Target == other.Target && ContentType == other.ContentType && Content.AsSpan().SequenceEqual(other.Content);
    }
}
