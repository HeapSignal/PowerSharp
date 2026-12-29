// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using PowerSharp.Import.Pdf;
using PowerSharp.Security;
using PowerSharp.Testing.Fonts;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;
using CorpusStore = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Import;

/// <summary>A page of the corpus: the picture that the external renderer made of it, and its paragraphs in the order in which they are read.</summary>
internal sealed record CorpusPage(string Render, string RenderHash, IReadOnlyList<string> Paragraphs);

/// <summary>A file of <c>corpus/pdf/import/manifest.json</c> (T31.29.01).</summary>
internal sealed record CorpusPdf(string Name, string Category, string License, string Hash, string? Password, bool HasNoText, IReadOnlyList<CorpusPage> Pages)
{
    /// <summary>Reads the file; without the archive in the cache the test is inconclusive.</summary>
    public byte[] Read()
    {
        return PdfImportCorpus.Read(Name);
    }

    /// <summary>Imports the file.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options; the password is added.</param>
    public PdfImportResult Import(Presentation target, PdfReadOptions options)
    {
        return PdfImporter.ImportPages(target, Read(), options with { Password = Password is null ? null : SecretValue.FromChars(Password), Fonts = TestFonts.Options });
    }

    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
/// Reads the corpus of the PDF import, which <c>tools/CorpusTools/PdfGroundTruth.cs</c> makes. The repository has the manifest with the text and the hashes; the files and their renders are in one archive of
/// the corpus store, as FR-TST-040 wants it.
/// </summary>
internal static class PdfImportCorpus
{
    private static readonly Lazy<Dictionary<string, byte[]>> s_content = new(ReadArchive);

    /// <summary>Gets the manifest.</summary>
    public static JsonNode Manifest { get; } = JsonNode.Parse(File.ReadAllText(Path.Combine(FindRoot(), "corpus", "pdf", "import", "manifest.json")))!;

    /// <summary>Gets the archive with the files and their renders.</summary>
    public static CorpusFile Archive { get; } = CorpusStore.Default.Get((string)Manifest["archive"]!);

    /// <summary>Gets the paths in the archive.</summary>
    public static IEnumerable<string> Paths => Content.Keys;

    /// <summary>Gets the files.</summary>
    public static IReadOnlyList<CorpusPdf> Files { get; } =
    [
        .. Manifest["files"]!.AsArray().Select(static file => new CorpusPdf(
            (string)file!["path"]!,
            (string)file["category"]!,
            (string?)file["license"] ?? string.Empty,
            (string)file["sha256"]!,
            (string?)file["password"],
            (bool?)file["hasNoText"] ?? false,
            [
                .. file["pages"]!.AsArray().Select(static page => new CorpusPage(
                    (string)page!["render"]!["path"]!, (string)page["render"]!["sha256"]!, [.. page["paragraphs"]!.AsArray().Select(static text => (string)text!)])),
            ])),
    ];

    // The lazy value would keep the exception of a missing archive as it is, but without the message of each test.
    private static Dictionary<string, byte[]> Content
    {
        get
        {
            if (!Archive.IsCached)
            {
                Assert.Inconclusive(Archive.Id + " is not in the cache; run: " + CorpusStore.FetchCommand);
            }

            return s_content.Value;
        }
    }

    /// <summary>Reads a file of the archive.</summary>
    /// <param name="path">The path that the manifest gives.</param>
    /// <returns>The content.</returns>
    public static byte[] Read(string path)
    {
        return Content[path];
    }

    private static Dictionary<string, byte[]> ReadArchive()
    {
        using var zip = new ZipArchive(new MemoryStream(Archive.ReadAllBytes()), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(static entry => entry.FullName, Unpack, StringComparer.Ordinal);

        static byte[] Unpack(ZipArchiveEntry entry)
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            return content.ToArray();
        }
    }

    private static string FindRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"PowerSharp.slnx is in no folder above {AppContext.BaseDirectory}."));
    }
}
