// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Pptx;

/// <summary>
/// Tests of the entry and the hash that C2PA defines for formats that are ZIP archives (T40.23.06; C2PA 2.4, section 18.8 and appendix A.6), and of the part that earlier builds wrote instead.
/// </summary>
[TestClass]
[Requirement("FR-ENH-162")]
[Requirement("SR-ENH-001")]
public sealed class ZipManifestTests
{
    private const string Item = "META-INF/content_credential.c2pa";
    private const string EarlierItem = "powersharp/provenance/manifest.c2pa";

    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    public void TheEntry_IsStored_WithoutFlagsAndExtraFields()
    {
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Entry"));

        ZipHeaders headers = ZipManifest.ReadHeaders(new MemoryStream(signed))!.Value;
        ZipHeader entry = headers.Headers.Single(static header => header.Name == Item);
        ReadOnlySpan<byte> local = signed.AsSpan((int)entry.Local);

        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(local[6..]), "The flags: neither encrypted nor with a data descriptor.");
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(local[8..]), "The method: stored.");
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(local[28..]), "The length of the extra field.");
        Assert.AreEqual(entry.Size, entry.Compressed);
    }

    [TestMethod]
    public void TheAssertion_NamesEveryOtherEntryOnce_WithItsHash()
    {
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Assertion"));
        CborValue content = ReadCollection(ProvenancePartTests.Read(signed)[Item]);

        Assert.IsTrue(content.TryGetValue("uris", out CborValue? uris));
        string[] names = [.. uris.Items.Select(static item => item.TryGetValue("uri", out CborValue? uri) ? uri.TextValue : string.Empty)];
        CollectionAssert.AreEquivalent(
            ProvenancePartTests.Read(signed).Keys.Where(static name => name != Item).ToArray(),
            names.Select(Uri.UnescapeDataString).ToArray());
        Assert.Contains("%5BContent_Types%5D.xml", names, "Brackets are not allowed in the path of a URI.");
        Assert.IsTrue(content.TryGetValue("alg", out CborValue? alg));
        Assert.AreEqual("sha256", alg.TextValue);

        // What the standard says, computed here without the code of the library: the headers of the directory without the checksum of the manifest, then the end record.
        ZipHeaders headers = ZipManifest.ReadHeaders(new MemoryStream(signed))!.Value;
        long checksum = headers.Headers.Single(static header => header.Name == Item).Range.Start + 16;
        byte[] directory = [.. signed[(int)headers.Directory.Start..(int)checksum], .. signed[(int)(checksum + 4)..]];
        Assert.IsTrue(content.TryGetValue("zip_central_directory_hash", out CborValue? hash));
        CollectionAssert.AreEqual(SHA256.HashData(directory), hash.ByteStringValue.ToArray());

        ZipHeader first = headers.Headers.OrderBy(static header => header.Local).First();
        ZipHeader second = headers.Headers.OrderBy(static header => header.Local).ElementAt(1);
        CborValue listed = uris.Items.Single(item => item.TryGetValue("uri", out CborValue? uri) && Uri.UnescapeDataString(uri.TextValue) == first.Name);
        Assert.IsTrue(listed.TryGetValue("hash", out hash));
        CollectionAssert.AreEqual(SHA256.HashData(signed.AsSpan((int)first.Local, (int)(second.Local - first.Local))), hash.ByteStringValue.ToArray());
    }

    [TestMethod]
    public void AChangedEntry_IsFound()
    {
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Changed"));
        byte[] changed = Update(signed, static archive => Replace(archive, "docProps/app.xml", "<Properties/>"));

        AssertInvalid(changed);
    }

    [TestMethod]
    public void AnAddedOrRemovedEntry_IsFound()
    {
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Added"));

        AssertInvalid(Update(signed, static archive => Replace(archive, "ppt/added.xml", "<added/>")));
        AssertInvalid(Update(signed, static archive => archive.GetEntry("docProps/app.xml")!.Delete()));
    }

    [TestMethod]
    public void AnEntryThatOnlyTheHeadersOfTheDirectoryHide_IsFound()
    {
        // Bytes between the entries and the directory belong to no entry; the offset of the directory in the end record tells that they are new.
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Hidden"));
        ZipHeaders headers = ZipManifest.ReadHeaders(new MemoryStream(signed))!.Value;
        int start = (int)headers.Directory.Start;
        byte[] changed = [.. signed[..start], .. "hidden"u8, .. signed[start..]];
        BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan((int)headers.End.Start + 6 + 16), start + 6);

        AssertInvalid(changed);
    }

    [TestMethod]
    public void WithoutAHashOfTheDirectory_AFurtherEntryIsReportedAsUncovered()
    {
        byte[] whole = Sign(ProvenancePartTests.Deck("Partial"), hasDirectoryHash: true, static _ => true);
        byte[] partial = Sign(ProvenancePartTests.Deck("Partial"), hasDirectoryHash: false, static name => name != "docProps/app.xml");

        VerificationResult complete = ProvenanceVerifier.Verify(whole, s_trusting);
        Assert.AreEqual(ManifestStatus.Valid, complete.Status, complete.Reason);
        Assert.IsFalse(complete.HasUncoveredBytes);
        VerificationResult result = ProvenanceVerifier.Verify(partial, s_trusting);
        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.IsTrue(result.HasUncoveredBytes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // It signs 39 packages, seconds on an idle machine.
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(7)]
    public void EveryLengthOfATitle_FitsTheReservedSpace(int step)
    {
        // The signature takes most differences; a few sizes need a change of the binding, too.
        byte[] deck = ProvenancePartTests.Deck("Sizes");
        for (int length = step; length < 40 * step; length += step)
        {
            var manifest = new ProvenanceManifest(SignedImages.Manifest.ContentHash.Span, SignedImages.Manifest.Assertions, new string('t', length), SignedImages.Manifest.ClaimGenerator);
            using var output = new MemoryStream();
            ProvenancePart.Embed(new MemoryStream(deck), output, manifest, SignedImages.Signer());
            VerificationResult result = ProvenanceVerifier.Verify(output.ToArray(), s_trusting);
            Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // It signs a store for each of 22 sizes, seconds on an idle machine.
    public void EveryReservedSize_IsMet()
    {
        ZipCollectionEntry[] entries = [.. Enumerable.Range(0, 40).Select(static i => new ZipCollectionEntry("ppt/slides/slide" + i + ".xml", new DataHashRange(i * 100, 100), 70))];
        byte[][] hashes = [.. entries.Select(static entry => SHA256.HashData(BitConverter.GetBytes(entry.Range.Start)))];
        int least = Build(0);

        // The padding of the signature cannot take 29 and 262 bytes, where its length needs another byte.
        foreach (int extra in (int[])[5, 6, .. Enumerable.Range(24, 10), .. Enumerable.Range(258, 10)])
        {
            Assert.AreEqual(least + extra, Build(least + extra));
        }

        int Build(int reserved)
        {
            Func<int, ProvenanceManifest> bind = pad => CollectionHash.Bind(SignedImages.Manifest, entries, hashes, new byte[32], pad);
            IProvenanceSigner signer = SignedImages.Signer();
            return reserved == 0
                ? new ManifestStoreWriter(TimeProvider.System, CoseSign1.CreateClaimSigner(signer)).Write(bind(0)).Length
                : ManifestStoreFitter.Build(reserved, TimeProvider.System, bind, claim => CoseSign1.SignParts(signer, claim, null)).Length;
        }
    }

    [TestMethod]
    public void ThePartOfEarlierBuilds_IsReadAndKept()
    {
        byte[] earlier = EmbedAsEarlierBuilds(ProvenancePartTests.Deck("Earlier"));

        VerificationResult result = ProvenanceVerifier.Verify(earlier, s_trusting);
        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.AreEqual(ManifestLocation.Pptx, result.Location);
        Assert.IsFalse(result.HasUncoveredBytes);

        using var deck = Presentation.Load(new MemoryStream(earlier));
        _ = deck.Slides.Add(deck.Layouts[0]);
        using var saved = new MemoryStream();
        deck.Save(saved, DocumentFormat.Pptx);
        Dictionary<string, byte[]> after = ProvenancePartTests.Read(saved.ToArray());
        CollectionAssert.AreEqual(ProvenancePartTests.Read(earlier)[EarlierItem], after[EarlierItem], "A save without a signature keeps it where it is.");
    }

    [TestMethod]
    public void ANewManifest_ReplacesThePartOfEarlierBuilds()
    {
        byte[] signed = ProvenancePartTests.Embed(EmbedAsEarlierBuilds(ProvenancePartTests.Deck("Move")));

        VerificationResult result = ProvenanceVerifier.Verify(signed, s_trusting);
        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Dictionary<string, byte[]> entries = ProvenancePartTests.Read(signed);
        Assert.IsFalse(entries.ContainsKey(EarlierItem));
        Assert.HasCount(2, ManifestStoreWriter.ReadManifests(entries[Item], JumbfReaderOptions.Default), "The old manifest is an ingredient.");
        Assert.DoesNotContain("powersharp", Encoding.UTF8.GetString(entries["[Content_Types].xml"]));
        Assert.DoesNotContain("powersharp", Encoding.UTF8.GetString(entries["_rels/.rels"]));
    }

    [TestMethod]
    public void TwoManifests_AreRefused()
    {
        byte[] signed = ProvenancePartTests.Embed(ProvenancePartTests.Deck("Two"));
        byte[] store = ProvenancePartTests.Read(signed)[Item];
        byte[] both = Update(signed, archive =>
        {
            using Stream entry = archive.CreateEntry(EarlierItem, CompressionLevel.NoCompression).Open();
            entry.Write(store);
        });

        AssertInvalid(both);
    }

    private static void AssertInvalid(byte[] package)
    {
        VerificationResult result = ProvenanceVerifier.Verify(package, s_trusting);
        Assert.AreEqual(ManifestStatus.Invalid, result.Status, result.Reason);
    }

    private static CborValue ReadCollection(byte[] store)
    {
        JumbfBox manifest = ManifestStoreWriter.ReadManifests(store, JumbfReaderOptions.Default)[^1];
        Assert.IsTrue(manifest.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsTrue(assertions.TryGetChildByLabel("c2pa.hash.collection.data", out JumbfBox box));
        Assert.IsTrue(box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor));
        Assert.IsTrue(CborCodec.TryDecode(cbor.Payload, null, out CborValue? content, out _));
        return content;
    }

    private static byte[] Update(byte[] package, Action<ZipArchive> change)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            change(archive);
        }

        return stream.ToArray();
    }

    private static void Replace(ZipArchive archive, string name, string content)
    {
        archive.GetEntry(name)?.Delete();
        using Stream entry = archive.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }

    // Puts a store that the caller gives into the finished archive, with its two checksums.
    private static byte[] Complete(byte[] package, Func<byte[], byte[]> sign)
    {
        ManifestReader.Extraction place = ZipManifest.Find(new MemoryStream(package), int.MaxValue).OrThrow();
        byte[] store = sign(package);
        Assert.HasCount((int)place.Length, store);
        store.CopyTo(package.AsSpan((int)place.Start));
        foreach (DataHashRange checksum in place.Checksums)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan((int)checksum.Start), Crc32.Compute(store));
        }

        return package;
    }

    // A signer that leaves out what the standard lets it leave out.
    private static byte[] Sign(byte[] package, bool hasDirectoryHash, Func<string, bool> isListed)
    {
        const int Reserved = 24_576;
        byte[] prepared = WithStore(package, Item, Reserved, static archive => ReplaceText(archive, "[Content_Types].xml", "<Override ", "<Default Extension=\"c2pa\" ContentType=\"application/c2pa\"/><Override "));
        return Complete(prepared, file =>
        {
            using var stream = new MemoryStream(file);
            ZipCollection archive = ZipCollection.Read(stream)!;
            List<KeyValuePair<string, CborValue>> content =
            [
                new("uris", CborValue.CreateArray(archive.Entries.Where(entry => isListed(entry.Name)).Select(entry => CborValue.CreateTextMap(
                [
                    new("uri", CborValue.FromText(entry.Name)),
                    new("hash", CborValue.FromByteString(ZipCollection.Hash(stream, HashAlgorithmName.SHA256, entry))),
                ])))),
                new("alg", CborValue.FromText("sha256")),
            ];
            if (hasDirectoryHash)
            {
                content.Add(new("zip_central_directory_hash", CborValue.FromByteString(archive.HashDirectory(stream, HashAlgorithmName.SHA256))));
            }

            var manifest = new ProvenanceManifest(
                SignedImages.Manifest.ContentHash.Span,
                [.. SignedImages.Manifest.Assertions, new CborAssertion("c2pa.hash.collection.data", CborValue.CreateTextMap(content))],
                SignedImages.Manifest.Title,
                SignedImages.Manifest.ClaimGenerator);
            IProvenanceSigner signer = SignedImages.Signer();
            return ManifestStoreFitter.Build(Reserved, TimeProvider.System, _ => manifest, claim => CoseSign1.SignParts(signer, claim, null));
        });
    }

    // The package as builds before T40.23.06 wrote it: a part with a relationship, bound by the hash of the whole file without the store and its two checksums.
    private static byte[] EmbedAsEarlierBuilds(byte[] package)
    {
        const int Reserved = 8192;
        byte[] prepared = WithStore(package, EarlierItem, Reserved, static archive =>
        {
            ReplaceText(archive, "[Content_Types].xml", "</Types>", "<Override PartName=\"/" + EarlierItem + "\" ContentType=\"application/vnd.powersharp.c2pa+cbor\"/></Types>");
            ReplaceText(archive, "_rels/.rels", "</Relationships>", "<Relationship Id=\"rIdManifest\" Type=\"https://heapsignal.github.io/PowerSharp/ns/2026/relationships/provenance\" Target=\"" + EarlierItem + "\"/></Relationships>");
        });
        return Complete(prepared, file =>
        {
            ManifestReader.Extraction place = ZipManifest.Find(new MemoryStream(file), int.MaxValue).OrThrow();
            var binding = new DataHashBinding(SignedImages.Manifest, SignedImages.Signer(), place.Start, Reserved, new DataHashBindingOptions { FurtherExclusions = place.Checksums, TimeProvider = TimeProvider.System });
            return binding.Complete(file);
        });
    }

    private static byte[] WithStore(byte[] package, string item, int reserved, Action<ZipArchive> declare)
    {
        return Update(package, archive =>
        {
            declare(archive);
            using Stream entry = archive.CreateEntry(item, CompressionLevel.NoCompression).Open();
            entry.Write(new byte[reserved]);
        });
    }

    private static void ReplaceText(ZipArchive archive, string name, string old, string text)
    {
        string content;
        using (var reader = new StreamReader(archive.GetEntry(name)!.Open()))
        {
            content = reader.ReadToEnd();
        }

        int at = content.IndexOf(old, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, at, name);
        Replace(archive, name, content[..at] + text + content[(at + old.Length)..]);
    }
}
