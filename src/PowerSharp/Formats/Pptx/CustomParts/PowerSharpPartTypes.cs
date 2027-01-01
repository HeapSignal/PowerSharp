// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.CustomParts;

/// <summary>
/// Where the C2PA manifest store of a deck lies in a package (spec 40 FR-ENH-162, SR-ENH-001; C2PA 2.4, appendix A.6.3): an entry of its own that no relationship leads to. PowerPoint opens a deck
/// with it and leaves it out when it saves, because the manifest does not fit the new bytes. Earlier builds had a part with a relationship (decision D-014), which is still read.
/// </summary>
internal static class PowerSharpPartTypes
{
    /// <summary>The content type of the manifest store.</summary>
    public const string ProvenanceContentType = "application/c2pa";

    /// <summary>The extension that the content types of the package give <see cref="ProvenanceContentType"/>.</summary>
    public const string ProvenanceExtension = "c2pa";

    /// <summary>The type of the relationship that leads to <see cref="EarlierProvenancePart"/>.</summary>
    public const string EarlierProvenanceRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/provenance";

    /// <summary>Gets the name of the entry that C2PA defines.</summary>
    public static PartName ProvenancePart { get; } = PartName.Parse("/META-INF/content_credential.c2pa");

    /// <summary>Gets the name of the part that earlier builds wrote.</summary>
    public static PartName EarlierProvenancePart { get; } = PartName.Parse("/powersharp/provenance/manifest.c2pa");

    /// <summary>Tells whether the package that a presentation was loaded from has a manifest store that a save keeps.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when it has one.</returns>
    public static bool HasProvenance(Presentation presentation)
    {
        return FindProvenance(presentation) is not null;
    }

    /// <summary>Finds the manifest store that a presentation was loaded with and that a save keeps.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The part, or <see langword="null"/>.</returns>
    public static PreservedPart? FindProvenance(Presentation presentation)
    {
        return Find(ProvenancePart) ?? Find(EarlierProvenancePart);

        PreservedPart? Find(PartName name)
        {
            return presentation.PreservedPartsOrNull is { } parts && !presentation.IsPreservedPartRemoved(name) && parts.TryGetPart(name, out PreservedPart? part) ? part : null;
        }
    }
}
