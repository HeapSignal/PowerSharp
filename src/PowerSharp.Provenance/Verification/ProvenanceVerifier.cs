// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Verification;

/// <summary>
/// Checks the C2PA manifest of a PNG file, a JPEG file, a PDF file, a package of the PPTX family or a sidecar (spec 40 FR-ENH-164, FR-ENH-408, T40.24.01): the hashes of its assertions, the signature of its claim and that
/// it belongs to the bytes of the file. The active manifest is checked and the ones of its ingredients are not.
/// </summary>
/// <remarks>
/// The input can come from anybody. Whatever it is, the methods give a result: a manifest that is damaged, too large or beyond what they know is <see cref="ManifestStatus.Invalid"/>
/// with a reason. They open no connection: time-stamps and revocation are not checked, and a certificate that is not valid any more is therefore not trusted.
/// </remarks>
public static class ProvenanceVerifier
{
    private const string FirstClaimLabel = "c2pa.claim";
    private const string Self = "self#jumbf=";
    private const string UnusableValue = "The manifest has a certificate, a key or a value that cannot be used.";
    private const int MaxCertificates = 16;
    private const int MaxSourceTypeLength = 128;

    /// <summary>Checks the manifest that a file has inside.</summary>
    /// <param name="asset">The PNG, JPEG or PDF file or the package. Any other file gives <see cref="ManifestStatus.None"/>.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public static VerificationResult Verify(ReadOnlyMemory<byte> asset, ProvenanceVerifierOptions? options = null)
    {
        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        ManifestReader.Extraction found = ManifestReader.Extract(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize);
        using MemoryStream? archive = found.Location == ManifestLocation.Pptx ? ManifestReader.Open(asset) : null;
        return Judge(found, assertion => assertion.Verify(asset.Span), archive, options);
    }

    /// <summary>Checks the manifest that a file has inside. A package of the PPTX family is read in parts, so it can be larger than the memory.</summary>
    /// <param name="asset">The file: readable and seekable. It is read from its start and not closed.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="asset"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="asset"/> cannot be read or sought, or an option has an invalid value.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static VerificationResult VerifyStream(Stream asset, ProvenanceVerifierOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!asset.CanRead || !asset.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(asset));
        }

        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        if (!ZipManifest.IsZip(asset))
        {
            return asset.Length > Array.MaxLength ? new VerificationResult(ManifestStatus.None, ManifestLocation.None) : Verify(ManifestReader.ReadAll(asset), options);
        }

        return Judge(
            ZipManifest.Find(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize),
            assertion =>
            {
                asset.Position = 0;
                return assertion.Verify(asset);
            },
            asset,
            options);
    }

    private static VerificationResult Judge(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus> bind, Stream? archive, ProvenanceVerifierOptions options)
    {
        return found.Location switch
        {
            ManifestLocation.None => new VerificationResult(ManifestStatus.None, ManifestLocation.None),
            ManifestLocation.Sidecar => new VerificationResult(ManifestStatus.Invalid, ManifestLocation.Sidecar, "This is a sidecar; its file is needed to check it."),
            _ => found.Store is null
                ? new VerificationResult(ManifestStatus.Invalid, found.Location, found.Error)
                : Check(found, bind, archive, options),
        };
    }

    /// <summary>Checks the manifest that lies beside a file.</summary>
    /// <param name="asset">The file, of any format.</param>
    /// <param name="manifestStore">The bytes of the <c>.c2pa</c> file.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public static VerificationResult VerifySidecar(ReadOnlyMemory<byte> asset, ReadOnlyMemory<byte> manifestStore, ProvenanceVerifierOptions? options = null)
    {
        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        ManifestReader.Extraction found = ManifestReader.Extract(manifestStore, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize);
        return found is { Location: ManifestLocation.Sidecar, Store: not null }
            ? Check(found, assertion => assertion.Verify(asset.Span), null, options)
            : new VerificationResult(ManifestStatus.Invalid, ManifestLocation.Sidecar, found.Location == ManifestLocation.Sidecar ? found.Error : "The sidecar is not a manifest store.");
    }

    /// <summary>
    /// Checks the manifest store of a file that becomes an ingredient and writes down what was found, as the <c>validationResults</c> of the ingredient assertion. Trust and the validity of
    /// certificates are not checked, so nothing is said about them.
    /// </summary>
    /// <param name="found">The store and its place.</param>
    /// <param name="asset">The file that has the store.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The map with the results of the active manifest.</returns>
    internal static CborValue Describe(ManifestReader.Extraction found, ReadOnlyMemory<byte> asset, EnhancementLimits limits)
    {
        using MemoryStream? archive = found.Location == ManifestLocation.Pptx ? ManifestReader.Open(asset) : null;
        return Describe(found, assertion => assertion.Verify(asset.Span), archive, limits);
    }

    /// <summary>The same for a package of the PPTX family.</summary>
    /// <param name="found">The store and its place.</param>
    /// <param name="package">The package, readable and seekable.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The map with the results of the active manifest.</returns>
    internal static CborValue DescribePackage(ManifestReader.Extraction found, Stream package, EnhancementLimits limits)
    {
        return Describe(
            found,
            assertion =>
            {
                package.Position = 0;
                return assertion.Verify(package);
            },
            package,
            limits);
    }

    /// <summary>The same for a store whose file is not known: nothing is said about its binding.</summary>
    /// <param name="store">The bytes of the store.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The map with the results of the active manifest.</returns>
    internal static CborValue DescribeStore(ReadOnlyMemory<byte> store, EnhancementLimits limits)
    {
        return Describe(new ManifestReader.Extraction(store.ToArray(), ManifestLocation.Sidecar, 0, 0, null), null, null, limits);
    }

    private static CborValue Describe(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus>? bind, Stream? archive, EnhancementLimits limits)
    {
        var verification = new Verification(found, bind, archive, ProvenanceVerifierOptions.Default with { Limits = limits });
        try
        {
            _ = verification.Run();
        }
        catch (InvalidManifestException exception)
        {
            return ValidationResults.Create(verification.Passed, new ValidationStatus(exception.Code, verification.ManifestUri, exception.Message));
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return ValidationResults.Create(verification.Passed, new ValidationStatus("general.error", verification.ManifestUri, UnusableValue));
        }

        return ValidationResults.Create(verification.Passed);
    }

    // The framework refuses some damaged keys and certificates only when they are used. Its text can quote the input.
    private static bool IsDamage(Exception exception)
    {
        return exception is CryptographicException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException;
    }

    private static VerificationResult Check(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus> bind, Stream? archive, ProvenanceVerifierOptions options)
    {
        try
        {
            return new Verification(found, bind, archive, options).Run();
        }
        catch (InvalidManifestException exception)
        {
            return new VerificationResult(ManifestStatus.Invalid, found.Location, exception.Message);
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return new VerificationResult(ManifestStatus.Invalid, found.Location, UnusableValue);
        }
    }

    /// <summary>Ends a check. It never leaves this class.</summary>
    private sealed class InvalidManifestException(string reason, string code = "general.error") : Exception(reason)
    {
        /// <summary>Gets the status code of C2PA for the reason.</summary>
        public string Code { get; } = code;
    }

    private sealed class Verification(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus>? bind, Stream? archive, ProvenanceVerifierOptions options)
    {
        private readonly CborDecodeOptions _cbor = CborDecodeOptions.FromEnhancementLimits(options.Limits);

        /// <summary>Gets the checks that passed, in their order.</summary>
        public List<ValidationStatus> Passed { get; } = [];

        /// <summary>Gets the URI of the active manifest, or <see langword="null"/> before it is found.</summary>
        public string? ManifestUri { get; private set; }

        public VerificationResult Run()
        {
            if (!JumbfReader.TryRead(found.Store, JumbfReaderOptions.FromEnhancementLimits(options.Limits), out IReadOnlyList<JumbfBox> boxes, out string? error))
            {
                throw new InvalidManifestException("The manifest store cannot be read: " + error);
            }

            JumbfBox manifest = boxes is [{ IsSuperbox: true, Label: ManifestStoreWriter.StoreLabel } store] && store.Children.LastOrDefault(static box => box.IsSuperbox) is { } active
                ? active
                : throw new InvalidManifestException("The manifest store has no manifest.");
            RequireType(boxes[0], C2paContentTypes.ManifestStore);
            RequireType(manifest, C2paContentTypes.Manifest);
            ManifestUri = Self + "/" + ManifestStoreWriter.StoreLabel + "/" + manifest.Label;
            JumbfBox claimBox = Single(manifest, Claim.Label) ?? Single(manifest, FirstClaimLabel) ?? throw new InvalidManifestException("The manifest has no claim.", "claim.missing");
            RequireType(claimBox, C2paContentTypes.Claim);
            JumbfBox signatureBox = Single(manifest, C2paLabels.Signature) ?? throw new InvalidManifestException("The manifest has no signature.", "claimSignature.missing");
            RequireType(signatureBox, C2paContentTypes.ClaimSignature);
            JumbfBox assertions = Single(manifest, C2paLabels.AssertionStore) ?? throw new InvalidManifestException("The manifest has no assertions.");
            RequireType(assertions, C2paContentTypes.AssertionStore);
            ReadOnlyMemory<byte> claimBytes = ContentOf(claimBox, "claim");
            CborValue claim = Decode(claimBytes, "claim");
            if (claim.Kind != CborKind.Map || TextOf(claim, "signature") is not { } signatureUri || !Names(signatureUri, manifest, C2paLabels.Signature))
            {
                throw new InvalidManifestException("The claim does not name its signature.", "claimSignature.missing");
            }

            // The signature first: nothing else of the manifest means anything without it.
            (ProvenanceSigningAlgorithm algorithm, X509Certificate2Collection certificates) = CheckSignature(ContentOf(signatureBox, "signature"), claimBytes.Span);
            Passed.Add(new ValidationStatus("claimSignature.validated", ManifestUri + "/" + C2paLabels.Signature));
            try
            {
                List<JumbfBox> declared = CheckAssertions(claim, manifest, assertions);
                bool hasUncoveredBytes = CheckBinding(declared, TextOf(claim, "alg"));
                (SignerTrust trust, string? reason) = CheckTrust(certificates);
                return new VerificationResult(ManifestStatus.Valid, found.Location)
                {
                    Trust = trust,
                    TrustReason = reason,
                    Signer = MessageText.Sanitize(certificates[0].Subject),
                    Algorithm = algorithm,
                    ClaimGenerator = GeneratorOf(claim),
                    Title = TextOf(claim, "dc:title") is { } title ? MessageText.Sanitize(title) : null,
                    DigitalSourceTypes = SourceTypesOf(declared),
                    HasUncoveredBytes = hasUncoveredBytes,
                };
            }
            finally
            {
                foreach (X509Certificate2 certificate in certificates)
                {
                    certificate.Dispose();
                }
            }
        }

        // Nothing signs the boxes around the claim, so another reader could take a box of another type for something else.
        private static void RequireType(JumbfBox box, Guid type)
        {
            if (box.Description?.TypeUuid != type)
            {
                throw new InvalidManifestException("A box of the manifest has a wrong or unknown type: " + MessageText.Sanitize(box.Label) + ".");
            }
        }

        private static JumbfBox? Single(JumbfBox parent, string label)
        {
            JumbfBox? result = null;
            foreach (JumbfBox child in parent.Children)
            {
                if (string.Equals(child.Label, label, StringComparison.Ordinal))
                {
                    // Two boxes of a name would let one be checked and the other be read.
                    result = result is null ? child : throw new InvalidManifestException("The manifest has two boxes with the name " + label + ".");
                }
            }

            return result;
        }

        private static ReadOnlyMemory<byte> ContentOf(JumbfBox box, string what)
        {
            return box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox content) ? content.Payload : throw new InvalidManifestException("The " + what + " has no CBOR content.");
        }

        private static string? TextOf(CborValue map, string key)
        {
            return map.Kind == CborKind.Map && map.TryGetValue(key, out CborValue? value) && value.Kind == CborKind.TextString ? value.TextValue : null;
        }

        // A URI of the manifest itself is relative to it, or absolute with its label.
        private static bool Names(string uri, JumbfBox manifest, string path)
        {
            return uri.StartsWith(Self, StringComparison.Ordinal)
                && (uri.AsSpan(Self.Length).SequenceEqual(path)
                    || uri.AsSpan(Self.Length).SequenceEqual("/" + ManifestStoreWriter.StoreLabel + "/" + manifest.Label + "/" + path));
        }

        private static string? GeneratorOf(CborValue claim)
        {
            if (claim.TryGetValue("claim_generator_info", out CborValue? info))
            {
                // One map in the second version of the claim, a list of them in the first.
                CborValue? first = info.Kind == CborKind.Array && info.Items.Count > 0 ? info.Items[0] : info;
                if (TextOf(first, "name") is { } name)
                {
                    return MessageText.Sanitize(TextOf(first, "version") is { } version ? name + "/" + version : name);
                }
            }

            return TextOf(claim, "claim_generator") is { } text ? MessageText.Sanitize(text) : null;
        }

        private CborValue Decode(ReadOnlyMemory<byte> data, string what)
        {
            return CborCodec.TryDecode(data, _cbor, out CborValue? value, out string? error) ? value : throw new InvalidManifestException("The " + what + " cannot be read: " + error);
        }

        // Every assertion of the store has to be in the claim with its hash, and every one of the claim in the store.
        private List<JumbfBox> CheckAssertions(CborValue claim, JumbfBox manifest, JumbfBox assertions)
        {
            string claimAlgorithm = TextOf(claim, "alg") ?? Claim.HashAlgorithm;
            var declared = new List<JumbfBox>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string list in new[] { "created_assertions", "gathered_assertions", "assertions" })
            {
                if (!claim.TryGetValue(list, out CborValue? items))
                {
                    continue;
                }

                if (items.Kind != CborKind.Array)
                {
                    throw new InvalidManifestException("The claim has a wrong list of assertions.");
                }

                foreach (CborValue item in items.Items)
                {
                    if (TextOf(item, "url") is not { } url || !item.TryGetValue("hash", out CborValue? hash) || hash.Kind != CborKind.ByteString)
                    {
                        throw new InvalidManifestException("The claim has a wrong list of assertions.");
                    }

                    string label = url[(url.LastIndexOf('/') + 1)..];
                    if (!Names(url, manifest, C2paLabels.AssertionStore + "/" + label) || Single(assertions, label) is not { IsSuperbox: true } box)
                    {
                        throw new InvalidManifestException("The claim names an assertion that is not there.", "assertion.missing");
                    }

                    if (!seen.Add(label))
                    {
                        throw new InvalidManifestException("The claim names an assertion twice.");
                    }

                    if (!DataHashing.TryGetAlgorithm(TextOf(item, "alg") ?? claimAlgorithm, out HashAlgorithmName algorithm))
                    {
                        throw new InvalidManifestException("The hash algorithm of an assertion is not supported.", "algorithm.unsupported");
                    }

                    if (!CryptographicOperations.FixedTimeEquals(CryptographicOperations.HashData(algorithm, HashedUri.ContentOf(box)), hash.ByteStringValue.Span))
                    {
                        throw new InvalidManifestException("An assertion was changed: " + MessageText.Sanitize(label) + ".", "assertion.hashedURI.mismatch");
                    }

                    Passed.Add(new ValidationStatus("assertion.hashedURI.match", AssertionUri(label)));
                    declared.Add(box);
                }
            }

            return declared.Count == assertions.Children.Count ? declared : throw new InvalidManifestException("The manifest has an assertion that the claim does not name.", "assertion.undeclared");
        }

        private string AssertionUri(string label)
        {
            return ManifestUri + "/" + C2paLabels.AssertionStore + "/" + label;
        }

        private bool CheckBinding(List<JumbfBox> declared, string? claimAlgorithm)
        {
            if (bind is null)
            {
                return false;
            }

            JumbfBox? collection = archive is null ? null : declared.SingleOrDefault(static box => box.Label == CollectionHash.AssertionLabel);
            JumbfBox? box = declared.SingleOrDefault(static box => box.Label == DataHashBinding.AssertionLabel);
            if (collection is not null)
            {
                // C2PA allows one binding to the file.
                return box is not null
                    ? throw new InvalidManifestException("The manifest is bound to the file in two ways.", "assertion.multipleHardBindings")
                    : VerifyCollection(collection, claimAlgorithm);
            }

            if (box is null)
            {
                throw new InvalidManifestException("The manifest is not bound to the bytes of the file by a data hash or, in a package, by the hash of a collection, the only bindings that are supported.", "claim.hardBindings.missing");
            }

            if (!DataHashAssertion.TryParse(Decode(ContentOf(box, "data hash"), "data hash"), out DataHashAssertion? assertion))
            {
                throw new InvalidManifestException("The data hash cannot be read.", "assertion.dataHash.malformed");
            }

            switch (bind(assertion))
            {
                case DataHashStatus.Valid:
                    Passed.Add(new ValidationStatus("assertion.dataHash.match", AssertionUri(DataHashBinding.AssertionLabel)));
                    return assertion.Exclusions.Any(range => !found.Covers(range));
                case DataHashStatus.HashMismatch:
                    throw new InvalidManifestException("The file was changed after it was signed.", "assertion.dataHash.mismatch");
                case DataHashStatus.InvalidExclusions:
                    throw new InvalidManifestException("The data hash leaves out bytes that the file does not have.", "assertion.dataHash.malformed");
                default:
                    throw new InvalidManifestException("The algorithm of the data hash is not supported.", "algorithm.unsupported");
            }
        }

        private bool VerifyCollection(JumbfBox collection, string? claimAlgorithm)
        {
            if (!CollectionHash.TryVerify(Decode(ContentOf(collection, "hash of the collection"), "hash of the collection"), claimAlgorithm, archive!, out bool isComplete, out string? error))
            {
                throw new InvalidManifestException(error, "assertion.collectionHash.mismatch");
            }

            Passed.Add(new ValidationStatus("assertion.collectionHash.match", AssertionUri(CollectionHash.AssertionLabel)));
            return !isComplete;
        }

        private List<string> SourceTypesOf(List<JumbfBox> declared)
        {
            var types = new List<string>();
            foreach (JumbfBox box in declared)
            {
                if (box.Label is not { } label || !label.StartsWith("c2pa.actions", StringComparison.Ordinal))
                {
                    continue;
                }

                CborValue content = Decode(ContentOf(box, "list of actions"), "list of actions");
                if (content.Kind == CborKind.Map && content.TryGetValue("actions", out CborValue? actions) && actions.Kind == CborKind.Array)
                {
                    foreach (CborValue action in actions.Items)
                    {
                        if (TextOf(action, "digitalSourceType") is { } type && CleanSourceType(type) is var clean && !types.Contains(clean, StringComparer.Ordinal))
                        {
                            types.Add(clean);
                        }
                    }
                }
            }

            return types;
        }

        // The URIs that count are longer than what a message keeps of a text, so they are kept whole.
        private static string CleanSourceType(string type)
        {
            return type is DigitalSourceTypes.TrainedAlgorithmicMedia or DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia
                ? type
                : type.Length <= MaxSourceTypeLength ? MessageText.Escape(type) : MessageText.Sanitize(type);
        }

        private (ProvenanceSigningAlgorithm Algorithm, X509Certificate2Collection Certificates) CheckSignature(ReadOnlyMemory<byte> signature, ReadOnlySpan<byte> claim)
        {
            CborValue cose = Decode(signature, "signature");
            if (cose.Kind == CborKind.Tag && cose.TagNumber == CoseSign1.Tag)
            {
                cose = cose.TagContent;
            }

            if (cose is not { Kind: CborKind.Array, Items: [{ Kind: CborKind.ByteString } header, { Kind: CborKind.Map } unprotectedHeader, { Kind: CborKind.Null }, { Kind: CborKind.ByteString } value] })
            {
                throw new InvalidManifestException("The signature is not a COSE signature without its payload.");
            }

            CborValue protectedHeader = Decode(header.ByteStringValue, "header of the signature");
            if (protectedHeader.Kind != CborKind.Map || !protectedHeader.TryGetValue(CoseSign1.AlgorithmLabel, out CborValue? id) || id.Kind != CborKind.Integral || !TryGetAlgorithm(id.IntegerValue, out ProvenanceSigningAlgorithm algorithm))
            {
                throw new InvalidManifestException("The algorithm of the signature is not supported.", "algorithm.unsupported");
            }

            // The padding is the only part of the store that nothing signs and nobody reads.
            if (unprotectedHeader.TryGetValue(CoseSignatureParts.PadLabel, out CborValue? pad) && pad.Kind == CborKind.ByteString && pad.ByteStringValue.Span.ContainsAnyExcept((byte)0))
            {
                throw new InvalidManifestException("The padding of the signature has content.");
            }

            X509Certificate2Collection certificates = ReadCertificates(protectedHeader, unprotectedHeader);
            byte[] signed = CoseSign1.EncodeSignatureStructure(header.ByteStringValue.ToArray(), claim);
            return IsSignedBy(certificates[0], algorithm, signed, value.ByteStringValue.Span)
                ? (algorithm, certificates)
                : throw new InvalidManifestException("The signature does not fit the claim.", "claimSignature.mismatch");
        }

        private static X509Certificate2Collection ReadCertificates(CborValue protectedHeader, CborValue unprotectedHeader)
        {
            // The first versions of C2PA had the chain in the unprotected header.
            if (!protectedHeader.TryGetValue(CoseSign1.X5ChainLabel, out CborValue? chain) && !unprotectedHeader.TryGetValue(CoseSign1.X5ChainLabel, out chain) && !unprotectedHeader.TryGetValue("x5chain", out chain))
            {
                throw new InvalidManifestException("The signature has no certificate.", "signingCredential.invalid");
            }

            IReadOnlyList<CborValue> items = chain.Kind == CborKind.Array ? chain.Items : [chain];
            if (items.Count is 0 or > MaxCertificates || items.Any(static item => item.Kind != CborKind.ByteString))
            {
                throw new InvalidManifestException("The list of certificates is wrong.", "signingCredential.invalid");
            }

            var certificates = new X509Certificate2Collection();
            try
            {
                foreach (CborValue item in items)
                {
                    _ = certificates.Add(X509CertificateLoader.LoadCertificate(item.ByteStringValue.Span));
                }
            }
            catch (CryptographicException)
            {
                throw new InvalidManifestException("A certificate cannot be read.", "signingCredential.invalid");
            }

            return certificates;
        }

        private static bool TryGetAlgorithm(long id, out ProvenanceSigningAlgorithm algorithm)
        {
            foreach (ProvenanceSigningAlgorithm candidate in Enum.GetValues<ProvenanceSigningAlgorithm>())
            {
                if (CoseSign1.GetCoseAlgorithmId(candidate) == id)
                {
                    algorithm = candidate;
                    return true;
                }
            }

            algorithm = default;
            return false;
        }

        private static bool IsSignedBy(X509Certificate2 certificate, ProvenanceSigningAlgorithm algorithm, byte[] data, ReadOnlySpan<byte> signature)
        {
            HashAlgorithmName hash = algorithm switch
            {
                ProvenanceSigningAlgorithm.ES256 or ProvenanceSigningAlgorithm.PS256 => HashAlgorithmName.SHA256,
                ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => HashAlgorithmName.SHA384,
                _ => HashAlgorithmName.SHA512,
            };
            if (algorithm is ProvenanceSigningAlgorithm.PS256 or ProvenanceSigningAlgorithm.PS384 or ProvenanceSigningAlgorithm.PS512)
            {
                using RSA? rsa = certificate.GetRSAPublicKey();
                return rsa is { KeySize: >= 2048 } && rsa.VerifyData(data, signature, hash, RSASignaturePadding.Pss);
            }

            using ECDsa? ecdsa = certificate.GetECDsaPublicKey();
            return ecdsa is not null && ecdsa.VerifyData(data, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        private (SignerTrust Trust, string? Reason) CheckTrust(X509Certificate2Collection certificates)
        {
            if (options.TrustAnchors.Count == 0)
            {
                return (SignerTrust.NotChecked, null);
            }

            if (certificates[0].Extensions.OfType<X509KeyUsageExtension>().Any(static usage => (usage.KeyUsages & X509KeyUsageFlags.DigitalSignature) == 0))
            {
                return (SignerTrust.Untrusted, "The certificate is not one for signatures.");
            }

            using var chain = new X509Chain();
            X509ChainPolicy policy = chain.ChainPolicy;
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.RevocationMode = X509RevocationMode.NoCheck;
            policy.DisableCertificateDownloads = true;
            policy.VerificationTimeIgnored = false;
            policy.VerificationTime = options.TimeProvider.GetUtcNow().LocalDateTime;
            foreach (ReadOnlyMemory<byte> anchor in options.TrustAnchors)
            {
                _ = policy.CustomTrustStore.Add(X509CertificateLoader.LoadCertificate(anchor.Span));
            }

            policy.ExtraStore.AddRange(certificates);
            try
            {
                if (chain.Build(certificates[0]))
                {
                    return (SignerTrust.Trusted, null);
                }

                bool isTime = chain.ChainStatus.Any(static status => status.Status == X509ChainStatusFlags.NotTimeValid);
                return (SignerTrust.Untrusted, isTime ? "A certificate is not valid at the time of the check." : "The certificate does not lead to a trust anchor.");
            }
            finally
            {
                foreach (X509ChainElement element in chain.ChainElements)
                {
                    element.Certificate.Dispose();
                }

                foreach (X509Certificate2 anchor in policy.CustomTrustStore)
                {
                    anchor.Dispose();
                }
            }
        }
    }
}
