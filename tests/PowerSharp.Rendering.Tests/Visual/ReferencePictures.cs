// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// The files that a step of <c>eng/windows/Run-WindowsTasks.ps1</c> brings back: a folder of <c>POWERSHARP_VISUAL_REFERENCE</c>, or the archive of the corpus with the tag
/// <c>feature:&lt;name&gt;-reference</c>. The paths in both are the same, with slashes.
/// </summary>
internal sealed class ReferencePictures : IDisposable
{
    private readonly string? _folder;
    private readonly ZipArchive? _zip;

    private ReferencePictures(string? folder, ZipArchive? zip, IReadOnlyCollection<string> names)
    {
        _folder = folder;
        _zip = zip;
        Names = names;
    }

    /// <summary>Gets the paths of the files in their order.</summary>
    public IReadOnlyCollection<string> Names { get; }

    /// <summary>Opens the files, or ends the test inconclusive when there are none.</summary>
    /// <param name="name">The name of the folder and of the tag.</param>
    /// <param name="step">The step that makes them.</param>
    public static ReferencePictures Open(string name, string step)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_REFERENCE") is { Length: > 0 } root && Path.Combine(root, name) is var folder && Directory.Exists(folder))
        {
            string[] files = [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];
            return new ReferencePictures(folder, null, files);
        }

        CorpusFile? file = CorpusApi.Query($"feature:{name}-reference").FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"{name}: no reference. The step `{step}` of eng/windows/Run-WindowsTasks.ps1 makes it; it goes into the corpus store with the tag feature:{name}-reference.");
        }

        var zip = new ZipArchive(new MemoryStream(file!.ReadAllBytes()), ZipArchiveMode.Read);
        return new ReferencePictures(null, zip, [.. zip.Entries.Where(static entry => entry.Name.Length > 0).Select(static entry => entry.FullName.Replace('\\', '/')).Order(StringComparer.Ordinal)]);
    }

    /// <summary>Reads a file, or gives <see langword="null"/> when it is not there.</summary>
    public byte[]? Read(string name)
    {
        if (!Names.Contains(name))
        {
            return null;
        }

        if (_folder is not null)
        {
            return File.ReadAllBytes(Path.Combine(_folder, name));
        }

        using Stream content = _zip!.Entries.Single(entry => entry.FullName.Replace('\\', '/') == name).Open();
        using var bytes = new MemoryStream();
        content.CopyTo(bytes);
        return bytes.ToArray();
    }

    public void Dispose()
    {
        _zip?.Dispose();
    }
}
