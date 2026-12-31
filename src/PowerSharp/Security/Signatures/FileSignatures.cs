// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>A loaded ODF or binary file that has signatures, kept as it was loaded because they cover its bytes.</summary>
/// <param name="isOdf">Whether it is an ODF package; else it is a binary file.</param>
/// <param name="blobs">The store of the presentation.</param>
/// <param name="file">The file.</param>
/// <param name="load">The options of the load, for the limits and the clock.</param>
internal sealed class SignedFile(bool isOdf, BlobStore blobs, BlobId file, LoadOptions load)
{
    public bool IsOdf { get; } = isOdf;

    public BlobStore Blobs { get; } = blobs;

    public BlobId File { get; } = file;

    public LoadOptions Load { get; } = load;
}

/// <summary>
/// Verifies and makes the signatures of ODF and binary files. The loaders and the savers know only this type; the presentation connects <see cref="FileSignatures"/> when a caller reads its
/// security settings, so that a program that loads and saves alone carries neither the XML signatures nor the certificate chains (T35.08.05).
/// </summary>
internal interface IFileSignatures
{
    /// <summary>Verifies the signatures of a kept file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The signatures in the order of the file.</returns>
    IReadOnlyList<DocumentSignature> Verify(SignedFile file, VerificationOptions? options);

    /// <summary>Refuses, before anything is written, requests for an ODF package that cannot be carried out.</summary>
    /// <param name="requests">The requests.</param>
    /// <param name="format">The format of the save.</param>
    /// <param name="isEncrypted">Whether the presentation has a password.</param>
    /// <param name="reporter">Receives the refusal.</param>
    void RequireSignableOdf(IReadOnlyList<SignatureRequest> requests, DocumentFormat format, bool isEncrypted, DiagnosticsReporter reporter);

    /// <summary>Writes an ODF package and signs it.</summary>
    /// <param name="writePackage">Writes the complete unsigned package.</param>
    /// <param name="requests">The requests.</param>
    /// <param name="blobs">The store whose policy says where the unsigned package may wait.</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation.</param>
    void SignOdf(Action<Stream> writePackage, IReadOnlyList<SignatureRequest> requests, BlobStore blobs, Stream output, OperationScope scope);

    /// <summary>Refuses, before anything is written, requests for a binary file that cannot be carried out.</summary>
    /// <param name="requests">The requests.</param>
    void RequireSignableBinary(IReadOnlyList<SignatureRequest> requests);

    /// <summary>Writes a signed file again without some of its signatures; everything that the others cover stays as it is.</summary>
    /// <param name="file">The file.</param>
    /// <param name="places">The places of the signatures to leave out in the list of <see cref="Verify"/>.</param>
    /// <param name="policy">What happens to a signature that the removal of another one invalidates.</param>
    /// <param name="output">Receives the file.</param>
    /// <param name="scope">The operation.</param>
    void CopyWithout(SignedFile file, IReadOnlySet<int> places, SignatureSavePolicy policy, Stream output, OperationScope scope);

    /// <summary>Writes a binary file and signs it.</summary>
    /// <param name="writeFile">Writes the complete unsigned file.</param>
    /// <param name="requests">The requests.</param>
    /// <param name="policy">What the caller wants for a signature of the file that cannot stay.</param>
    /// <param name="blobs">The store whose policy says where the unsigned file may wait.</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation.</param>
    void SignBinary(Action<Stream> writeFile, IReadOnlyList<SignatureRequest> requests, SignatureSavePolicy policy, BlobStore blobs, Stream output, OperationScope scope);
}

/// <summary>The signatures of the formats that a program has: one whose switch is off is left out here too.</summary>
internal sealed class FileSignatures : IFileSignatures
{
    private FileSignatures()
    {
    }

    /// <summary>Gets the only instance, which has no state.</summary>
    internal static FileSignatures Instance { get; } = new();

    /// <inheritdoc/>
    public IReadOnlyList<DocumentSignature> Verify(SignedFile file, VerificationOptions? options)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.IsOdf)
        {
            return FormatFeatures.IsOdfSupported ? OdfSignatureReader.CreateVerifier(file.Blobs, file.File, file.Load)(options) : [];
        }

        return FormatFeatures.IsPptSupported ? BinarySignatures.CreateVerifier(file.Blobs, file.File, file.Load)(options) : [];
    }

    /// <inheritdoc/>
    public void RequireSignableOdf(IReadOnlyList<SignatureRequest> requests, DocumentFormat format, bool isEncrypted, DiagnosticsReporter reporter)
    {
        OdfSigner.RequireSignable(requests, format, isEncrypted, reporter);
    }

    /// <inheritdoc/>
    public void SignOdf(Action<Stream> writePackage, IReadOnlyList<SignatureRequest> requests, BlobStore blobs, Stream output, OperationScope scope)
    {
        OdfSigner.Run(writePackage, requests, blobs, output, scope);
    }

    /// <inheritdoc/>
    public void RequireSignableBinary(IReadOnlyList<SignatureRequest> requests)
    {
        SignatureStage.RequireSignable(requests);
    }

    /// <inheritdoc/>
    public void SignBinary(Action<Stream> writeFile, IReadOnlyList<SignatureRequest> requests, SignatureSavePolicy policy, BlobStore blobs, Stream output, OperationScope scope)
    {
        BinaryXmlSigner.Run(writeFile, requests, policy, blobs, output, scope);
    }

    public void CopyWithout(SignedFile file, IReadOnlySet<int> places, SignatureSavePolicy policy, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(places);
        using Stream content = file.Blobs.Get(file.File).OpenRead();
        if (file.IsOdf)
        {
            OdfSigner.CopyWithout(content, places, output, scope);
        }
        else
        {
            BinaryXmlSigner.CopyWithout(content, places, policy, output, scope);
        }
    }
}
