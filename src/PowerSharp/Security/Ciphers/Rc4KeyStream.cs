// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PowerSharp.Security.Ciphers;

/// <summary>
/// The first bytes that RC4 gives for one key, for data whose pieces are all encrypted from the start of the same stream, as the fields of the pictures of a PPT file are ([MS-OFFCRYPTO] 2.3.5.1).
/// The cipher gives a byte only from the state that the one before left, so it is the slow part: it runs once for the longest piece and not again for each.
/// </summary>
/// <remarks>Not thread-safe. The bytes are as secret as the key: every buffer is overwritten before it is let go.</remarks>
internal sealed class Rc4KeyStream : IDisposable
{
    /// <summary>The most bytes that are kept. What a longer piece needs behind them is made for it alone.</summary>
    internal const int MaximumKept = 1 << 22;

    private const int SmallestBuffer = 4096;

    private readonly Rc4 _cipher;
    private byte[] _bytes = [];
    private int _count;

    /// <summary>Initializes the stream of a key.</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or too long.</exception>
    internal Rc4KeyStream(ReadOnlySpan<byte> key)
    {
        _cipher = new Rc4(key);
    }

    /// <summary>Encrypts or decrypts a piece in place, from the start of the stream.</summary>
    /// <param name="data">The piece.</param>
    /// <exception cref="ObjectDisposedException">The stream was disposed.</exception>
    internal void Process(Span<byte> data)
    {
        int kept = Math.Min(data.Length, MaximumKept);
        if (kept > _count)
        {
            Extend(kept);
        }

        Combine(data[..kept], _bytes.AsSpan(0, kept));
        if (kept < data.Length)
        {
            // All that is kept was made, so the cipher stands behind it.
            using Rc4 rest = _cipher.Copy();
            rest.Process(data[kept..]);
        }
    }

    /// <summary>Overwrites the bytes and the state of the cipher.</summary>
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_bytes);
        _bytes = [];
        _count = 0;
        _cipher.Dispose();
    }

    private static void Combine(Span<byte> data, ReadOnlySpan<byte> key)
    {
        int done = 0;
        if (Vector.IsHardwareAccelerated)
        {
            Span<Vector<byte>> wide = MemoryMarshal.Cast<byte, Vector<byte>>(data);
            ReadOnlySpan<Vector<byte>> wideKey = MemoryMarshal.Cast<byte, Vector<byte>>(key);
            for (int i = 0; i < wide.Length && i < wideKey.Length; i++)
            {
                wide[i] ^= wideKey[i];
            }

            done = wide.Length * Vector<byte>.Count;
        }

        for (int i = done; i < data.Length; i++)
        {
            data[i] ^= key[i];
        }
    }

    private void Extend(int count)
    {
        if (count > _bytes.Length)
        {
            byte[] larger = new byte[Math.Min(MaximumKept, Math.Max(SmallestBuffer, Math.Max(count, _bytes.Length * 2)))];
            _bytes.AsSpan(0, _count).CopyTo(larger);
            CryptographicOperations.ZeroMemory(_bytes);
            _bytes = larger;
        }

        // The cipher combines its bytes with zeros, which leaves them as they are.
        _cipher.Process(_bytes.AsSpan(_count, count - _count));
        _count = count;
    }
}
