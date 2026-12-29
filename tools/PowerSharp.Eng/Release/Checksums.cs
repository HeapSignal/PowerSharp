// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;

namespace PowerSharp.Eng.Release;

/// <summary>The file <c>SHA256SUMS</c> of a release, in the format of <c>sha256sum</c> (T02.08.04, FR-PLT-071).</summary>
internal static class Checksums
{
    public const string FileName = "SHA256SUMS";

    public static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>The text for the files directly inside <paramref name="folder"/>, in ordinal order.</summary>
    /// <exception cref="InvalidDataException">The folder has no files.</exception>
    public static string Create(string folder)
    {
        string[] names = Names(folder);
        return names.Length == 0
            ? throw new InvalidDataException($"{folder} has no files")
            : string.Concat(names.Select(name => $"{Sha256(Path.Combine(folder, name))}  {name}\n"));
    }

    /// <summary>What does not fit between the file and the folder: a changed or missing file, one that is not listed, a line that is none.</summary>
    public static IReadOnlyList<string> Check(string folder)
    {
        List<string> findings = [];
        HashSet<string> listed = new(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(Path.Combine(folder, FileName)))
        {
            if (line.Length < 67 || line[64..66] != "  " || !line[..64].All(char.IsAsciiHexDigitLower) || line.AsSpan(66).IndexOfAny('/', '\\') >= 0)
            {
                findings.Add($"not a line of {FileName}: '{line}'");
                continue;
            }

            string name = line[66..];
            if (!listed.Add(name))
            {
                findings.Add($"{name} is listed twice");
            }
            else if (!File.Exists(Path.Combine(folder, name)))
            {
                findings.Add($"{name} is missing");
            }
            else if (Sha256(Path.Combine(folder, name)) != line[..64])
            {
                findings.Add($"{name} has another checksum");
            }
        }

        findings.AddRange(Names(folder).Where(name => !listed.Contains(name)).Select(static name => $"{name} is not listed"));
        return findings;
    }

    private static string[] Names(string folder)
    {
        return [.. Directory.EnumerateFiles(folder).Select(static file => Path.GetFileName(file)).Where(static name => name != FileName).Order(StringComparer.Ordinal)];
    }
}
