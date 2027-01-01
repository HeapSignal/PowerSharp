// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PowerSharp.Security.Ciphers;

/// <summary>
/// The RC4 stream cipher in managed code (spec 32 FR-SEC-073), for the binary presentations that [MS-OFFCRYPTO] 2.3.5 protects with RC4 CryptoAPI
/// encryption and for nothing else.
/// </summary>
/// <remarks>
/// <para>
/// RC4 is broken as a cipher, and the platform has none. This class exists so that the library can open and write the legacy files that PowerPoint
/// 2003 and later produce (<see cref="EncryptionKind.Rc4CryptoApi"/>); it is internal, and every use of it reports PS3201 through the verifier that
/// opens the file. It makes no attempt at constant-time behaviour: the state is indexed by secret values, as in every RC4 implementation.
/// </para>
/// <para>
/// An instance holds the 256-byte state and the two indices. It is a keystream, so encrypting and decrypting are the same operation and successive
/// calls to <see cref="Process(ReadOnlySpan{byte}, Span{byte})"/> continue where the last one ended (the verifier of [MS-OFFCRYPTO] 2.3.5.6 depends on that: one stream decrypts the
/// verifier and then its hash). <see cref="Initialize"/> re-keys the instance so that one object can serve every persist object of a document, and
/// <see cref="Dispose"/> clears the state. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class Rc4 : IDisposable
{
    /// <summary>The shortest key RC4 accepts, in bytes.</summary>
    internal const int MinimumKeyLength = 1;

    /// <summary>The longest key RC4 accepts, in bytes.</summary>
    internal const int MaximumKeyLength = 256;

    private const int StateSize = 256;

    private readonly byte[] _state = new byte[StateSize];
    private int _i;
    private int _j;
    private bool _cleared;

    /// <summary>Initializes a cipher keyed with <paramref name="key"/>.</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes.</exception>
    internal Rc4(ReadOnlySpan<byte> key)
    {
        Initialize(key);
    }

    private Rc4(int i, int j)
    {
        _i = i;
        _j = j;
    }

    /// <summary>Encrypts or decrypts one message with a fresh keystream.</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <param name="source">The input.</param>
    /// <param name="destination">Receives the output; it is at least as long as <paramref name="source"/> and either does not overlap it or starts at the same place.</param>
    /// <exception cref="ArgumentException">The key is empty or longer than 256 bytes, <paramref name="destination"/> is too short, or it overlaps <paramref name="source"/> at another place.</exception>
    internal static void Transform(ReadOnlySpan<byte> key, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        using var cipher = new Rc4(key);
        cipher.Process(source, destination);
    }

    /// <summary>Starts a new keystream with a new key (the key scheduling algorithm).</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes.</exception>
    internal void Initialize(ReadOnlySpan<byte> key)
    {
        if (key.Length is < MinimumKeyLength or > MaximumKeyLength)
        {
            throw new ArgumentException("An RC4 key has 1 to 256 bytes.", nameof(key));
        }

        byte[] state = _state;
        for (int index = 0; index < StateSize; index++)
        {
            state[index] = (byte)index;
        }

        int j = 0;
        int next = 0;
        for (int index = 0; index < StateSize; index++)
        {
            j = (j + state[index] + key[next]) & 0xFF;
            next = next + 1 == key.Length ? 0 : next + 1;
            (state[index], state[j]) = (state[j], state[index]);
        }

        _i = 0;
        _j = 0;
        _cleared = false;
    }

    /// <summary>XORs the next bytes of the keystream into the data.</summary>
    /// <param name="source">The input.</param>
    /// <param name="destination">Receives the output; it is at least as long as <paramref name="source"/> and either does not overlap it or starts at the same place (in-place use is allowed).</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>, or overlaps it at another place.</exception>
    /// <exception cref="ObjectDisposedException">The cipher was disposed and not keyed again.</exception>
    internal void Process(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_cleared, this);
        if (destination.Length < source.Length)
        {
            throw new ArgumentException("The destination is shorter than the source.", nameof(destination));
        }

        if (source.Overlaps(destination, out int elementOffset) && elementOffset != 0)
        {
            throw new ArgumentException("The destination overlaps the source at another place.", nameof(destination));
        }

        // Every index is a byte and the state has 256 of them, which the compiler does not know: with its checks of the bounds this loop takes twice the time.
        ref byte state = ref MemoryMarshal.GetArrayDataReference(_state);
        destination = destination[..source.Length];
        uint i = (uint)_i;
        uint j = (uint)_j;
        for (int index = 0; index < source.Length; index++)
        {
            i = (byte)(i + 1);
            uint first = Unsafe.Add(ref state, i);
            j = (byte)(j + first);
            uint second = Unsafe.Add(ref state, j);
            Unsafe.Add(ref state, i) = (byte)second;
            Unsafe.Add(ref state, j) = (byte)first;
            destination[index] = (byte)(source[index] ^ Unsafe.Add(ref state, (uint)(byte)(first + second)));
        }

        _i = (int)i;
        _j = (int)j;
    }

    /// <summary>XORs the next bytes of the keystream into the data in place.</summary>
    /// <param name="data">The data to encrypt or decrypt.</param>
    internal void Process(Span<byte> data)
    {
        Process(data, data);
    }

    /// <summary>Makes a cipher that goes on from the same place of the stream on its own.</summary>
    /// <returns>The cipher, which the caller disposes.</returns>
    /// <exception cref="ObjectDisposedException">The cipher was disposed.</exception>
    internal Rc4 Copy()
    {
        ObjectDisposedException.ThrowIf(_cleared, this);
        var copy = new Rc4(_i, _j);
        _state.CopyTo(copy._state, 0);
        return copy;
    }

    /// <summary>Clears the state; the instance is keyed again with <see cref="Initialize"/> or is no longer used.</summary>
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_state);
        _i = 0;
        _j = 0;
        _cleared = true;
    }
}
