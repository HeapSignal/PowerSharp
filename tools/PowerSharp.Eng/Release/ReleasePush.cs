// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Packaging;

namespace PowerSharp.Eng.Release;

/// <summary>The packages that a release pushes to the feed (T02.08.06, FR-PLT-071).</summary>
internal static class ReleasePush
{
    /// <summary>
    /// The packages of <paramref name="folder"/> that are published, each with its symbol package behind it when it has one: <c>dotnet nuget push</c>
    /// sends that along.
    /// </summary>
    /// <param name="folder">The packages of the release.</param>
    /// <param name="version">The version that every package must have.</param>
    /// <param name="layouts">Which packages may be published, and which never are.</param>
    /// <param name="exists">Whether the repository has the project of a package: eng/package-layouts.json has one that nobody has written.</param>
    /// <exception cref="InvalidDataException">A package has another version or is not known, a published one is missing, or there is none.</exception>
    public static IReadOnlyList<(string Package, bool Symbols)> Plan(string folder, string version, PackageLayouts layouts, Func<string, bool> exists)
    {
        List<(string, bool)> plan = [];
        HashSet<string> found = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFiles(folder, "*.nupkg").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string id = name.EndsWith("." + version, StringComparison.Ordinal)
                ? name[..^(version.Length + 1)]
                : throw new InvalidDataException($"{name}.nupkg does not have the version {version}");
            if (layouts.IsUnpublished(id))
            {
                continue;
            }

            if (!layouts.PackageIds.Contains(id, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"{id} is no package of eng/package-layouts.json");
            }

            found.Add(id);
            plan.Add((path, File.Exists(Path.ChangeExtension(path, ".snupkg"))));
        }

        string[] missing = [.. layouts.PackageIds.Where(exists).Where(id => !found.Contains(id)).Order(StringComparer.Ordinal)];
        return missing.Length == 0 ? plan : throw new InvalidDataException($"packages of the release are missing: {string.Join(", ", missing)}");
    }
}
