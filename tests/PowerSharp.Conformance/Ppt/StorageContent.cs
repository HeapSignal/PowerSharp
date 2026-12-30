// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// What the storage of an embedded object says (T22.26.02). An <c>ExOleObjStg</c> can hold its compound file with any level of compression and any order of its sectors (FR-PPT-235); it is compared stream by
/// stream, each with its path and all of its bytes.
/// </summary>
internal static class StorageContent
{
    private const int SizeLength = 4;

    /// <summary>Reads the storage.</summary>
    /// <param name="data">The body of the record.</param>
    /// <param name="isCompressed">Whether the record has the size and a ZLIB stream.</param>
    /// <returns>The content as text in UTF-8, or the data itself when it is no compound file.</returns>
    public static byte[] Read(byte[] data, bool isCompressed)
    {
        try
        {
            byte[] file = data;
            if (isCompressed && data.Length > SizeLength)
            {
                using var zlib = new ZLibStream(new MemoryStream(data, SizeLength, data.Length - SizeLength, writable: false), CompressionMode.Decompress);
                using var copy = new MemoryStream();
                zlib.CopyTo(copy);
                file = copy.ToArray();
            }

            using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
            var streams = new List<string>();
            Add(compound.Root, string.Empty, streams);
            streams.Sort(StringComparer.Ordinal);
            return Encoding.UTF8.GetBytes(string.Join('\n', streams));
        }
        catch (Exception exception) when (exception is InvalidDataException or PowerSharpException)
        {
            return data;
        }
    }

    private static void Add(CfbStorage storage, string path, List<string> streams)
    {
        streams.Add(string.Create(CultureInfo.InvariantCulture, $"{path}/ {storage.ClassId}"));
        foreach (CfbStorage inner in storage.Entries.OfType<CfbStorage>())
        {
            Add(inner, path + "/" + inner.Name, streams);
        }

        foreach (CfbStreamEntry stream in storage.Entries.OfType<CfbStreamEntry>())
        {
            using Stream content = stream.OpenRead();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            streams.Add(path + "/" + stream.Name + " " + Convert.ToHexString(copy.ToArray()));
        }
    }
}
