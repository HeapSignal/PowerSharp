// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;

namespace PowerSharp.Vba;

/// <summary>
/// Tells whether the protection values of a <c>PROJECT</c> stream lock the project (FR-VBA-061). Every program that saves a project writes them, also for a project without a password:
/// <c>CMG</c> then holds the state 0 and <c>DPB</c> one zero byte ([MS-OVBA] 2.3.1.15, 2.3.1.16).
/// </summary>
/// <remarks>The values are encrypted without a secret ([MS-OVBA] 2.4.3). A password is not decoded further than its length.</remarks>
internal static class ProjectProtection
{
    private const int FixedBytes = 3;
    private const int LengthBytes = 4;
    private const int StateBytes = 4;
    private const int MaxCharacters = 512;
    private const byte Version = 2;

    /// <summary>Gets whether a project can be opened by everybody.</summary>
    /// <param name="state">The value of <c>CMG</c>, or <see langword="null"/> when there is none.</param>
    /// <param name="password">The value of <c>DPB</c>.</param>
    /// <returns><see langword="true"/> only when the values say so; one that cannot be read counts as a lock.</returns>
    internal static bool IsOpen(string? state, string? password)
    {
        return Decode(password) is [0] && (string.IsNullOrWhiteSpace(state) || (Decode(state) is { Length: StateBytes } bits && !bits.AsSpan().ContainsAnyExcept((byte)0)));
    }

    // 2.4.3.3, Decryption.
    private static byte[]? Decode(string? text)
    {
        if (text is null || text.Length > MaxCharacters || text.Length % 2 != 0 || text.Length < 2 * (FixedBytes + LengthBytes))
        {
            return null;
        }

        byte[] data = new byte[text.Length / 2];
        if (Convert.FromHexString(text, data, out _, out _) != OperationStatus.Done || (data[0] ^ data[1]) != Version)
        {
            return null;
        }

        byte plain = (byte)(data[0] ^ data[2]);
        byte previous = data[2];
        byte beforePrevious = data[1];
        int ignored = (data[0] & 6) / 2;
        int start = FixedBytes + ignored + LengthBytes;
        for (int i = FixedBytes; i < data.Length; i++)
        {
            byte encrypted = data[i];
            plain = (byte)(encrypted ^ (byte)(beforePrevious + plain));
            beforePrevious = previous;
            previous = encrypted;
            data[i] = plain;
        }

        return data.Length >= start && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(start - LengthBytes)) == (uint)(data.Length - start)
            ? data[start..]
            : null;
    }
}
