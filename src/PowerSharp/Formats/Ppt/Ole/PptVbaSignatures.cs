// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Vba;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>
/// The signatures of the VBA project of a binary presentation (T33.07.01, FR-VBA-120). PowerPoint 16.0 keeps them out of the project, in three properties of the document summary
/// information: each a <c>VT_BLOB</c> with a <c>DigSigBlob</c> (measured).
/// </summary>
internal static class PptVbaSignatures
{
    private const ushort BlobType = 0x0041;
    private const int ValueOffset = 2 * sizeof(uint);

    private static readonly (VbaSignatureScheme Scheme, uint PropertyId)[] s_schemes =
    [
        (VbaSignatureScheme.Legacy, 0x18),
        (VbaSignatureScheme.Agile, 0x19),
        (VbaSignatureScheme.V3, 0x1E),
    ];

    /// <summary>Gets the identifier of the property of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>The identifier.</returns>
    internal static uint PropertyIdOf(VbaSignatureScheme scheme)
    {
        return Array.Find(s_schemes, known => known.Scheme == scheme).PropertyId;
    }

    /// <summary>Takes the signatures out of the properties that the model does not know. They belong to the project, which decides at a save whether they are still its own.</summary>
    /// <param name="properties">The properties that were read from the file.</param>
    /// <returns>The signatures, in the order legacy, agile, V3.</returns>
    internal static IReadOnlyList<VbaProjectSignature> Take(PresentationMetadata properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var found = new List<VbaProjectSignature>();
        if (properties.PreservedOrNull is not { } preserved)
        {
            return found;
        }

        foreach (PreservedPayload payload in preserved.ToArray())
        {
            if (payload.LocalName != PropertySetMapper.PreservedRecordName
                || !PropertySetMapper.TryDecodePreserved(payload.Data.Span, out PreservedPropertyEntry entry)
                || entry.FormatId != PropertySetMapper.DocumentSummaryInformationFormatId
                || Array.FindIndex(s_schemes, known => known.PropertyId == entry.PropertyId) is not (>= 0 and var index)
                || ReadBlob(entry.Raw) is not { } data)
            {
                continue;
            }

            _ = preserved.Remove(payload);
            found.Add(new VbaProjectSignature(s_schemes[index].Scheme, PptStreamSet.DocumentSummaryInformationName, isPart: false, () => data));
        }

        found.Sort(static (left, right) => left.Scheme.CompareTo(right.Scheme));
        return found;
    }

    // The type, two bytes of padding, the size and the bytes.
    private static byte[]? ReadBlob(ReadOnlySpan<byte> raw)
    {
        return raw.Length >= ValueOffset && BinaryPrimitives.ReadUInt16LittleEndian(raw) == BlobType
            && BinaryPrimitives.ReadUInt32LittleEndian(raw[sizeof(uint)..]) is var size && size <= (uint)(raw.Length - ValueOffset)
            ? raw.Slice(ValueOffset, (int)size).ToArray()
            : null;
    }
}
