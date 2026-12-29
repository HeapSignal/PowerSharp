// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Resources;

/// <summary>
/// Opens the resources of this assembly, those that the build compressed too (<c>eng/CompressedResources.targets</c>): the schemas, the code
/// catalog and the SmartArt library are text of several megabytes, which every program that contains the assembly would carry otherwise.
/// </summary>
internal static class EmbeddedResources
{
    /// <summary>What the build adds to the name of a compressed resource.</summary>
    internal const string CompressedSuffix = ".deflate";

    /// <summary>Opens a resource.</summary>
    /// <param name="name">The logical name, without <see cref="CompressedSuffix"/>.</param>
    /// <returns>The content of the file. The stream of a compressed resource can only be read forward.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing, which is a defect of the build.</exception>
    public static Stream Open(string name)
    {
        return TryOpen(name) ?? throw new InvalidOperationException("The embedded resource " + name + " is missing.");
    }

    /// <summary>Opens a resource, if the assembly has it.</summary>
    /// <param name="name">The logical name, without <see cref="CompressedSuffix"/>.</param>
    /// <returns>The content of the file, or <see langword="null"/>. The stream of a compressed resource can only be read forward.</returns>
    public static Stream? TryOpen(string name)
    {
        if (typeof(EmbeddedResources).Assembly.GetManifestResourceStream(name) is { } plain)
        {
            return plain;
        }

        Stream? compressed = typeof(EmbeddedResources).Assembly.GetManifestResourceStream(name + CompressedSuffix);
        return compressed is null ? null : new DeflateStream(compressed, CompressionMode.Decompress);
    }

    /// <summary>Returns the logical names of all resources, without <see cref="CompressedSuffix"/>.</summary>
    /// <returns>The names in the order of the assembly.</returns>
    public static IEnumerable<string> Names()
    {
        foreach (string name in typeof(EmbeddedResources).Assembly.GetManifestResourceNames())
        {
            yield return name.EndsWith(CompressedSuffix, StringComparison.Ordinal) ? name[..^CompressedSuffix.Length] : name;
        }
    }
}
