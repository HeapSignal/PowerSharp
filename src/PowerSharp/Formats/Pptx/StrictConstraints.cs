// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The content that a Transitional document of the PPTX family can hold and a Strict one cannot (spec 21 section 6.9, FR-PPTX-184): what a save as Strict drops with <c>PS2116</c>, or refuses
/// when <see cref="PptxSaveOptions.StrictContent"/> is <see cref="StrictContentPolicy.Fail"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Source.</b> The list is the difference between the schemas of ISO/IEC 29500-4 (Transitional) and ISO/IEC 29500-1 (Strict) for PresentationML, DrawingML, charts, diagrams and the shared
/// types, apart from the values whose syntax alone differs (<see cref="ConformanceValues"/>):
/// </para>
/// <list type="bullet">
/// <item>the attribute <c>spid</c> of <c>p:oleObj</c> and <c>p:control</c>, which names a VML shape;</item>
/// <item>the first-edition form of <c>p:modifyVerifier</c>: its twelve <c>crypt*</c>, <c>algIdExt*</c>, <c>spinCount</c>, <c>saltData</c> and <c>hashData</c> attributes. An element with no other
/// form is written in the ISO form when its hash is one of SHA-1 and SHA-2, and otherwise dropped as a whole, because an empty one asks for a password that nobody knows;</item>
/// <item><c>p:webPr</c> and <c>p:htmlPubPr</c> of the presentation properties;</item>
/// <item><c>c:legacyDrawingHF</c> of the print settings of a chart;</item>
/// <item>VML and the DrawingML compatibility vocabulary (<see cref="TransitionalOnlyContent.Default"/>): parts, relationships, elements, and the <c>mc:Choice</c> branches that require them. The
/// <c>mc:Fallback</c> of a block that loses its last choice takes the place of the block.</item>
/// </list>
/// <para>
/// <b>Not in the list.</b> Strict requires the picture of a <c>p:oleObj</c>, which Transitional leaves optional. There is nothing to drop, so an object without a picture is written as it is and
/// reported with <c>PS2116</c>, or refused like the rest.
/// </para>
/// </remarks>
internal static class StrictConstraints
{
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ModifyVerifier = "modifyVerifier";

    private static readonly FrozenSet<string> s_firstEditionVerifier = FrozenSet.Create(
        StringComparer.Ordinal,
        "algIdExt",
        "algIdExtSource",
        "cryptAlgorithmClass",
        "cryptAlgorithmSid",
        "cryptAlgorithmType",
        "cryptProvider",
        "cryptProviderType",
        "cryptProviderTypeExt",
        "cryptProviderTypeExtSource",
        "hashData",
        "saltData",
        "spinCount");

    private static readonly TransitionalOnlyContent s_registry = TransitionalOnlyContent.Default
        .WithElement("webProperties", PptxNames.PresentationMl, "webPr")
        .WithElement("htmlPublishing", PptxNames.PresentationMl, "htmlPubPr")
        .WithElement("legacyDrawingHF", Chart, "legacyDrawingHF");

    /// <summary>Gets what kind of Transitional-only content an element is.</summary>
    /// <param name="namespaceUri">The Transitional namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict has the element.</returns>
    public static string? FindElement(string namespaceUri, string localName)
    {
        return s_registry.FindElementKind(namespaceUri, localName);
    }

    /// <summary>Gets what kind of Transitional-only content a namespace is, for the <c>Requires</c> of a choice.</summary>
    /// <param name="namespaceUri">The namespace.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict output can hold it.</returns>
    public static string? FindNamespace(string namespaceUri)
    {
        return s_registry.FindNamespaceKind(namespaceUri);
    }

    /// <summary>Gets what kind of Transitional-only content a part is.</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict output can hold the part.</returns>
    public static string? FindPart(string contentType)
    {
        return s_registry.FindContentTypeKind(contentType);
    }

    /// <summary>Tells whether an attribute that is in no namespace exists in Transitional only.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="attribute">The name of the attribute.</param>
    /// <returns><see langword="true"/> when Strict does not have the attribute.</returns>
    public static bool IsTransitionalAttribute(string namespaceUri, string element, string attribute)
    {
        if (!string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            return false;
        }

        return element switch
        {
            "oleObj" or "control" => string.Equals(attribute, "spid", StringComparison.Ordinal),
            ModifyVerifier => s_firstEditionVerifier.Contains(attribute),
            _ => false,
        };
    }

    /// <summary>Tells whether an element is a <c>p:modifyVerifier</c>, which goes when it has the first-edition form only.</summary>
    /// <param name="namespaceUri">The Transitional namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> for <c>p:modifyVerifier</c>.</returns>
    public static bool IsModifyVerifier(string namespaceUri, string localName)
    {
        return string.Equals(localName, ModifyVerifier, StringComparison.Ordinal) && string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal);
    }

    /// <summary>
    /// Tells whether a <c>p:modifyVerifier</c> of the first edition can be written in the ISO form. Both forms hash the same way ([MS-OI29500] 2.1.1104), so the password stays the same.
    /// PowerPoint 16.0 writes only the first-edition form, with SHA-512, into Transitional files.
    /// </summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <returns><see langword="true"/> when the element has no ISO form yet, everything that the ISO form needs, and a hash that ISO/IEC 29500 names.</returns>
    public static bool CanRewriteVerifier(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.GetAttribute("hashValue") is null
            && reader.GetAttribute("algorithmName") is null
            && reader.GetAttribute("hashData") is not null
            && reader.GetAttribute("saltData") is not null
            && reader.GetAttribute("spinCount") is not null
            && reader.GetAttribute("algIdExt") is null
            && reader.GetAttribute("cryptAlgorithmClass") is null or "hash"
            && reader.GetAttribute("cryptAlgorithmType") is null or "typeAny"
            && HashOf(reader.GetAttribute("cryptAlgorithmSid")) is not null;
    }

    /// <summary>Writes the first-edition form in the ISO form, after <see cref="CanRewriteVerifier"/>.</summary>
    /// <param name="attributes">The attributes of the element.</param>
    public static void RewriteVerifier(List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var old = attributes.Where(static attribute => attribute.NamespaceUri.Length == 0 && s_firstEditionVerifier.Contains(attribute.LocalName))
            .ToDictionary(static attribute => attribute.LocalName, static attribute => attribute.Value, StringComparer.Ordinal);
        _ = attributes.RemoveAll(attribute => attribute.NamespaceUri.Length == 0 && old.ContainsKey(attribute.LocalName));
        attributes.Add((string.Empty, "algorithmName", string.Empty, HashOf(old["cryptAlgorithmSid"])!));
        attributes.Add((string.Empty, "hashValue", string.Empty, old["hashData"]));
        attributes.Add((string.Empty, "saltValue", string.Empty, old["saltData"]));
        attributes.Add((string.Empty, "spinValue", string.Empty, old["spinCount"]));
    }

    // The CryptoAPI identifiers of the hashes. MD5 (3) has no place in FR-SEC-091.
    private static string? HashOf(string? identifier)
    {
        return identifier switch
        {
            "4" => "SHA-1",
            "12" => "SHA-256",
            "13" => "SHA-384",
            "14" => "SHA-512",
            _ => null,
        };
    }
}
