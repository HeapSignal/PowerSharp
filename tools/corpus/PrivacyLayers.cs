using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.CorpusTool;

/// <summary>A name that a privacy scan looks for in every layer of a file.</summary>
/// <param name="Label">What the name is, for the finding, which never shows the name.</param>
/// <param name="Value">The name.</param>
internal sealed record PrivacyName(string Label, string Value)
{
    /// <summary>The shortest name that is looked for: a shorter one is found by chance in any picture.</summary>
    public const int MinLength = 4;

    /// <summary>Gets the names of the account and the computer that the tool runs on. Office writes both into files without showing them.</summary>
    /// <returns>The names that are long enough.</returns>
    public static IReadOnlyList<PrivacyName> OfThisComputer()
    {
        PrivacyName[] names = [new("the account name of this computer", Environment.UserName), new("the name of this computer", Environment.MachineName)];
        return [.. names.Where(static name => name.Value.Length >= MinLength)];
    }
}

/// <summary>
/// Searches the bytes of a file at every depth (FR-TST-073): the parts of a package and of the packages embedded in it, the streams of a compound file, the compressed streams of a VBA
/// project ([MS-OVBA] 2.4.1) and the compressed storages of a binary presentation ([MS-PPT] 2.10.34). It reports the paths of user folders, which name an account, and the names
/// that the caller gave. Office leaves both where no program shows them, for example in the reference of a form to <c>MSForms.exd</c> in the temporary folder of the account.
/// </summary>
/// <param name="context">The limits and the tags of what could not be read.</param>
/// <param name="collector">Receives the findings.</param>
/// <param name="names">The names to look for.</param>
internal sealed class PrivacyLayers(ScanContext context, PrivacyCollector collector, IReadOnlyList<PrivacyName> names)
{
    private const int MaxDepth = 6;
    private const int MaxVbaStreamBytes = 16 * 1024 * 1024;
    private const int VbaChunkBytes = 4096;

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private static readonly string[] s_sharedFolders = ["Public", "Shared", "Default", "All Users"];

    private static readonly Regex s_userFolder = new(
        @"(?:[A-Za-z]:|\\)[\\/]{1,2}(?:Users|Documents and Settings)[\\/]{1,2}(?<name>[^\\/\x00-\x1F""<>|:*?]{1,64})[\\/]|/(?:Users|home)/(?<name>[^\\/\x00-\x1F""<>|:*?]{1,64})/",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Searches the content of a part or stream and what is packed in it.</summary>
    /// <param name="data">The content.</param>
    /// <param name="location">Where it is.</param>
    /// <param name="depth">How many layers are around it.</param>
    public void Scan(byte[] data, string location, int depth)
    {
        Search(data, location);
        bool isZip = data.Length > 4 && data[0] == 'P' && data[1] == 'K' && data[2] == 3 && data[3] == 4;
        bool isCfb = data.AsSpan().StartsWith(s_cfbSignature);
        if (!isZip && !isCfb)
        {
            return;
        }

        if (depth >= MaxDepth)
        {
            throw new ScanLimitException("nesting");
        }

        using MemoryStream stream = new(data, writable: false);
        if (isZip)
        {
            PrivacyScanner.ScanZip(stream, context, collector, this, location + "!/", depth + 1);
        }
        else
        {
            PrivacyScanner.ScanCfb(stream, context, collector, this, location + "!/", depth + 1);
        }
    }

    /// <summary>Searches the entry of a package.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="location">Its name, after those of the packages around it.</param>
    /// <param name="depth">How many layers are around it.</param>
    public void Scan(ZipArchiveEntry entry, string location, int depth)
    {
        using Stream stream = context.OpenLimited(entry, context.Limits.MaxPartBytes);
        using MemoryStream content = new();
        stream.CopyTo(content);
        Scan(content.ToArray(), location, depth);
    }

    /// <summary>Searches the streams of a compound file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="prefix">The place of the file, or nothing for the file itself.</param>
    /// <param name="depth">How many layers are around a stream.</param>
    public void Scan(CfbFile file, string prefix, int depth)
    {
        foreach (CfbEntry entry in file.Entries)
        {
            if (entry.Type != CfbEntryType.Stream)
            {
                continue;
            }

            context.Guard(() =>
            {
                byte[] data = file.ReadStream(entry, context.Limits.MaxStreamBytes);
                context.Charge(data.Length);
                string location = prefix + Printable(entry.Path);
                Scan(data, location, depth);
                if (entry.Path.Contains("VBA/", StringComparison.OrdinalIgnoreCase) && data.Length <= MaxVbaStreamBytes)
                {
                    ScanVba(data, location);
                }
            });
        }
    }

    /// <summary>Searches the storage of an object or a macro project in a binary presentation (<c>ExOleObjStg</c>).</summary>
    /// <param name="record">The content of the record.</param>
    /// <param name="isCompressed">Whether the size and a zlib stream are there in place of the storage.</param>
    /// <param name="location">The stream with the record.</param>
    /// <param name="depth">How many layers are around it.</param>
    public void ScanStorageRecord(ReadOnlyMemory<byte> record, bool isCompressed, string location, int depth)
    {
        location += "/ExOleObjStg";
        if (!isCompressed)
        {
            Scan(record.ToArray(), location, depth);
            return;
        }

        if (record.Length <= sizeof(uint))
        {
            return;
        }

        using MemoryStream source = new(record[sizeof(uint)..].ToArray(), writable: false);
        using ZLibStream inflater = new(source, CompressionMode.Decompress);
        using LimitedReadStream limited = new(inflater, context, context.Limits.MaxPartBytes, "part-bytes");
        using MemoryStream content = new();
        limited.CopyTo(content);
        Scan(content.ToArray(), location, depth);
    }

    // The compressed container is the end of a stream: behind nothing in dir, and behind the compiled code in a module. The place is in the dir stream, but a damaged or
    // foreign project may have it elsewhere, so each place that reads as a container up to the end of the stream is one.
    private void ScanVba(byte[] data, string location)
    {
        for (int start = 0; start + 3 < data.Length; start++)
        {
            if (data[start] == 1 && (data[start + 2] & 0x70) == 0x30 && Decompress(data.AsSpan(start + 1)) is { Length: > 0 } text)
            {
                context.Charge(text.Length);
                Search(text, location + " (decompressed)");
            }
        }
    }

    private static byte[]? Decompress(ReadOnlySpan<byte> chunks)
    {
        using MemoryStream output = new();
        byte[] chunk = new byte[VbaChunkBytes];
        while (!chunks.IsEmpty)
        {
            if (chunks.Length < 2)
            {
                return null;
            }

            ushort header = BinaryPrimitives.ReadUInt16LittleEndian(chunks);
            int size = (header & 0x0FFF) + 1;
            if ((header & 0x7000) != 0x3000 || size > chunks.Length - 2)
            {
                return null;
            }

            ReadOnlySpan<byte> tokens = chunks.Slice(2, size);
            int length = (header & 0x8000) != 0 ? DecompressChunk(tokens, chunk) : Copy(tokens, chunk);
            if (length < 0)
            {
                return null;
            }

            output.Write(chunk, 0, length);
            chunks = chunks[(2 + size)..];
        }

        return output.ToArray();
    }

    private static int Copy(ReadOnlySpan<byte> tokens, byte[] chunk)
    {
        if (tokens.Length > chunk.Length)
        {
            return -1;
        }

        tokens.CopyTo(chunk);
        return tokens.Length;
    }

    private static int DecompressChunk(ReadOnlySpan<byte> tokens, byte[] chunk)
    {
        int length = 0;
        for (int next = 0; next < tokens.Length;)
        {
            int flags = tokens[next++];
            for (int bit = 0; bit < 8 && next < tokens.Length; bit++)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    if (length == chunk.Length)
                    {
                        return -1;
                    }

                    chunk[length++] = tokens[next++];
                    continue;
                }

                if (next + 2 > tokens.Length)
                {
                    return -1;
                }

                int token = BinaryPrimitives.ReadUInt16LittleEndian(tokens[next..]);
                next += 2;
                int offsetBits = 4;
                while (1 << offsetBits < length)
                {
                    offsetBits++;
                }

                int offset = (token >> (16 - offsetBits)) + 1;
                int count = (token & (0xFFFF >> offsetBits)) + 3;
                if (offset > length || count > chunk.Length - length)
                {
                    return -1;
                }

                for (int i = 0; i < count; i++, length++)
                {
                    chunk[length] = chunk[length - offset];
                }
            }
        }

        return length;
    }

    // Text of 8 bits for each character, which finds ASCII in every code page and in UTF-8, and UTF-16 at even and odd places.
    private void Search(byte[] data, string location)
    {
        string? utf8 = names.All(static name => Ascii.IsValid(name.Value)) ? null : Encoding.UTF8.GetString(data);
        SearchText(Encoding.Latin1.GetString(data), location, utf8);
        SearchText(Encoding.Unicode.GetString(data), location, utf8: null);
        if (data.Length > 1)
        {
            SearchText(Encoding.Unicode.GetString(data, 1, data.Length - 1), location, utf8: null);
        }
    }

    private void SearchText(string text, string location, string? utf8)
    {
        foreach (PrivacyName name in names)
        {
            if (text.Contains(name.Value, StringComparison.OrdinalIgnoreCase)
                || (utf8 is not null && utf8.Contains(name.Value, StringComparison.OrdinalIgnoreCase)))
            {
                collector.Add("PRV012", false, location, "a name that was searched for: " + name.Label);
            }
        }

        if (!text.Contains("users", StringComparison.OrdinalIgnoreCase) && !text.Contains("/home/", StringComparison.OrdinalIgnoreCase) && !text.Contains("settings", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (Match match in s_userFolder.Matches(text))
        {
            string account = match.Groups["name"].Value;
            if (!s_sharedFolders.Contains(account, StringComparer.OrdinalIgnoreCase))
            {
                collector.Add("PRV011", false, location, "path of a user folder, which names an account " + PrivacyText.MaskName(account));
            }
        }
    }

    private static string Printable(string path)
    {
        return string.Concat(path.Where(static c => !char.IsControl(c))).TrimStart('/');
    }
}
