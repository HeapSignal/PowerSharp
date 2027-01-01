// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Reads a relationships part into a <see cref="RelationshipList"/> (ECMA-376-2:2021 clause 9.3, FR-PKG-150 to FR-PKG-158,
/// FR-PKG-163, SR-PKG-004).
/// </summary>
/// <remarks>
/// <para>
/// The part is read with the safe XML reader (<see cref="SafeXml"/>), so DTDs, resolvers and the XML limits are handled there. The root must be
/// <c>Relationships</c> in <c>http://schemas.openxmlformats.org/package/2006/relationships</c>; any other root gives an empty collection and
/// PS0636. Children that are not <c>Relationship</c> in that namespace are ignored, and so are attributes other than <c>Id</c>, <c>Type</c>,
/// <c>Target</c> and <c>TargetMode</c>. A malformed document is an <see cref="XmlException"/>, as for every XML part, unless
/// <see cref="RelationshipsReadOptions.KeepsReadBeforeDamage"/> asks for the relationships before the fault, as the package model does.
/// </para>
/// <para>
/// A <c>Relationship</c> without <c>Id</c>, <c>Type</c> or <c>Target</c>, or whose <c>Id</c> is not an <c>xsd:ID</c>, is ignored and reported with
/// PS0636. A duplicate <c>Id</c> keeps the first and reports PS0630. <c>TargetMode</c> is read case-sensitively; absent it is internal, and
/// anything but <c>Internal</c> and <c>External</c> is internal and reports PS0631. Internal targets are resolved against the source part
/// (PS0632 when they do not resolve; the relationship is kept with its target as written), and with
/// <see cref="RelationshipsReadOptions.PartExists"/> checked for existence (PS0633; the relationship is kept). External targets are kept as
/// written and never looked at. Targets and types are never changed, except for the case of a known type (PS0634, see
/// <see cref="RelationshipsReadOptions.KnownTypes"/>).
/// </para>
/// <para>
/// A relationships part that belongs to a relationships part is ignored with PS0635 without being read (FR-PKG-157). Every
/// <c>Relationship</c> element counts against <see cref="PowerSharp.Primitives.Limits.ResourceLimits.MaxRelationshipsPerPart"/>, and the
/// element that exceeds it fails with PS0511 before anything more is read (FR-PKG-163).
/// </para>
/// </remarks>
public static class RelationshipsReader
{
    /// <summary>The namespace of relationships parts (SR-PKG-004).</summary>
    public const string Namespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string RootName = "Relationships";
    private const string RelationshipName = "Relationship";
    private const string InternalMode = "Internal";
    private const string ExternalMode = "External";

    /// <summary>Reads a relationships part.</summary>
    /// <param name="input">The bytes of the part. The method does not close it.</param>
    /// <param name="relationshipsPart">The name of the relationships part, for example <c>/ppt/_rels/presentation.xml.rels</c> or <see cref="PartName.PackageRelationships"/>. It decides the source that internal targets resolve against.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="options">What the caller knows about the package, or <see langword="null"/> for nothing.</param>
    /// <returns>The relationships, in the order of the file; empty when the part was ignored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relationshipsPart"/> is not the name of a relationships part, or <paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part has more relationships than <see cref="PowerSharp.Primitives.Limits.ResourceLimits.MaxRelationshipsPerPart"/>, or exceeds another XML limit.</exception>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    public static RelationshipList Read(Stream input, PartName relationshipsPart, OperationScope scope, RelationshipsReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        if (!relationshipsPart.IsRelationshipsPart)
        {
            throw new ArgumentException("The part name is not the name of a relationships part.", nameof(relationshipsPart));
        }

        PartName? source = relationshipsPart.GetSourcePartName();
        var collection = new RelationshipList(source);
        string partText = MessageText.Sanitize(relationshipsPart.Value);
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        if (source is { } owner && owner.IsRelationshipsPart)
        {
            // Relationships of a relationships part are not part of the model (FR-PKG-157); the stream is not read.
            diagnostics.Report(DiagnosticDescriptors.RelationshipsOfRelationshipsPart, new DiagnosticLocation(PartName: partText));
            return collection;
        }

        try
        {
            ReadInto(collection, input, partText, scope, options);
        }
        catch (XmlException exception) when (options is { KeepsReadBeforeDamage: true })
        {
            DiagnosticLocation location = exception.LineNumber > 0
                ? new DiagnosticLocation(PartName: partText, Line: exception.LineNumber, Column: exception.LinePosition > 0 ? exception.LinePosition : null)
                : new DiagnosticLocation(PartName: partText);
            diagnostics.Report(DiagnosticDescriptors.InvalidRelationshipsPart, location, deduplicationKey: "xml");
            MarkIncomplete(collection);
        }

        return collection;
    }

    private static void MarkIncomplete(RelationshipList collection)
    {
        collection.IsIncomplete = true;
        collection.WasRepaired = true;
    }

    private static void ReadInto(RelationshipList collection, Stream input, string partText, OperationScope scope, RelationshipsReadOptions? options)
    {
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, partText, null, options?.ContentLength);
        if (reader.MoveToContent() != XmlNodeType.Element
            || !string.Equals(reader.NamespaceURI, Namespace, StringComparison.Ordinal)
            || !string.Equals(reader.LocalName, RootName, StringComparison.Ordinal))
        {
            diagnostics.Report(DiagnosticDescriptors.InvalidRelationshipsPart, LocationOf(reader, partText));
            if (options is { Repair: true })
            {
                MarkIncomplete(collection);
            }

            return;
        }

        long maxRelationships = scope.Limits.MaxRelationshipsPerPart;
        var context = new ReadContext(scope, collection, partText, options);
        long count = 0;
        bool more = !reader.IsEmptyElement && reader.Read();
        while (more)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.EndElement:
                    // The end of the root: the children below it are skipped as a whole.
                    more = false;
                    break;
                case XmlNodeType.Element:
                    if (string.Equals(reader.LocalName, RelationshipName, StringComparison.Ordinal)
                        && string.Equals(reader.NamespaceURI, Namespace, StringComparison.Ordinal))
                    {
                        count++;
                        if (count > maxRelationships)
                        {
                            diagnostics.ThrowLimitExceeded(LimitIds.MaxRelationshipsPerPart, maxRelationships, count, LocationOf(reader, partText));
                        }

                        ReadRelationship(reader, context);
                    }

                    reader.Skip();
                    more = !reader.EOF;
                    break;
                default:
                    more = reader.Read();
                    break;
            }
        }
    }

    private static void ReadRelationship(XmlReader reader, ReadContext context)
    {
        string? id = reader.GetAttribute("Id");
        string? type = reader.GetAttribute("Type");
        string? target = reader.GetAttribute("Target");
        if (id is null || type is null || target is null || !RelationshipList.IsValidId(id))
        {
            // Without a usable identifier, type and target the relationship cannot be referred to or followed.
            context.Report(DiagnosticDescriptors.InvalidRelationshipsPart, reader, key: null);
            return;
        }

        if (context.Collection.GetById(id) is not null)
        {
            context.Report(DiagnosticDescriptors.DuplicateRelationshipId, reader, id);
            context.Collection.WasRepaired |= context.Repair;
            return;
        }

        string? modeText = reader.GetAttribute("TargetMode");
        TargetMode mode = TargetMode.Internal;
        if (modeText is not null)
        {
            if (string.Equals(modeText, ExternalMode, StringComparison.Ordinal))
            {
                mode = TargetMode.External;
            }
            else if (context.Repair && TryReadMode(modeText, out mode))
            {
                context.ReportRepair(reader, id, "its target mode is written " + Quote(modeText));
            }
            else if (!string.Equals(modeText, InternalMode, StringComparison.Ordinal))
            {
                context.Report(DiagnosticDescriptors.InvalidTargetMode, reader, id);
            }
        }

        string? originalType = null;
        if (context.NormalizeStrictTypes)
        {
            string normalized = OoxmlNamespaces.ToTransitionalRelationshipType(type);
            if (!ReferenceEquals(normalized, type))
            {
                originalType = type;
                type = normalized;
            }
        }

        type = context.AcceptType(type, reader, id);
        if (mode == TargetMode.Internal && context.Repair)
        {
            target = RepairTarget(context, reader, id, target, modeText is null && type.EndsWith("/hyperlink", StringComparison.Ordinal), ref mode);
        }

        Relationship relationship = new(id, SharedStrings.Get(type), target, mode) { OriginalType = originalType };
        if (mode == TargetMode.Internal)
        {
            if (context.Collection.TryResolveTarget(target, out PartName resolved, out string? fragment))
            {
                relationship = relationship with { ResolvedTarget = resolved, Fragment = fragment };
                if (context.PartExists is { } exists && !exists(resolved))
                {
                    context.Report(DiagnosticDescriptors.DanglingRelationship, reader, id);
                }
            }
            else
            {
                context.Report(DiagnosticDescriptors.InvalidRelationshipTarget, reader, id);
            }
        }

        context.Collection.AddRead(relationship);
    }

    private static string Quote(string text)
    {
        return "'" + MessageText.Sanitize(text) + "'";
    }

    private static bool TryReadMode(string text, out TargetMode mode)
    {
        ReadOnlySpan<char> trimmed = text.AsSpan().Trim();
        mode = trimmed.Equals(ExternalMode, StringComparison.OrdinalIgnoreCase) ? TargetMode.External : TargetMode.Internal;
        return mode == TargetMode.External || trimmed.Equals(InternalMode, StringComparison.OrdinalIgnoreCase);
    }

    // The internal target that a text can only mean, when the text does not resolve as it is written; the text itself when there is none.
    private static string RepairTarget(ReadContext context, XmlReader reader, string id, string target, bool isLinkWithoutMode, ref TargetMode mode)
    {
        if (context.Collection.TryResolveTarget(target, out _, out _))
        {
            return target;
        }

        if (isLinkWithoutMode && IsAbsoluteUri(target))
        {
            mode = TargetMode.External;
            context.ReportRepair(reader, id, "the target of its link is an absolute address and no TargetMode says so");
            return target;
        }

        if (!PartName.TryNormalizeReference(target, out string normalized) || !context.Collection.TryResolveTarget(normalized, out _, out _))
        {
            return target;
        }

        // White space around a URI is not part of it (xsd:anyURI collapses it), so that alone breaks no rule.
        if (!target.AsSpan().Trim(" \t\r\n").SequenceEqual(normalized))
        {
            context.ReportRepair(reader, id, "its target is written " + Quote(target));
        }

        return normalized;
    }

    // A scheme of two letters or more and a colon (RFC 3986 clause 3.1); a single letter is a drive.
    private static bool IsAbsoluteUri(string text)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2 || !char.IsAsciiLetter(text[0]))
        {
            return false;
        }

        foreach (char c in text.AsSpan(0, colon))
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static DiagnosticLocation LocationOf(XmlReader reader, string partText)
    {
        return reader is IXmlLineInfo info && info.HasLineInfo()
            ? new DiagnosticLocation(PartName: partText, Line: info.LineNumber, Column: info.LinePosition)
            : new DiagnosticLocation(PartName: partText);
    }

    /// <summary>What the loop over the elements needs, so that the per-relationship work has few arguments.</summary>
    private sealed class ReadContext
    {
        private readonly OperationScope _scope;
        private readonly string _partText;
        private readonly FrozenSet<string>? _knownIgnoringCase;

        public ReadContext(OperationScope scope, RelationshipList collection, string partText, RelationshipsReadOptions? options)
        {
            _scope = scope;
            Collection = collection;
            _partText = partText;
            PartExists = options?.PartExists;
            NormalizeStrictTypes = options?.NormalizeStrictTypes ?? false;
            Repair = options?.Repair ?? false;
            if (options is { Lenient: true })
            {
                _knownIgnoringCase = options.KnownTypesIgnoringCase ?? (options.KnownTypes is { } types ? RelationshipsReadOptions.IndexTypes(types) : null);
            }
        }

        public RelationshipList Collection { get; }

        public Func<PartName, bool>? PartExists { get; }

        public bool NormalizeStrictTypes { get; }

        public bool Repair { get; }

        public void Report(DiagnosticDescriptor descriptor, XmlReader reader, string? key)
        {
            DiagnosticLocation location = LocationOf(reader, _partText);

            // An element without a usable identifier is told apart by its position.
            key ??= string.Create(CultureInfo.InvariantCulture, $"{location.Line}:{location.Column}");
            _scope.Diagnostics.Report(descriptor, location, deduplicationKey: key);
        }

        public void ReportRepair(XmlReader reader, string id, string problem)
        {
            Collection.WasRepaired = true;
            _scope.Diagnostics.Report(
                DiagnosticDescriptors.RelationshipRepaired,
                LocationOf(reader, _partText),
                [new KeyValuePair<string, string>("id", MessageText.Sanitize(id)), new KeyValuePair<string, string>("problem", problem)],
                deduplicationKey: id + "\n" + problem);
        }

        // FR-PKG-156: types are compared case-sensitively; a known type that differs only in case is accepted in lenient mode.
        public string AcceptType(string type, XmlReader reader, string id)
        {
            if (_knownIgnoringCase is null || !_knownIgnoringCase.TryGetValue(type, out string? known) || string.Equals(known, type, StringComparison.Ordinal))
            {
                return type;
            }

            Report(DiagnosticDescriptors.RelationshipTypeCaseMismatch, reader, id);
            Collection.WasRepaired |= Repair;
            return known;
        }
    }
}
