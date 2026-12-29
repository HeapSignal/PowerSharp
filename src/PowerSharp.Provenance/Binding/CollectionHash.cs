// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Manifest;

namespace PowerSharp.Provenance.Binding;

/// <summary>
/// The binding of a manifest to a ZIP archive (C2PA 2.4, section 18.8 and appendix A.6.2): the assertion <c>c2pa.hash.collection.data</c> has a hash for each entry, and one for the central directory,
/// so that no entry can be changed, removed or added.
/// </summary>
internal static class CollectionHash
{
    /// <summary>The label of the assertion.</summary>
    public const string AssertionLabel = "c2pa.hash.collection.data";

    private const string AlgorithmIdentifier = "sha256";
    private const string DirectoryHash = "zip_central_directory_hash";

    /// <summary>Adds the assertion to a manifest, as its last one.</summary>
    /// <param name="manifest">The manifest, which must not have a binding.</param>
    /// <param name="entries">The entries of the archive.</param>
    /// <param name="hashes">The SHA-256 of each entry.</param>
    /// <param name="directoryHash">The SHA-256 of the directory.</param>
    /// <param name="pad">The number of the first entries that have their size, too. The assertion has no field for a padding, and the size is one that may be missing.</param>
    /// <returns>The manifest with the assertion.</returns>
    /// <exception cref="ArgumentException">The manifest already has a binding.</exception>
    public static ProvenanceManifest Bind(ProvenanceManifest manifest, IReadOnlyList<ZipCollectionEntry> entries, IReadOnlyList<byte[]> hashes, byte[] directoryHash, int pad)
    {
        DataHashBinding.ThrowIfBound(manifest);
        CborValue[] files = [.. entries.Select((entry, index) =>
        {
            List<KeyValuePair<string, CborValue>> fields = [new("uri", CborValue.FromText(ToUri(entry.Name))), new("hash", CborValue.FromByteString(hashes[index]))];
            if (index < pad)
            {
                fields.Add(new("size", CborValue.FromInteger(entry.Size)));
            }

            return CborValue.CreateTextMap(fields);
        })];
        var content = CborValue.CreateTextMap(
        [
            new("uris", CborValue.CreateArray(files)),
            new("alg", CborValue.FromText(AlgorithmIdentifier)),
            new(DirectoryHash, CborValue.FromByteString(directoryHash)),
        ]);
        return new ProvenanceManifest(manifest.ContentHash.Span, [.. manifest.Assertions, new CborAssertion(AssertionLabel, content)], manifest.Title, manifest.ClaimGenerator);
    }

    /// <summary>Compares an archive with the content of the assertion.</summary>
    /// <param name="content">The content.</param>
    /// <param name="claimAlgorithm">The algorithm of the claim, for an assertion without one.</param>
    /// <param name="file">The archive: readable and seekable.</param>
    /// <param name="isComplete">Whether every byte of the archive but the manifest is covered, when the method returns <see langword="true"/>.</param>
    /// <param name="error">What is wrong when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when all that the assertion names is as it was.</returns>
    public static bool TryVerify(CborValue content, string? claimAlgorithm, Stream file, out bool isComplete, [NotNullWhen(false)] out string? error)
    {
        isComplete = false;
        if (!TryRead(content, out Dictionary<string, ReadOnlyMemory<byte>>? files, out ReadOnlyMemory<byte>? directoryHash, out error))
        {
            return false;
        }

        if (!DataHashing.TryGetAlgorithm(content.TryGetValue("alg", out CborValue? alg) && alg.Kind == CborKind.TextString ? alg.TextValue : claimAlgorithm, out HashAlgorithmName algorithm))
        {
            error = "The algorithm of the hash of the collection is not supported.";
            return false;
        }

        if (ZipCollection.Read(file) is not { } archive)
        {
            error = "The archive is damaged.";
            return false;
        }

        // The directory first: when it is as it was, the archive has the entries that it had.
        if (directoryHash is { } expected && !CryptographicOperations.FixedTimeEquals(archive.HashDirectory(file, algorithm), expected.Span))
        {
            error = "The file was changed after it was signed.";
            return false;
        }

        bool isListed = true;
        foreach (ZipCollectionEntry entry in archive.Entries)
        {
            if (!files.Remove(entry.Name, out ReadOnlyMemory<byte> hash))
            {
                isListed = false;
            }
            else if (!CryptographicOperations.FixedTimeEquals(ZipCollection.Hash(file, algorithm, entry), hash.Span))
            {
                error = "The file was changed after it was signed.";
                return false;
            }
        }

        if (files.Count > 0)
        {
            error = "The hash of the collection names a file that the package does not have.";
            return false;
        }

        isComplete = isListed && directoryHash is not null && archive.IsComplete;
        return true;
    }

    /// <summary>Gets the relative URI of an entry. The entry <c>[Content_Types].xml</c> has characters that a URI cannot have.</summary>
    internal static string ToUri(string name)
    {
        return string.Join('/', name.Split('/').Select(Uri.EscapeDataString));
    }

    private static bool TryRead(CborValue content, [NotNullWhen(true)] out Dictionary<string, ReadOnlyMemory<byte>>? files, out ReadOnlyMemory<byte>? directoryHash, [NotNullWhen(false)] out string? error)
    {
        files = null;
        directoryHash = null;
        error = "The hash of the collection cannot be read.";
        if (content.Kind != CborKind.Map || !content.TryGetValue("uris", out CborValue? uris) || uris.Kind != CborKind.Array || uris.Items.Count == 0)
        {
            return false;
        }

        if (content.TryGetValue(DirectoryHash, out CborValue? directory))
        {
            if (directory.Kind != CborKind.ByteString)
            {
                return false;
            }

            directoryHash = directory.ByteStringValue;
        }

        var result = new Dictionary<string, ReadOnlyMemory<byte>>(uris.Items.Count, StringComparer.Ordinal);
        foreach (CborValue item in uris.Items)
        {
            if (item.Kind != CborKind.Map || !item.TryGetValue("uri", out CborValue? uri) || uri.Kind != CborKind.TextString || !item.TryGetValue("hash", out CborValue? hash) || hash.Kind != CborKind.ByteString)
            {
                return false;
            }

            string name = Uri.UnescapeDataString(uri.TextValue);
            if (name.Split('/').Any(static segment => segment is "." or "..") || !result.TryAdd(name, hash.ByteStringValue))
            {
                error = "The hash of the collection names a file in a way that is not allowed, or twice.";
                return false;
            }
        }

        (files, error) = (result, null);
        return true;
    }
}
