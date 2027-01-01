// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The limits that the compressed SVG documents (SVGZ) of one export share (FR-IMG-500). Each of them is an archive inside the archive, so what they unpack counts together
/// against <see cref="ResourceLimits.MaxTotalUncompressedBytes"/>; many small documents that each stay below the limits for one cannot unpack more than that.
/// </summary>
/// <param name="limits">The limits of the presentation.</param>
/// <remarks>The members can be used from several threads. Documents that are unpacked at the same moment each may use what was left when they began.</remarks>
internal sealed class SvgInflation(ResourceLimits limits)
{
    private long _bytes;

    /// <summary>Gets the limits for the next document: those of the presentation, with what the documents before have left for all of them.</summary>
    internal ResourceLimits Next
    {
        get
        {
            long left = Math.Max(limits.MaxTotalUncompressedBytes - Interlocked.Read(ref _bytes), 1);
            long entry = Math.Min(limits.MaxEntryUncompressedBytes, left);
            return limits with
            {
                MaxDuration = null,
                MaxTotalUncompressedBytes = left,
                MaxEntryUncompressedBytes = entry,
                MaxXmlPartBytes = Math.Min(limits.MaxXmlPartBytes, entry),
            };
        }
    }

    /// <summary>Counts what a document unpacked, also when it was refused.</summary>
    /// <param name="bytes">The number of bytes.</param>
    internal void Add(long bytes)
    {
        _ = Interlocked.Add(ref _bytes, bytes);
    }
}
