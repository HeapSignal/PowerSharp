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

        int count = 0;
        foreach (CorpusFile archive in archives)
        {
            using var zip = new ZipArchive(archive.OpenRead());
            foreach (IGrouping<string, ZipArchiveEntry> group in zip.Entries.Where(static entry => entry.FullName.EndsWith(".png", StringComparison.Ordinal)).GroupBy(static entry => entry.FullName[..entry.FullName.IndexOf('/', StringComparison.Ordinal)], StringComparer.Ordinal))
            {
                CorpusFile file = files[group.Key];
                using var deck = Presentation.Load(file.ReadAllBytes());
                foreach (ZipArchiveEntry entry in group)
                {
                    ct.ThrowIfCancellationRequested();
                    int number = int.Parse(entry.Name["slide".Length..^".png".Length], System.Globalization.CultureInfo.InvariantCulture);
                    using Stream content = entry.Open();
                    using var png = new MemoryStream();
                    content.CopyTo(png);
                    _ = run.Compare(file.Id, number, ["format:" + file.Format], deck.Slides[number - 1], ExpectedPictures.Decode(png.ToArray()));
                }

                count++;
            }
        }

        return count;
    }
}
