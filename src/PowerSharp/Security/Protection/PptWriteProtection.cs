// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;

namespace PowerSharp.Security.Protection;

/// <summary>
/// The write protection ("password to modify") of a binary PPT file (spec 32 section 4.6, FR-SEC-095): the <c>ModifyPasswordAtom</c>, which holds the password itself.
/// </summary>
/// <remarks>
/// <para>
/// [MS-PPT] 2.4.7: the atom is a <c>CString</c> with the instance 3 and at most 255 printable characters, in the <c>___PPT10</c> tag of the document (2.4.23.6) before the data
/// of the photo album. PowerPoint 16.0 writes it so (corpus/security/manifest.json). A file with it is encrypted, and without a password to open with the fixed
/// <see cref="OpenPassword"/> of [MS-OFFCRYPTO] 2.4.2.3, so that the text is not in plain sight; that protects nothing, because everyone knows that password.
/// </para>
/// </remarks>
internal static class PptWriteProtection
{
    /// <summary>The password that encrypts a file with a password to modify and none to open. It is in the standard and protects nothing; every reader tries it first.</summary>
    internal const string OpenPassword = "/01Hannes Ruescher/01";

    /// <summary>The instance of the <c>CString</c> that is the <c>ModifyPasswordAtom</c>. The instances 1 and 2 in the same tag are the copyright and the keywords.</summary>
    internal const ushort Instance = 3;

    /// <summary>Gets whether the atom can hold a password: it has no control characters.</summary>
    /// <param name="password">The password.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    internal static bool CanHold(ReadOnlySpan<char> password)
    {
        return !password.ContainsAnyInRange('\0', '\x1F');
    }

    /// <summary>Gets whether a file has a password to modify, without reading it.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags of the presentation.</param>
    /// <returns><see langword="true"/> when it has one.</returns>
    internal static bool Exists(RecordReader reader, DocInfoList info)
    {
        foreach (RecordEntry record in ProgTagMapper.ReadExtension(reader, info, ProgTagMapper.Tag10))
        {
            if (record.Header.Type == (ushort)RecordType.CString && record.Header.Instance == Instance && reader.Body(record).Length >= sizeof(char))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the password to modify into the security settings; does nothing for a file without one.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags of the presentation.</param>
    /// <param name="presentation">The presentation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Read(RecordReader reader, DocInfoList info, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (Find(reader, info) is { } password)
        {
            presentation.RecordedSecurity.LoadWritePassword(password);
        }
    }

    /// <summary>Finds the password to modify.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags of the presentation.</param>
    /// <returns>The password, which the caller owns, or <see langword="null"/> when the file has none.</returns>
    internal static SecretValue? Find(RecordReader reader, DocInfoList info)
    {
        foreach (RecordEntry record in ProgTagMapper.ReadExtension(reader, info, ProgTagMapper.Tag10))
        {
            if (record.Header.Type != (ushort)RecordType.CString || record.Header.Instance != Instance)
            {
                continue;
            }

            ReadOnlySequence<byte> body = reader.Body(record);
            int length = (int)Math.Min(body.Length / sizeof(char), CStringAtom.MaxCharacters);
            if (length == 0)
            {
                continue;
            }

            byte[] bytes = new byte[length * sizeof(char)];
            char[] text = new char[length];
            try
            {
                body.Slice(0, bytes.Length).CopyTo(bytes);
                _ = Encoding.Unicode.GetChars(bytes, text);
                return SecretValue.FromChars(text);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
                CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(text.AsSpan()));
            }
        }

        return null;
    }

    /// <summary>Writes the password to modify; nothing when the presentation has none or knows only its hash.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT10</c> tag of the document.</param>
    /// <param name="security">The security settings of the presentation, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal static void Write(RecordWriter writer, SecuritySettings? security)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (security?.WritePassword is not { } password)
        {
            return;
        }

        byte[] bytes = new byte[password.AsSpan().Length * sizeof(char)];
        try
        {
            _ = Encoding.Unicode.GetBytes(password.AsSpan(), bytes);
            writer.WriteAtom((ushort)RecordType.CString, bytes, instance: Instance);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
