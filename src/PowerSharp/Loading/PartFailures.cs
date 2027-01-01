// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Ppt;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Loading;

/// <summary>Tells which failures to read a picture, font, medium or object of a file leave the rest of the file usable (spec 06 section 8, FR-PKG-522).</summary>
/// <remarks>Each of these failures has been reported by the package layer when it happened: PS0610 for damage, PS0511 for a limit.</remarks>
internal static class PartFailures
{
    /// <summary>
    /// Tells whether a failure concerns one part: it is damaged, or over a limit that is for one part (<c>MaxEntryUncompressedBytes</c>, <c>MaxCompressionRatio</c>, and those of the binary format for one picture). Over the limit
    /// for all parts together the package is at fault, and a load ends.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when the load goes on without the part.</returns>
    internal static bool IsOfOnePart(Exception exception)
    {
        return exception is CorruptDocumentException
            || (exception is ResourceLimitExceededException { LimitId: var limit }
                && (limit == LimitIds.MaxCompressionRatio || limit == LimitIds.MaxEntryUncompressedBytes
                    || limit == PptLimits.ZlibExpansionRatioId || limit == PptLimits.DecompressedBlobBytesId));
    }

    /// <summary>
    /// Tells whether an export of a loaded presentation leaves the part out and goes on: for every failure of <see cref="IsOfOnePart"/>, and when the part does not fit what the
    /// limit for all parts or for memory has left. Nothing above a limit is unpacked either way.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when the export goes on without the part.</returns>
    internal static bool IsLeftOut(Exception exception)
    {
        return exception is CorruptDocumentException || (exception is ResourceLimitExceededException limit && limit.LimitId != LimitIds.MaxDuration);
    }

    /// <summary>
    /// Makes the identity of content that a save writes, when the content can be read. A save in another format leaves out what cannot be and reports the loss; a presentation that
    /// was loaded with <see cref="RepairPolicy.Strict"/> refuses damage, so its save fails (FR-DOM-304).
    /// </summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="read">Reads the content and gives its identity.</param>
    /// <param name="id">The identity, or <see langword="default"/>.</param>
    /// <returns><see langword="false"/> when the content is damaged or over a limit, which the package layer has reported (PS0610, PS0511), or has no bytes.</returns>
    /// <exception cref="CorruptDocumentException">The content is damaged, and the presentation refuses damage.</exception>
    internal static bool TryReadForSave(Presentation presentation, Func<BlobId> read, out BlobId id)
    {
        try
        {
            id = read();

            // Damaged data is read up to the damage, so a part that is damaged from its start has no bytes.
            return id.IsDefault || presentation.Blobs.Get(id).Length > 0;
        }
        catch (Exception exception) when (IsLeftOut(exception) && !(exception is CorruptDocumentException && presentation.SourcePackage is { RefusesDamage: true }))
        {
            id = default;
            return false;
        }
    }

    /// <inheritdoc cref="TryReadForSave(Presentation, Func{BlobId}, out BlobId)"/>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="id">The identity, or <see langword="default"/>.</param>
    internal static bool TryReadForSave(Presentation presentation, ImageReference picture, out BlobId id)
    {
        return TryReadForSave(presentation, () => picture.Id, out id);
    }

    /// <summary>Opens the files of an embedded font once, to tell whether a save can write them.</summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="font">The font.</param>
    /// <returns><see langword="false"/> when there is none, or one of them is damaged, over a limit or empty.</returns>
    /// <exception cref="CorruptDocumentException">A file is damaged, and the presentation refuses damage.</exception>
    internal static bool IsReadableForSave(Presentation presentation, EmbeddedFont font)
    {
        bool hasFiles = false;
        return TryReadForSave(
            presentation,
            () =>
            {
                IBlobSource[] files = [.. new[] { font.Regular, font.Bold, font.Italic, font.BoldItalic }.OfType<IBlobSource>()];
                hasFiles = files.Length > 0 && Array.TrueForAll(files, static file =>
                {
                    using Stream content = file.OpenRead();
                    return content.ReadByte() >= 0;
                });
                return default;
            },
            out _) && hasFiles;
    }
}
