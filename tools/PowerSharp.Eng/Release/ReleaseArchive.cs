// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Tar;
using System.IO.Compression;

namespace PowerSharp.Eng.Release;

/// <summary>
/// Archives of the release (T02.08.04, FR-PLT-071): <c>.zip</c> for Windows, <c>.tar.gz</c> for the others. The same files and time give the
/// same bytes: the entries are in ordinal order, and no owner, file time or permission of the computer gets into the archive.
/// </summary>
internal static class ReleaseArchive
{
    private const UnixFileMode Program = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private const UnixFileMode Data = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>The file name of the archive of <paramref name="name"/> for <paramref name="rid"/>.</summary>
    public static string FileName(string name, string version, string rid)
    {
        return $"{name}-{version}-{rid}" + (rid.StartsWith("win-", StringComparison.Ordinal) ? ".zip" : ".tar.gz");
    }

    /// <summary>Writes every file below <paramref name="folder"/> into the archive <paramref name="path"/>, whose extension says the format.</summary>
    /// <param name="folder">The files.</param>
    /// <param name="path">The archive to write.</param>
    /// <param name="time">The time of every entry.</param>
    /// <param name="programs">The names of the files that are programs, without an extension; only a tar archive keeps that.</param>
    /// <exception cref="InvalidDataException">The folder is empty, or one of the programs is not in it.</exception>
    public static IReadOnlyList<string> Write(string folder, string path, DateTimeOffset time, IReadOnlyCollection<string> programs)
    {
        string[] files = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            throw new InvalidDataException($"{folder} has no files");
        }

        foreach (string program in programs)
        {
            if (!files.Contains(program, StringComparer.Ordinal) && !files.Contains(program + ".exe", StringComparer.Ordinal))
            {
                throw new InvalidDataException($"{folder} has no program {program}");
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using FileStream stream = File.Create(path);
        if (path.EndsWith(".zip", StringComparison.Ordinal))
        {
            using ZipArchive zip = new(stream, ZipArchiveMode.Create);
            foreach (string file in files)
            {
                ZipArchiveEntry entry = zip.CreateEntry(file, CompressionLevel.Optimal);
                entry.LastWriteTime = time.ToUniversalTime();
                using Stream target = entry.Open();
                using FileStream source = File.OpenRead(Path.Combine(folder, file));
                source.CopyTo(target);
            }
        }
        else
        {
            using GZipStream gzip = new(stream, CompressionLevel.Optimal);
            using TarWriter tar = new(gzip, TarEntryFormat.Ustar);
            foreach (string file in files)
            {
                using FileStream source = File.OpenRead(Path.Combine(folder, file));
                tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, file)
                {
                    ModificationTime = time.ToUniversalTime(),
                    Mode = programs.Contains(file) ? Program : Data,
                    DataStream = source,
                });
            }
        }

        return files;
    }
}
