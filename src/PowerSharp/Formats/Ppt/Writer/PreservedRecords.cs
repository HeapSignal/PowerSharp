// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Finds and writes the records that a read kept because the model has no place for them (FR-PPT-315).</summary>
internal static class PreservedRecords
{
    /// <summary>Finds what was kept under a name.</summary>
    /// <param name="node">The node that has it.</param>
    /// <param name="name">The name that the reader gave it.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    internal static ReadOnlyMemory<byte>? Find(ModelNode node, string name)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.PreservedOrNull is { } preserved)
        {
            foreach (PreservedPayload payload in preserved)
            {
                if (payload.Format == PreservedFormat.Ppt && payload.LocalName == name)
                {
                    return payload.Data;
                }
            }
        }

        return null;
    }

    /// <summary>Gets whether bytes are one record with its header. The reader also keeps parts of records, which have none.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns><see langword="true"/> when the length in the header is that of the rest.</returns>
    internal static bool IsWholeRecord(ReadOnlySpan<byte> data)
    {
        return data.Length >= RecordHeader.Size && BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) == (uint)(data.Length - RecordHeader.Size);
    }

    /// <summary>Gives the type of a record.</summary>
    /// <param name="data">The record with its header.</param>
    /// <returns>The type.</returns>
    internal static RecordType GetType(ReadOnlySpan<byte> data)
    {
        return (RecordType)BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
    }

    /// <summary>Gives the records of a buffer one by one.</summary>
    /// <param name="records">Whole records, one behind the other.</param>
    /// <returns>Each record with its header.</returns>
    internal static IEnumerable<ReadOnlyMemory<byte>> Split(ReadOnlyMemory<byte> records)
    {
        while (records.Length >= RecordHeader.Size)
        {
            int length = Math.Min(records.Length, RecordHeader.Size + BinaryPrimitives.ReadInt32LittleEndian(records.Span[sizeof(uint)..]));
            yield return records[..length];
            records = records[length..];
        }
    }
}
