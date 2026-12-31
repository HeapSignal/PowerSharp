// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;

namespace PowerSharp.DocsPlayground;

/// <summary>What stays in memory between two steps of the page.</summary>
internal static class Session
{
    // worker.js puts the compiler and the reference assemblies here before the first C# code runs.
    private const string CompilerFolder = "/compiler";

    private static Compiler? s_compiler;

    static Session()
    {
        AssemblyLoadContext.Default.Resolving += static (context, name) =>
        {
            string file = $"{CompilerFolder}/{name.Name}.wasm";
            if (!File.Exists(file))
            {
                return null;
            }

            using var bytes = new MemoryStream(File.ReadAllBytes(file));
            File.Delete(file);
            return context.LoadFromStream(bytes);
        };
    }

    public static Workbench Bench { get; } = new(Fonts());

    public static Compiler Compiler => s_compiler ??= new Compiler(References());

    private static List<byte[]> References()
    {
        string file = CompilerFolder + "/references.zip";
        var references = new List<byte[]>();
        using (ZipArchive archive = ZipFile.OpenRead(file))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream content = entry.Open();
                references.Add(ReadAll(content));
            }
        }

        File.Delete(file);
        return references;
    }

    private static ReadOnlyMemory<byte>[] Fonts()
    {
        Assembly program = typeof(Session).Assembly;
        return [.. program.GetManifestResourceNames().Where(static name => name.EndsWith(".ttf", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name =>
        {
            using Stream font = program.GetManifestResourceStream(name)!;
            return (ReadOnlyMemory<byte>)ReadAll(font);
        })];
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
