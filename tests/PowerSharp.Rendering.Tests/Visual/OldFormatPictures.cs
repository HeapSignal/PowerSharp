// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// The corpus of the binary formats of PowerPoint or of OpenDocument, that <c>eng/windows/Old-Formats.ps1</c> made, beside the pictures in its archives: a folder for each file with <c>slide&lt;n&gt;.png</c>.
/// </summary>
internal static class OldFormatPictures
{
    /// <summary>Draws the slides of each file that have a picture, and compares them.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tag">The tag of the files: <c>feature:ppt-corpus</c> or <c>feature:odf-corpus</c>.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The number of files with a picture.</returns>
    public static int Compare(ReferenceRun run, string tag, CancellationToken ct)
    {
        var files = CorpusApi.Default.Files.Where(file => file.ManualTags.Contains(tag)).ToDictionary(static file => file.Id[(file.Id.IndexOf('/', StringComparison.Ordinal) + 1)..], StringComparer.Ordinal);
        CorpusFile[] archives = [.. CorpusApi.Default.Files.Where(file => file.ManualTags.Contains(tag + "-reference") || file.ManualTags.Contains(tag + "-copyleft-reference")).OrderBy(static file => file.Id, StringComparer.Ordinal)];
        if (archives.Length == 0 || !archives.Concat(files.Values).All(static file => file.IsCached))
        {
            Assert.Inconclusive("The files with " + tag + " are not in the cache; run: " + CorpusApi.FetchCommand);
        }

        // One test may take five minutes, which is short for more than 400 files one after the other.
        var limits = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4) };
        int count = 0;
        foreach (CorpusFile archive in archives)
        {
            using var zip = new ZipArchive(archive.OpenRead());
            IGrouping<string, ZipArchiveEntry>[] groups =
                [.. zip.Entries.Where(static entry => entry.FullName.EndsWith(".png", StringComparison.Ordinal)).GroupBy(static entry => entry.FullName[..entry.FullName.IndexOf('/', StringComparison.Ordinal)], StringComparer.Ordinal)];
            _ = Parallel.ForEach(groups, limits, group =>
            {
                CorpusFile file = files[group.Key];
                using var deck = Presentation.Load(file.ReadAllBytes());
                foreach (ZipArchiveEntry entry in group)
                {
                    ct.ThrowIfCancellationRequested();
                    int number = int.Parse(entry.Name["slide".Length..^".png".Length], System.Globalization.CultureInfo.InvariantCulture);
                    _ = run.Compare(file.Id, number, ["format:" + file.Format], deck.Slides[number - 1], ExpectedPictures.Decode(Read(zip, entry)));
                }
            });
            count += groups.Length;
        }

        run.Scores.Sort(static (left, right) => string.CompareOrdinal(left.Slide, right.Slide));
        return count;
    }

    // An archive has one stream for all its entries.
    private static byte[] Read(ZipArchive zip, ZipArchiveEntry entry)
    {
        lock (zip)
        {
            using Stream content = entry.Open();
            using var png = new MemoryStream();
            content.CopyTo(png);
            return png.ToArray();
        }
    }
}
