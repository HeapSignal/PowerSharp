// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Formats.Pptx.CustomParts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Pptx;

/// <summary>
/// Puts a signed manifest into a package of the PPTX family as C2PA defines it for formats that are ZIP archives (C2PA 2.4, appendix A.6; spec 40 FR-ENH-162, SR-ENH-001, T40.23.06): the entry
/// <c>META-INF/content_credential.c2pa</c>, stored as it is.
/// </summary>
/// <remarks>
/// <para>
/// The manifest has a hash for each other entry of the archive and one for the central directory without the CRC-32 of the manifest, so no entry can be changed, removed or added.
/// <see cref="ProvenanceVerifier"/> compares that CRC-32 with the content. All other parts keep their bytes.
/// </para>
/// <para>
/// PowerPoint opens such a file and leaves the entry out when it saves the deck again; the manifest would not fit the new bytes. A manifest in the part <c>/powersharp/provenance/manifest.c2pa</c>, which
/// earlier builds wrote, is still read and becomes an ingredient of the next one.
/// </para>
/// </remarks>
public static class ProvenancePart
{
    /// <summary>The name of the part.</summary>
    public const string Name = "/META-INF/content_credential.c2pa";

    /// <summary>The content type of the part.</summary>
    public const string ContentType = PowerSharpPartTypes.ProvenanceContentType;

    private const string ContentTypesItem = "[Content_Types].xml";
    private const string RelationshipsItem = "_rels/.rels";
    private const string Folder = "META-INF/";

    /// <summary>Signs a manifest for a package and writes the package with it. A manifest that the package already has becomes an ingredient of the new one.</summary>
    /// <param name="asset">The package, such as a PPTX file: readable and seekable. It is read from its start and not closed. An encrypted file is no package; save it with the operation <c>addProvenance</c>.</param>
    /// <param name="output">Receives the package with the manifest. It is not closed.</param>
    /// <param name="manifest">What the manifest says. Its binding to the file is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A stream cannot be used, an option has an invalid value, or the manifest already has a binding.</exception>
    /// <exception cref="FormatException">The data is no package, or it has a manifest that cannot be read and so could not be kept.</exception>
    /// <exception cref="PowerSharpException">The package is damaged or exceeds a limit.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static void Embed(Stream asset, Stream output, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        if (!asset.CanRead || !asset.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(asset));
        }

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream must be writable.", nameof(output));
        }

        options ??= ProvenanceEmbeddingOptions.Default;
        options.Validate();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: options.TimeProvider);
        using var prepared = new MemoryStream();
        Embed(asset, prepared, () => prepared, output, manifest, signer, options, scope);
    }

    /// <summary>The same with a place for the prepared package and the scope of the caller.</summary>
    /// <param name="package">The package.</param>
    /// <param name="prepared">Receives the package with the space for the manifest.</param>
    /// <param name="openPrepared">Gives what was written there, readable and seekable. The caller owns it.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="manifest">What the manifest says.</param>
    /// <param name="signer">Signs the claim.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    internal static void Embed(
        Stream package, Stream prepared, Func<Stream> openPrepared, Stream output, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions options, OperationScope scope)
    {
        if (!ZipManifest.IsZip(package))
        {
            throw new FormatException("The data is not a package of the PPTX family.");
        }

        ManifestReader.Extraction existing = ZipManifest.Find(package, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize).OrThrow();
        manifest = ManifestPreparation.AddExisting(manifest, existing.Store, "application/vnd.openxmlformats-officedocument.presentationml.presentation", options, existing.Store is null ? null : ProvenanceVerifier.DescribePackage(existing, package, options.Limits));

        // No entry gets another name, so the space is enough for the final hashes.
        ZipHeaders headers = ZipManifest.ReadHeaders(package) ?? throw new FormatException("The data is not a package of the PPTX family.");
        ZipCollectionEntry[] planned = [.. headers.Headers.Where(static header => !ZipManifest.IsManifest(header.Name)).Select(static header => new ZipCollectionEntry(header.Name, header.Range, header.Size))];
        byte[][] none = [.. planned.Select(static entry => new byte[SHA256.HashSizeInBytes])];
        int reserved = ManifestPreparation.Reserve(manifest, signer, unbound => CollectionHash.Bind(unbound, planned, none, new byte[SHA256.HashSizeInBytes], 0), options);

        string item = PowerSharpPartTypes.ProvenancePart.ToZipItemName();
        ReadOnlyMemory<byte> space = new byte[reserved];
        Dictionary<string, ReadOnlyMemory<byte>> replaced = PlanPackage(package, existing.Store is not null, scope);
        replaced[item] = space;

        // Nothing here is compressed, so that the store lies in the file as it is. A save already reported its writing phase; the copy has a silent one.
        using (ProgressScope silent = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes))
        {
            ZipPatcher.Rewrite(
                package,
                prepared,
                replaced,
                [new(item, space)],
                Folder,
                [PowerSharpPartTypes.EarlierProvenancePart.ToZipItemName()],
                new ZipWriteOptions { CompressionLevel = 0 },
                silent,
                scope);
        }

        Stream ready = openPrepared();
        ManifestReader.Extraction place = ZipManifest.Find(ready, reserved).OrThrow();
        if (place.Location != ManifestLocation.Pptx || place.Length != reserved || ZipCollection.Read(ready) is not { } archive)
        {
            throw new InvalidOperationException("The place of the manifest in the package was not found.");
        }

        byte[] directoryHash = archive.HashDirectory(ready, HashAlgorithmName.SHA256);
        byte[][] hashes = new byte[archive.Entries.Count][];
        for (int i = 0; i < hashes.Length; i++)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            hashes[i] = ZipCollection.Hash(ready, HashAlgorithmName.SHA256, archive.Entries[i]);
        }

        byte[] store = ManifestStoreFitter.Build(
            reserved,
            options.TimeProvider ?? TimeProvider.System,
            pad => CollectionHash.Bind(manifest, archive.Entries, hashes, directoryHash, pad),
            claim => CoseSign1.SignParts(signer, claim, options.TimestampClient));
        byte[] crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc32.Compute(store));
        Write(ready, output, [new(place.Start, store), .. place.Checksums.Select(range => KeyValuePair.Create(range.Start, crc))], scope);
    }

    /// <summary>Takes the manifest store out of a package.</summary>
    /// <param name="asset">The package: readable and seekable. It is not closed.</param>
    /// <param name="options">The limits, or <see langword="null"/> for the default ones.</param>
    /// <param name="manifestStore">The JUMBF bytes when the method returns <see langword="true"/>.</param>
    /// <param name="error">What is wrong when there is a store that cannot be read, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when a store was taken out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="asset"/> is <see langword="null"/>.</exception>
    public static bool TryRead(Stream asset, JumbfReaderOptions? options, [NotNullWhen(true)] out byte[]? manifestStore, out string? error)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ManifestReader.Extraction found = ZipManifest.IsZip(asset) ? ZipManifest.Find(asset, (options ?? JumbfReaderOptions.Default).MaxSize) : default;
        (manifestStore, error) = (found.Store, found.Error);
        return manifestStore is not null;
    }

    // The entry needs its content type and no relationship. The part of earlier builds goes, with both.
    private static Dictionary<string, ReadOnlyMemory<byte>> PlanPackage(Stream package, bool hasManifest, OperationScope scope)
    {
        var replaced = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase);
        package.Position = 0;
        using var opened = OpcPackage.Open(package, PackageReadOptions.Default, scope);
        PartName name = PowerSharpPartTypes.ProvenancePart;
        PartName earlier = PowerSharpPartTypes.EarlierProvenancePart;
        if (!hasManifest && (opened.GetPart(name) ?? opened.GetPart(earlier)) is not null)
        {
            // The reader of packages repairs archives in which the headers do not lead to the entry.
            throw new FormatException("The file already has a manifest in a damaged archive, so it cannot be kept as an ingredient.");
        }

        var defaults = new Dictionary<string, string>(opened.ContentTypes.Defaults);
        var overrides = new Dictionary<PartName, string>(opened.ContentTypes.Overrides);
        bool isTyped = string.Equals(overrides.GetValueOrDefault(name) ?? defaults.GetValueOrDefault(PowerSharpPartTypes.ProvenanceExtension), ContentType, StringComparison.OrdinalIgnoreCase);
        if (overrides.Remove(earlier) | !isTyped)
        {
            if (!isTyped && (overrides.ContainsKey(name) || !defaults.TryAdd(PowerSharpPartTypes.ProvenanceExtension, ContentType)))
            {
                overrides[name] = ContentType;
            }

            using var types = new MemoryStream();
            ContentTypesWriter.Write(defaults, overrides, types);
            replaced[ContentTypesItem] = types.ToArray();
        }

        string[] stale = [.. opened.Relationships.Where(relationship => relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget == earlier).Select(static relationship => relationship.Id)];
        if (stale.Length > 0)
        {
            foreach (string id in stale)
            {
                _ = opened.Relationships.Remove(id);
            }

            using var relationships = new MemoryStream();
            bool isStrict = opened.Relationships.Any(static relationship => (relationship.OriginalType ?? relationship.Type).StartsWith("http://purl.oclc.org/ooxml/", StringComparison.Ordinal));
            _ = RelationshipsWriter.Write(opened.Relationships, relationships, isStrict ? ConformanceClass.Strict : ConformanceClass.Transitional);
            replaced[RelationshipsItem] = relationships.ToArray();
        }

        return replaced;
    }

    // Copies the package with new bytes in some places.
    private static void Write(Stream source, Stream output, IEnumerable<KeyValuePair<long, byte[]>> patches, OperationScope scope)
    {
        source.Position = 0;
        byte[] buffer = new byte[81_920];
        foreach ((long start, byte[] content) in patches.OrderBy(static patch => patch.Key))
        {
            Copy(start - source.Position);
            output.Write(content);
            source.Position += content.Length;
        }

        Copy(source.Length - source.Position);

        void Copy(long count)
        {
            while (count > 0)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                int part = (int)Math.Min(count, buffer.Length);
                source.ReadExactly(buffer, 0, part);
                output.Write(buffer, 0, part);
                count -= part;
            }
        }
    }
}
