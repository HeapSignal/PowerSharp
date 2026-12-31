// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Signs a finished binary file (T32.17.02, FR-SEC-173): adds one XML signature for each request to the <c>_xmlsignatures</c> storage ([MS-OFFCRYPTO] 2.5.3), whose manifest has the
/// digest of every stream that a signature of a binary document covers (2.5.2.4). Everything is signed before the first byte of the output is written.
/// </summary>
/// <remarks>
/// <para>
/// The signature is the one of a package except for its manifest: the same objects, algorithms, XAdES properties and time-stamps (<see cref="PackageSigner"/>). The streams are signed as they
/// are in the file, so those of an encrypted file are signed encrypted.
/// </para>
/// <para>
/// XML signatures that the file has already stay valid, because no signature covers their storage. A signature of the CryptoAPI (<c>_signatures</c>) covers it, so it cannot stay beside a new
/// one: it is left out and PS3203 is reported.
/// </para>
/// <para>
/// [MS-OFFCRYPTO] does not say what the <c>URI</c> of a reference to a stream looks like. It is written as PowerPoint 16.0 build 20729 writes it: a slash, the names with their spaces, and
/// <c>?ContentType=application/octet-stream</c>. PowerPoint calls the content changed when a space is percent-encoded.
/// </para>
/// </remarks>
internal static class BinaryXmlSigner
{
    /// <summary>Writes the file and signs it.</summary>
    /// <param name="writeFile">Writes the complete unsigned file.</param>
    /// <param name="requests">The signatures to add, in order.</param>
    /// <param name="policy">What the caller wants for a signature of the file that cannot stay.</param>
    /// <param name="blobs">The store whose policy says where the unsigned file may wait.</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <exception cref="InvalidOperationException">The policy is <see cref="SignatureSavePolicy.Fail"/> and a signature of the file cannot stay.</exception>
    internal static void Run(Action<Stream> writeFile, IReadOnlyList<SignatureRequest> requests, SignatureSavePolicy policy, BlobStore blobs, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writeFile);
        using var spool = new PackageSpool(blobs);
        writeFile(spool);
        using Stream complete = spool.OpenRead();
        Sign(complete, requests, policy, output, scope);
    }

    /// <summary>Signs a file.</summary>
    /// <param name="file">The finished file, readable and seekable.</param>
    /// <param name="requests">The signatures to add, in order.</param>
    /// <param name="policy">What the caller wants for a signature of the file that cannot stay.</param>
    /// <param name="output">Receives the signed file.</param>
    /// <param name="scope">The operation.</param>
    /// <exception cref="InvalidOperationException">The policy is <see cref="SignatureSavePolicy.Fail"/> and a signature of the file cannot stay.</exception>
    /// <exception cref="ResourceLimitExceededException">The file would have more signatures, or a signature more references, than the security limits allow.</exception>
    internal static void Sign(Stream file, IReadOnlyList<SignatureRequest> requests, SignatureSavePolicy policy, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        using var compound = CompoundFile.Open(file, scope);
        CfbStorage root = compound.Root;
        DropCryptoApiSignature(root, policy, scope);
        Dictionary<string, CfbStreamEntry> streams = BinaryXmlSignatureReader.CollectStreams(root);
        if (streams.Count > SecurityLimits.MaxReferencesPerSignature)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxReferencesName, SecurityLimits.MaxReferencesPerSignature, streams.Count);
        }

        CfbStorage storage = root.GetStorage(BinaryXmlSignatureReader.StorageName) ?? root.AddStorage(BinaryXmlSignatureReader.StorageName);
        if (storage.Entries.Count + requests.Count > SecurityLimits.MaxSignaturesPerPackage)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxSignaturesName, SecurityLimits.MaxSignaturesPerPackage, storage.Entries.Count + requests.Count);
        }

        DateTimeOffset time = scope.TimeProvider.GetUtcNow();
        foreach (SignatureRequest request in requests)
        {
            byte[] signature = PackageSigner.Build((parent, digest) => AppendPackageObject(parent, streams, digest, time, scope), request, time, scope);
            storage.AddStream(ChooseName(storage, signature)).SetContent(signature);
        }

        compound.Save(output, new CfbWriteOptions(), scope);
    }

    /// <summary>Writes a file again without some of its signatures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="places">The places of the signatures in the list of <see cref="BinarySignatures"/>: first the XML signatures by the names of their streams, then the CryptoAPI signatures.</param>
    /// <param name="policy">What happens to the CryptoAPI signatures, which cover the storage of the XML signatures.</param>
    /// <param name="output">Receives the file.</param>
    /// <param name="scope">The operation.</param>
    internal static void CopyWithout(Stream file, IReadOnlySet<int> places, SignatureSavePolicy policy, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(places);
        using var compound = CompoundFile.Open(file, scope);
        CfbStorage root = compound.Root;
        int place = 0;
        bool removesXml = false;
        if (root.GetStorage(BinaryXmlSignatureReader.StorageName) is { } storage)
        {
            foreach (CfbStreamEntry stream in BinaryXmlSignatureReader.SignaturesOf(root))
            {
                if (places.Contains(place++))
                {
                    removesXml |= storage.Remove(stream.Name);
                }
            }

            if (removesXml && storage.Entries.Count == 0)
            {
                _ = root.Remove(storage.Name);
            }
        }

        if (root.GetStream(CryptoApiSignatureReader.StreamName) is { } older)
        {
            using var bytes = new MemoryStream();
            using (Stream content = older.OpenRead())
            {
                content.CopyTo(bytes);
            }

            if (CryptoApiSignatureReader.Without(bytes.ToArray(), places, place) is not { } rest)
            {
                _ = root.Remove(older.Name);
            }
            else if (removesXml)
            {
                DropCryptoApiSignature(root, policy, scope);
            }
            else
            {
                older.SetContent(rest);
            }
        }

        compound.Save(output, new CfbWriteOptions(), scope);
    }

    private static XmlElement AppendPackageObject(XmlElement signature, Dictionary<string, CfbStreamEntry> streams, DigestAlgorithm digest, DateTimeOffset time, OperationScope scope)
    {
        XmlElement packageObject = SignatureXml.Dsig(signature, "Object");
        packageObject.SetAttribute("Id", ManifestReferenceVerifier.PackageObjectId);
        XmlElement manifest = SignatureXml.Dsig(packageObject, "Manifest");
        var paths = new List<string>(streams.Keys);
        paths.Sort(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            XmlElement reference = SignatureXml.Dsig(manifest, "Reference");
            reference.SetAttribute("URI", ToUri(path));
            SignatureXml.Digest(reference, digest, BinaryXmlSignatureReader.ComputeDigest(path, streams[path], streams, digest));
        }

        PackageObjectBuilder.AppendTime(packageObject, time);
        return packageObject;
    }

    // A name of a compound file has no slash, so those of the path only separate the names.
    private static string ToUri(string path)
    {
        string[] segments = path.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            string escaped = Escape(segments[i]);
            if (!string.Equals(Uri.UnescapeDataString(escaped), segments[i], StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The file has a stream or storage whose name is not valid Unicode text, so it cannot be signed. Nothing was written.");
            }

            segments[i] = escaped;
        }

        return "/" + string.Join('/', segments) + BinaryXmlSignatureReader.ContentTypeQuery + "application/octet-stream";
    }

    // The names of PowerPoint need no escape. A character that would end the name, that XML cannot hold or that a reader could take for an escape gets one.
    private static string Escape(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (Rune rune in name.EnumerateRunes())
        {
            string character = rune.ToString();
            _ = text.Append(rune.Value is < ' ' or '%' or '?' or '#' or 0xFFFE or 0xFFFF ? Uri.EscapeDataString(character) : character);
        }

        return text.ToString();
    }

    // [MS-OFFCRYPTO] 2.5.3 asks for a random number that no other stream has. This one comes from the signature, so that the same save gives the same file.
    private static string ChooseName(CfbStorage storage, byte[] signature)
    {
        uint number = BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(signature)) & int.MaxValue;
        while (true)
        {
            string name = number.ToString(CultureInfo.InvariantCulture);
            if (storage.GetStream(name) is null && storage.GetStorage(name) is null)
            {
                return name;
            }

            number = (number + 1) & int.MaxValue;
        }
    }

    // [MS-OFFCRYPTO] 2.5.1.5: the older signature covers every storage, also the one with the XML signatures.
    private static void DropCryptoApiSignature(CfbStorage root, SignatureSavePolicy policy, OperationScope scope)
    {
        if (root.GetStream(CryptoApiSignatureReader.StreamName) is null)
        {
            return;
        }

        if (policy == SignatureSavePolicy.Fail)
        {
            throw new InvalidOperationException(
                "Adding or removing an XML signature would invalidate the CryptoAPI signature of the binary file, and SaveOptions.Security.Signatures is Fail. Nothing was written.");
        }

        _ = root.Remove(CryptoApiSignatureReader.StreamName);
        scope.Diagnostics.Report(DiagnosticDescriptors.SignaturesRemovedOrKeptInvalidBecause, new DiagnosticLocation(PartName: CryptoApiSignatureReader.StreamName));
    }

    private static void ThrowLimit(OperationScope scope, string limitName, long configured, long observed)
    {
        scope.Diagnostics.ThrowLimitExceeded(new LimitId(limitName), configured, observed, new DiagnosticLocation(PartName: BinaryXmlSignatureReader.StorageName));
    }
}
