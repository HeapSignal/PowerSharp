// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Conformance.Robustness;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// The archives that PowerSharp writes, read by programs of others (T06.12.03, TR-PKG-003): <see cref="ZipArchive"/> everywhere, and <c>unzip -t</c>, <c>zipinfo</c>, <c>ditto</c> and the
/// module <c>zipfile</c> of Python where a computer has them. Whether PowerPoint and LibreOffice open the decks is not tested here (TR-PKG-017).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PKG-003")]
public sealed class ExternalVerificationTests
{
    /// <summary>More entries than the 16-bit counts of an archive can say.</summary>
    private const int ManyEntries = 66_000;

    /// <summary>Decks of the corpus, evenly over the list.</summary>
    private const int Sample = 24;

    public TestContext TestContext { get; set; } = null!;

    private static DocumentFormat[] Formats => [DocumentFormat.Pptx, DocumentFormat.Potx, DocumentFormat.Ppsx, DocumentFormat.Odp, DocumentFormat.Otp];

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void ZipArchive_ReadsEveryArchive()
    {
        foreach ((string name, byte[] file, IReadOnlyDictionary<string, byte[]>? contents) in Archives().Append(LargeArchive()))
        {
            using var archive = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            Assert.IsNotEmpty(archive.Entries, name);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream content = entry.Open();
                using var copy = new MemoryStream();
                content.CopyTo(copy);
                Assert.AreEqual(entry.Length, copy.Length, name + " " + entry.FullName);
                if (contents is not null)
                {
                    Assert.IsTrue(contents[entry.FullName].AsSpan().SequenceEqual(copy.ToArray()), name + " " + entry.FullName);
                }
            }

            Assert.AreEqual(contents?.Count ?? archive.Entries.Count, archive.Entries.Count, name);
        }
    }

    // unzip ends with 0 only when it has no warning either. The macOS tools are Info-ZIP too, apart from ditto.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow("unzip", "-tqq")]
    [DataRow("zipinfo", "-t")]
    [DataRow("ditto", "-x -k")]
    [DataRow("python3", "-I -m zipfile -t")]
    public void OtherPrograms_AcceptEveryArchive(string program, string arguments)
    {
        Verify(program, arguments, Archives());
    }

    // A test of its own: ditto cannot check an archive without writing its files, and to write and delete so many takes minutes on the slowest computers.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow("unzip", "-tqq")]
    [DataRow("zipinfo", "-t")]
    [DataRow("ditto", "-x -k")]
    [DataRow("python3", "-I -m zipfile -t")]
    public void OtherPrograms_AcceptMoreEntriesThanSixteenBitsCount(string program, string arguments)
    {
        Verify(program, arguments, [LargeArchive()]);
    }

    private void Verify(string program, string arguments, IEnumerable<(string Name, byte[] File, IReadOnlyDictionary<string, byte[]>? Contents)> archives)
    {
        if (PdfTool.Find(program) is null)
        {
            Assert.Inconclusive(program + " is not installed.");
        }

        using var folder = new TestTempDirectory();
        int count = 0;
        foreach ((string name, byte[] file, _) in archives)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(folder.Path, $"{count++}.zip");
            File.WriteAllBytes(path, file);
            string target = Path.Combine(folder.Path, "out");

            // The limit of the test is the limit of the program too.
            (int exitCode, string text) = PdfTool.Run(program, [.. arguments.Split(' '), path, .. program == "ditto" ? new[] { target } : []], file: null, TestTimeouts.Slow);
            Assert.AreEqual(0, exitCode, $"{program} {arguments} of {name}: {text}");

            // The test of Python names a damaged entry and ends with 0 all the same.
            Assert.DoesNotContain("corrupted", text, name);
            File.Delete(path);
            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }
        }

        TestContext.WriteLine($"{program} accepted {count} archives.");
    }

    // The programs have to be able to say no: one byte of the content is changed.
    [TestMethod]
    [DataRow("unzip", "-tqq")]
    [DataRow("python3", "-I -m zipfile -t")]
    public void OtherPrograms_RefuseADamagedArchive(string program, string arguments)
    {
        if (PdfTool.Find(program) is null)
        {
            Assert.Inconclusive(program + " is not installed.");
        }

        byte[] file = Write(new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["a.bin"] = [.. Enumerable.Range(0, 200).Select(static i => (byte)i)] }, EntryCompression.Store);
        file[^150] ^= 0xFF;
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "damaged.zip");
        File.WriteAllBytes(path, file);

        (int exitCode, string text) = PdfTool.Run(program, [.. arguments.Split(' '), path], file: null);

        Assert.IsTrue(exitCode != 0 || text.Contains("corrupted", StringComparison.Ordinal), text);
    }

    // The name, the file, and the contents when the test itself chose them.
    private static IEnumerable<(string Name, byte[] File, IReadOnlyDictionary<string, byte[]>? Contents)> Archives()
    {
        byte[] text = [.. Enumerable.Range(0, 50_000).Select(static i => (byte)('a' + (i % 7)))];
        byte[] noise = new byte[70_000];
        new Random(1).NextBytes(noise);
        Dictionary<string, byte[]> kinds = new(StringComparer.Ordinal) { ["text.xml"] = text, ["noise.png"] = noise, ["empty.bin"] = [], ["one.bin"] = [1], ["folder/Präsentation 日本.xml"] = text[..100] };
        foreach (EntryCompression compression in Enum.GetValues<EntryCompression>())
        {
            yield return ($"entries, {compression}", Write(kinds, compression), kinds);
        }

        using Presentation built = AccessibleDeck.Create();
        foreach (DocumentFormat format in Formats)
        {
            yield return ($"built deck, {format}", Save(built, format), null);
        }

        CorpusFile[] files = [.. RobustnessDecks.Valid.Where(static file => file.Format == "pptx")];
        for (int i = 0; i < files.Length; i += Math.Max(1, files.Length / Sample))
        {
            using var deck = Presentation.Load(files[i].ReadAllBytes(), RobustnessDecks.LoadOptionsOf(files[i]));
            yield return (files[i].Id, Save(deck, DocumentFormat.Pptx), null);
        }
    }

    private static (string Name, byte[] File, IReadOnlyDictionary<string, byte[]>? Contents) LargeArchive()
    {
        var many = Enumerable.Range(0, ManyEntries).ToDictionary(static i => FormattableString.Invariant($"{i % 100}/{i}"), static i => new[] { (byte)i }, StringComparer.Ordinal);
        return ($"{ManyEntries} entries", Write(many, EntryCompression.Default), many);
    }

    private static byte[] Save(Presentation deck, DocumentFormat format)
    {
        using var output = new MemoryStream();
        deck.Save(output, format);
        return output.ToArray();
    }

    private static byte[] Write(Dictionary<string, byte[]> entries, EntryCompression compression)
    {
        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            foreach ((string name, byte[] content) in entries)
            {
                using Stream entry = writer.CreateEntry(name, compression);
                entry.Write(content);
            }

            writer.Finish();
        }

        return output.ToArray();
    }
}
