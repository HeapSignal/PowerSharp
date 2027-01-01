// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Which parts a signature must cover to cover the document (FR-SEC-120, T32.05.06).
/// </summary>
/// <remarks>
/// <para>
/// The profile is the one of PowerPoint, measured on a deck that PowerPoint 16.0 build 20729 signed (T32.06.07): the signature structure, the core properties, the extended
/// properties and the thumbnail are left out, with the package relationships that lead to them, and everything else is signed. That deck has no custom properties, so what
/// PowerPoint does with them is not known; they are content here. Excluded parts are still listed as uncovered.
/// </para>
/// <para>
/// A relationships part is covered when it has a verified reference and its Relationships Transform selects every relationship of the part; a
/// relationship that leads to the signature structure or to an excluded part need not be selected.
/// </para>
/// </remarks>
internal static class OfficeSigningProfile
{
    private static readonly string[] s_excludedRelationships =
    [
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties",
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/metadata/core-properties",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties",
    ];

    /// <summary>Decides whether the verified references of a manifest cover the document.</summary>
    /// <param name="package">The signed package.</param>
    /// <param name="structure">The parts of the signature structure.</param>
    /// <param name="manifest">The verification of the manifest.</param>
    /// <returns><see langword="true"/> when every other part and relationship is covered.</returns>
    internal static bool CoversDocument(OpcPackage package, HashSet<PartName> structure, ManifestVerification manifest)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(manifest);
        if (package.HasHiddenItems)
        {
            // No reference tells which of two items with one name it is about.
            return false;
        }

        var verified = new Dictionary<string, RelationshipSelection?>(StringComparer.OrdinalIgnoreCase);
        foreach (ManifestReferenceResult reference in manifest.References)
        {
            if (reference is { IsValid: true, Reference: { } resolved })
            {
                verified[resolved.Part.Value] = reference.Selection;
            }
        }

        HashSet<PartName> excluded = ExcludedParts(package, structure);
        if (!RelationshipsCovered("/_rels/.rels", package.Relationships, excluded, verified))
        {
            return false;
        }

        foreach (OpcPart part in package.Parts)
        {
            if (excluded.Contains(part.Name))
            {
                continue;
            }

            string name = part.Name.Value;
            int slash = name.LastIndexOf('/');
            string relationships = string.Concat(name.AsSpan(0, slash), "/_rels/", name.AsSpan(slash + 1), ".rels");
            if (!verified.ContainsKey(name) || !RelationshipsCovered(relationships, part.Relationships, excluded, verified))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the parts that need not be covered: the signature structure and the property parts that PowerPoint leaves out.</summary>
    /// <param name="package">The package.</param>
    /// <param name="structure">The parts of the signature structure.</param>
    /// <returns>The parts.</returns>
    /// <remarks>Another relationship to such a part makes it content: nobody can take a slide out of the signature by naming it the thumbnail of the package.</remarks>
    internal static HashSet<PartName> ExcludedParts(OpcPackage package, HashSet<PartName> structure)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(structure);
        var properties = new HashSet<PartName>();
        var content = new HashSet<PartName>();
        foreach (Relationship relationship in package.Relationships)
        {
            if (relationship.ResolvedTarget is { } target)
            {
                (IsProperties(relationship.Type) ? properties : content).Add(target);
            }
        }

        foreach (OpcPart part in package.Parts)
        {
            foreach (Relationship relationship in part.Relationships)
            {
                if (relationship.ResolvedTarget is { } target)
                {
                    content.Add(target);
                }
            }
        }

        properties.ExceptWith(content);
        properties.UnionWith(structure);
        return properties;
    }

    private static bool IsProperties(string type)
    {
        foreach (string excluded in s_excludedRelationships)
        {
            if (string.Equals(type, excluded, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether a relationship must be covered: every one but those that lead to an excluded part.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <param name="excluded">The parts of <see cref="ExcludedParts"/>.</param>
    /// <returns><see langword="true"/> when a signature of the document selects it.</returns>
    internal static bool MustCover(Relationship relationship, HashSet<PartName> excluded)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(excluded);
        return relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } target || !excluded.Contains(target);
    }

    private static bool RelationshipsCovered(
        string relationshipsPart,
        RelationshipList relationships,
        HashSet<PartName> excluded,
        Dictionary<string, RelationshipSelection?> verified)
    {
        bool referenced = verified.TryGetValue(relationshipsPart, out RelationshipSelection? selection);
        foreach (Relationship relationship in relationships)
        {
            if (!MustCover(relationship, excluded))
            {
                continue;
            }

            if (!referenced || selection is null || !selection.Selects(relationship.Id, relationship.Type))
            {
                return false;
            }
        }

        return true;
    }
}
